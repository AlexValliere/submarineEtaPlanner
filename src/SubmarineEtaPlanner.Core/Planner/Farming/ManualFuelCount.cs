using System.Collections.ObjectModel;

namespace SubmarineEtaPlanner.Planner;

/// <summary>
/// When a tank count was entered by hand, and which voyages were paid for by then. Nobody enters it again after each send,
/// so what the submarines use from that moment on is taken off.
/// </summary>
/// <param name="AtUtc">Null for a count saved before the time was noted.</param>
/// <param name="Voyages">The return time of every submarine that was away or waiting to be collected.</param>
public sealed record ManualFuelCount(DateTimeOffset? AtUtc, IReadOnlyDictionary<long, DateTimeOffset> Voyages)
{
    public static ManualFuelCount Unknown { get; } = new(null, ReadOnlyDictionary<long, DateTimeOffset>.Empty);

    public static ManualFuelCount Now(FcState fc, DateTimeOffset now)
        => new(now.ToUniversalTime(), fc.Submarines.Where(sub => sub.ReturnAtUtc != DateTimeOffset.MinValue)
            .ToDictionary(sub => sub.SubmarineId, sub => sub.ReturnAtUtc));

    internal static ManualFuelCount Saved(FcPreferences preferences)
        => new(preferences.ManualCountedAtUtc, preferences.ManualCountVoyages ?? []);

    internal void SaveTo(FcPreferences preferences)
    {
        preferences.ManualCountedAtUtc = AtUtc;
        preferences.ManualCountVoyages = new(Voyages);
    }

    /// <summary>
    /// What the page shows can be some seconds behind the workshop. A voyage that left before the count was paid for by then,
    /// so it is noted while it is under way. Once it is collected, nothing tells anymore when it left.
    /// A calculation that began earlier can still bring an older state, so a later return is never replaced by an earlier one.
    /// </summary>
    internal ManualFuelCount CatchUp(IEnumerable<SubmarineState> submarines, ISubmarineCatalog catalog, DateTimeOffset now)
    {
        if (AtUtc is not { } countedAt) return this;
        Dictionary<long, DateTimeOffset>? voyages = null;
        foreach (var sub in submarines)
        {
            if (sub.ReturnAtUtc <= Voyages.GetValueOrDefault(sub.SubmarineId)) continue;
            if (CurrentVoyageProgressFormatter.Create(sub, catalog, now).DepartedAtUtc <= countedAt)
                (voyages ??= new(Voyages))[sub.SubmarineId] = sub.ReturnAtUtc;
        }
        return voyages is null ? this : this with { Voyages = voyages };
    }

    /// <summary>What is left of the entered tanks, or why they have to be counted again.</summary>
    internal ResolvedFuelStock Apply(ResolvedFuelStock stock, FcState fc, ISubmarineCatalog catalog,
        IRouteOperationalCatalog routes, DateTimeOffset now)
    {
        if (stock.Source != FuelStockSourceKind.Manual || stock.CeruleumTanks is not { } entered) return stock;
        stock = stock with { ObservedAtUtc = AtUtc, EnteredTanks = entered };
        if (AtUtc is not { } countedAt)
            return stock with { RecountReason = "Enter the tanks you have today. The planner takes off what your submarines use from then on." };
        // Hidden FCs come without their history, so there is nothing to take off or to ask about.
        if (fc.IncomeHistory.Status == IncomeHistoryReadStatus.Unknown)
            return stock with { CountNote = "Sends after that are not taken off while this FC is hidden." };
        if (fc.IncomeHistory.Status == IncomeHistoryReadStatus.Unavailable)
            stock = stock with { CountNote = "SubmarineTracker's voyage history cannot be read, so sends after that may be missing." };
        long used = 0;
        foreach (var sub in fc.Submarines)
        {
            if (UsedBy(sub, countedAt) is not { } tanks)
                return stock with { RecountReason = $"What {sub.Name} used after your count is not known. Enter the tanks you have now." };
            used += tanks;
        }
        return used > entered
            ? stock with { RecountReason = $"Your submarines used {used:N0} tanks since you entered {entered:N0}. Enter the tanks you have now." }
            : stock with { CeruleumTanks = (int)(entered - used) };

        long? UsedBy(SubmarineState sub, DateTimeOffset since)
        {
            var wasAway = Voyages.TryGetValue(sub.SubmarineId, out var paidReturn);
            if (wasAway && sub.ReturnAtUtc == paidReturn) return 0;

            // The history dates a voyage by when it was collected, so the one after it always left later.
            var history = sub.VoyageHistory;
            var first = history.Count;
            while (first > 0 && history[first - 1].ReturnAtUtc > since) first--;
            // The page can still have shown a voyage that was collected just before the count. Then this one was in port.
            if (wasAway && (first == 0 || history[first - 1].ReturnAtUtc < paidReturn))
            {
                // The first of them was away during the count, so its tanks were gone already.
                // Before it can be back, only a page that is still behind shows anything else. Nothing left after the count then.
                if (first == history.Count) return sub.ReturnAtUtc < paidReturn && now < paidReturn ? 0 : null;
                first++;
            }
            long tanks = 0;
            foreach (var voyage in history.Skip(first))
            {
                if (Tanks(voyage.SectorIds) is not { } collected) return null;
                tanks += collected;
            }

            if (sub.ReturnAtUtc == DateTimeOffset.MinValue) return tanks;
            // The tracker can be a moment behind the player: this one had just left when the tanks were counted.
            if (CurrentVoyageProgressFormatter.Create(sub, catalog, now).DepartedAtUtc is { } departed && departed <= since) return tanks;
            // Without a history, voyages between the count and this one could be missing.
            return fc.IncomeHistory.Status == IncomeHistoryReadStatus.Available && sub.CurrentVoyageKnown &&
                Tanks(sub.CurrentRoute) is { } current ? tanks + current : null;
        }

        int? Tanks(IReadOnlyList<uint> route) => routes.CalculateFuel(route) is { IsComplete: true } fuel ? fuel.CeruleumTanks : null;
    }
}
