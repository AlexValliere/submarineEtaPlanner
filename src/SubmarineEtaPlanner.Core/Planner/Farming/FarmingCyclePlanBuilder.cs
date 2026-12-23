namespace SubmarineEtaPlanner.Planner;

public sealed record FarmingCyclePlan(
    long SubmarineId,
    string SubmarineName,
    IReadOnlyList<uint> Route,
    int TanksPerVoyage,
    TimeSpan VoyageDuration,
    TimeSpan CollectionDelay,
    TimeSpan FullCycleDuration,
    DateTimeOffset NextDepartureAtUtc,
    DateTimeOffset? CurrentVoyageDepartureAtUtc,
    bool CurrentVoyageAlreadyPaid,
    FarmingRouteSource RouteSource)
{
    /// <summary>Tanks for a submarine that is not farming yet. They come from the same stock, but bring in no gil.</summary>
    public bool IsLeveling { get; init; }

    /// <summary>Sends that differ from the route it repeats later. Empty for a farmer.</summary>
    public IReadOnlyList<PlannedSend> SendsBefore { get; init; } = [];

    /// <summary>When it starts to repeat its route. Null for the next departure, and the end of time for one that stops before.</summary>
    public DateTimeOffset? RepeatsFromUtc { get; init; }

    internal int NextTanks => SendsBefore.Count > 0 ? SendsBefore[0].Tanks : TanksPerVoyage;
}

public readonly record struct PlannedSend(DateTimeOffset AtUtc, int Tanks);

public static class FarmingCyclePlanBuilder
{
    public static IReadOnlyList<FarmingCyclePlan> Build(
        FcState freeCompany,
        IReadOnlyList<FarmingRoutePlan> routePlans,
        FcPreferences preferences,
        EtaSettings settings,
        DateTimeOffset now,
        ISubmarineCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(freeCompany);
        ArgumentNullException.ThrowIfNull(routePlans);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(settings);

        var submarines = freeCompany.Submarines.ToDictionary(submarine => submarine.SubmarineId);
        var plans = new List<FarmingCyclePlan>(routePlans.Count);
        foreach (var routePlan in routePlans)
        {
            if (!routePlan.IsUsable ||
                routePlan.VoyageDuration is not { } voyageDuration ||
                routePlan.Fuel.CeruleumTanks is not { } tanksPerVoyage ||
                !submarines.TryGetValue(routePlan.SubmarineId, out var submarine))
            {
                continue;
            }

            var collectionDelayMinutes = preferences.Submarines
                .GetValueOrDefault(routePlan.SubmarineId)?
                .CollectionDelayMinutes ?? settings.CollectionDelayMinutes;
            if (collectionDelayMinutes < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(settings),
                    collectionDelayMinutes,
                    "Collection delay cannot be negative.");
            }

            var collectionDelay = TimeSpan.FromMinutes(collectionDelayMinutes);
            var currentVoyageAlreadyPaid = submarine.ReturnAtUtc != DateTimeOffset.MinValue;
            DateTimeOffset? currentVoyageDepartureAtUtc = null;
            if (currentVoyageAlreadyPaid && submarine.CurrentVoyageKnown)
            {
                // A new pin determines future costs, but cannot date the voyage already paid for.
                if (submarine.CurrentRoute.SequenceEqual(routePlan.Route))
                {
                    if (voyageDuration <= submarine.ReturnAtUtc - DateTimeOffset.MinValue)
                        currentVoyageDepartureAtUtc = submarine.ReturnAtUtc.ToUniversalTime() - voyageDuration;
                }
                else if (catalog is not null)
                {
                    currentVoyageDepartureAtUtc = CurrentVoyageProgressFormatter.Create(submarine, catalog, now).DepartedAtUtc;
                }
            }
            var nextDepartureAtUtc = currentVoyageAlreadyPaid && submarine.ReturnAtUtc > now
                ? submarine.ReturnAtUtc + collectionDelay
                : now;

            plans.Add(new FarmingCyclePlan(
                routePlan.SubmarineId,
                routePlan.SubmarineName,
                routePlan.Route.ToArray(),
                tanksPerVoyage,
                voyageDuration,
                collectionDelay,
                voyageDuration + collectionDelay,
                nextDepartureAtUtc.ToUniversalTime(),
                currentVoyageDepartureAtUtc?.ToUniversalTime(),
                currentVoyageAlreadyPaid,
                routePlan.Source));
        }

        return plans.ToArray();
    }
}
