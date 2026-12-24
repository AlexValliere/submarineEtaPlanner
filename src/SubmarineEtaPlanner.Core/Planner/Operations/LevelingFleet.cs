namespace SubmarineEtaPlanner.Planner;

/// <summary>One FC on its way to its target rank. Slowest submarine first, because the FC is ready only when that one is.</summary>
internal sealed record LevelingFleet(FleetVisit Visit, IReadOnlyList<VisitSlot> Leveling, IReadOnlyList<VisitSlot> Others)
{
    private const int MarkStep = 25;

    public FcOperationalProjection Fleet => Visit.Fleet;
    public int TargetRank => Fleet.EffectiveTargetRank;
    public bool Reached => Leveling.All(slot => slot.Submarine.IsTargetComplete);
    public int ReadyCount => Leveling.Count(slot => slot.Kind is VisitSlotKind.Ready or VisitSlotKind.Send);
    public int CheckCount => Leveling.Count(slot => slot.Kind == VisitSlotKind.Check);
    public IReadOnlyList<NewSubmarineForecast> ToBuild => Fleet.NewSubmarines;

    /// <summary>Null while any voyage or forecast is unknown: a partial sum would read as the whole.</summary>
    public int? VoyagesLeft => Fleet.Result is { IsComplete: true } result &&
        !result.PerSubResults.Any(sub => sub.IncludedInLevelingTarget && sub.CurrentVoyageUnknown)
            ? Leveling.Sum(slot => slot.Submarine.VoyagesRemaining) + ToBuild.Sum(item => item.VoyageCount) : null;

    /// <summary>Null when nobody in the FC is leveling.</summary>
    public static LevelingFleet? Create(FleetVisit visit)
        => !visit.Fleet.RoleSummary.HasLeveling ? null : new(visit,
            visit.Slots.Where(slot => slot.Submarine.IsLeveling)
                .OrderBy(slot => slot.Submarine.Rank).ThenByDescending(slot => slot.Submarine.TargetEtaAtUtc).ThenBy(slot => slot.Submarine.SubmarineId).ToArray(),
            visit.Slots.Where(slot => !slot.Submarine.IsLeveling).OrderBy(slot => slot.Submarine.SubmarineId).ToArray());

    /// <summary>By when each FC can start farming. Favorites stay on top, and an FC without a date goes last.</summary>
    public static LevelingFleet[] Order(IEnumerable<FleetVisit> visits, Func<FleetVisit, bool> isPinned)
        => visits.Select(Create).OfType<LevelingFleet>()
            .OrderByDescending(fleet => isPinned(fleet.Visit))
            .ThenBy(fleet => fleet.Reached ? 0 : fleet.Fleet.CompletionP50AtUtc is null ? 2 : 1)
            .ThenBy(fleet => fleet.Fleet.CompletionP50AtUtc)
            .ThenBy(fleet => fleet.Fleet.State.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>What the row does not show already: the work that is left, and who the FC is waiting for.</summary>
    public string Summary()
    {
        if (Reached) return $"Rank {TargetRank} reached. {(Leveling.Count == 1 ? "This submarine" : "These submarines")} can start farming.";
        var there = Leveling.Count(slot => slot.Submarine.IsTargetComplete);
        var dated = Leveling.Where(slot => !slot.Submarine.IsTargetComplete).Select(slot => (slot.Submarine.Name, At: slot.Submarine.TargetEtaAtUtc))
            .Concat(ToBuild.Select(item => (Name: $"Submarine {item.Number} (not built yet)", At: item.ReadyAtUtc)))
            .Where(item => item.At is not null).OrderByDescending(item => item.At).ToArray();
        // Only worth saying when somebody else gets there earlier, and only known when everybody has a date.
        var last = dated.Length > 1 && dated.Length == Leveling.Count + ToBuild.Count - there && dated[0].At > dated[1].At ? dated[0].Name : null;
        var work = VoyagesLeft is > 0 and var voyages ? $"{voyages} voyage{(voyages == 1 ? "" : "s")} left" : null;
        var main = (work, last) switch
        {
            (null, null) => dated.Length == 0 ? $"No date for rank {TargetRank} yet." : null,
            (null, _) => $"{last} gets there last.",
            (_, null) => $"{work}.",
            _ => $"{work}, and {last} gets there last.",
        };
        return string.Join(" ", new[] { main, there > 0 ? $"{there} of {Leveling.Count} reached rank {TargetRank}." : null }.OfType<string>());
    }

    /// <summary>Round ranks for the axis, always with both ends. A mark without room for its label is left out.</summary>
    public static IReadOnlyList<int> RankMarks(int target, float width, float gap)
    {
        if (target <= 1) return [1];
        var perRank = width / (target - 1);
        var marks = new List<int> { 1 };
        for (var rank = MarkStep; rank < target; rank += MarkStep)
            if ((rank - marks[^1]) * perRank >= gap && (target - rank) * perRank >= gap) marks.Add(rank);
        marks.Add(target);
        return marks;
    }
}
