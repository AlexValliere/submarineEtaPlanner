namespace SubmarineEtaPlanner.Planner;

/// <summary>Voyages in a row on one route, with one build and one purpose. That is how a player plans them.</summary>
internal sealed record VoyageStretch(IReadOnlyList<VoyagePlan> Plans, bool ChangesBuild, IReadOnlyList<UnlockMilestone> Milestones)
{
    public VoyagePlan First => Plans[0];
    public int Voyages => Plans.Sum(plan => plan.RepeatCount);
    public DateTimeOffset BackAtUtc => Plans[^1].ReturnAtUtc;
    public int RankBefore => Plans[0].RankBefore;
    public int RankAfter => Plans[^1].RankAfter;
    public long Exp => Plans.Sum(plan => (long)plan.ExpGain);
    public TimeSpan EachDuration => First.PerVoyageDuration == TimeSpan.Zero ? First.Duration : First.PerVoyageDuration;
    public uint EachExp => First.ExpPerVoyage == 0 ? First.ExpGain : First.ExpPerVoyage;

    /// <summary>A route from the start of the forecast to the target. A repeat ends where it unlocks something.</summary>
    /// <param name="fittedBuild">What the submarine wears now, or null when it is not known.</param>
    public static IReadOnlyList<VoyageStretch> Create(PerSubEtaResult result, string? fittedBuild)
    {
        var stretches = new List<VoyageStretch>();
        var plans = result.VoyagePreview;
        var worn = fittedBuild is null ? null : CurrentBuildCodeFormatter.Format(fittedBuild);
        for (int start = 0, end; start < plans.Count; start = end)
        {
            end = start + 1;
            while (end < plans.Count && !Unlocks(plans[end - 1]) && Continues(plans[start], plans[end])) end++;
            var build = CurrentBuildCodeFormatter.Format(plans[start].BuildCode);
            var returns = plans.Skip(start).Take(end - start).ToArray();
            stretches.Add(new(returns, worn is not null && worn != build,
                result.UnlockMilestones.Where(milestone => returns.Any(plan => plan.ReturnAtUtc == milestone.ReturnAtUtc)).ToArray()));
            worn = build;
        }
        return stretches;

        // Visiting a sector for the first time opens nothing by itself, so it does not break a repeat.
        bool Unlocks(VoyagePlan plan) => result.UnlockMilestones.Any(milestone =>
            milestone.Kind != UnlockMilestoneKind.SectorExplored && milestone.ReturnAtUtc == plan.ReturnAtUtc);
        static bool Continues(VoyagePlan first, VoyagePlan next) => first.BuildCode == next.BuildCode &&
            Equals(first.UnlockObjective, next.UnlockObjective) && first.Route.SequenceEqual(next.Route);
    }

    /// <summary>What these voyages open in the forecast, then why the route was chosen. The first part is the one to keep when space is short.</summary>
    public string Purpose(Func<uint, string> pointName)
    {
        var objective = First.UnlockObjective;
        var forSlot = objective is { Kind: UnlockObjectiveKind.ExploreSubmarineSlot };
        var opened = Opened(pointName);
        if (opened.Count == 0)
            return objective is null ? "Best EXP per hour" : forSlot ? "Toward a submarine slot" : $"To unlock {pointName(objective.TargetPoint)}";
        var done = $"Unlocks {string.Join(", ", opened)}";
        return objective is null ? $"{done}, best EXP per hour"
            : forSlot ? OpensSlot ? done : $"{done}, toward a slot"
            : Sectors.Contains(objective.TargetPoint) ? done : $"{done}, then {pointName(objective.TargetPoint)}";
    }

    private bool OpensSlot => Milestones.Any(milestone => milestone.Kind == UnlockMilestoneKind.SubmarineSlotUnlocked);
    private IEnumerable<uint> Sectors => Milestones.Where(milestone => milestone.Kind == UnlockMilestoneKind.SectorUnlocked).Select(milestone => milestone.UnlockedPoint);

    /// <summary>Everything these voyages open, in words and with the rarest first.</summary>
    public IReadOnlyList<string> Opened(Func<uint, string> pointName)
    {
        var opened = new List<string>();
        if (OpensSlot) opened.Add("a submarine slot");
        if (Milestones.Any(milestone => milestone.Kind == UnlockMilestoneKind.MapUnlocked)) opened.Add("a map");
        opened.AddRange(Sectors.Select(pointName));
        return opened;
    }

    /// <summary>The purpose in full, for the tooltip.</summary>
    public string Reason(Func<uint, string> pointName)
    {
        if (First.UnlockObjective is not { } objective) return "The best EXP per hour among the routes available by then.";
        var (visit, target) = (pointName(objective.RequiredPoint), pointName(objective.TargetPoint));
        var longer = First.LongerThanLimit ? " It takes longer than your limit, because no voyage within the limit gets there." : "";
        return objective.Kind switch
        {
            UnlockObjectiveKind.ExploreSubmarineSlot when objective.RequiredPoint == objective.TargetPoint => $"Visit {target} to get the next submarine slot.",
            UnlockObjectiveKind.ExploreSubmarineSlot => $"Visit {visit} for a chance to discover {target}, on the way to the next submarine slot.",
            UnlockObjectiveKind.MainProgression => $"Visit {visit} for a chance to discover {target}, the next step across the map.",
            _ => $"Visit {visit} for a chance to discover {target}.",
        } + longer;
    }

    /// <summary>What has to be unlocked before this route can be sent, a sentence for each submarine expected to do it.</summary>
    public IReadOnlyList<string> Needs(EtaResult fleet, Func<uint, string> pointName)
        => First.RequiredProjectedUnlocks.GroupBy(point => fleet.UnlockMilestones.FirstOrDefault(milestone =>
                milestone.Kind == UnlockMilestoneKind.SectorUnlocked && milestone.UnlockedPoint == point)?.SubmarineId)
            .Select(group =>
            {
                var sectors = string.Join(", ", group.Select(pointName));
                if (group.Key == First.SubmarineId) return $"Needs earlier unlocks: {sectors}.";
                var mate = fleet.PerSubResults.FirstOrDefault(sub => sub.SubmarineId == group.Key)?.SubmarineName ??
                    fleet.NewSubmarines.Where(item => -item.Number == group.Key).Select(item => $"submarine {item.Number}, once it is built,").FirstOrDefault();
                return mate is not null ? $"Needs {mate} to unlock {sectors} first." : $"Not open yet: {sectors}.";
            }).ToArray();
}
