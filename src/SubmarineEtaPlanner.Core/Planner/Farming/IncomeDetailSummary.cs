namespace SubmarineEtaPlanner.Planner;

// Only lift a field out of the submarine table when its value and tooltip agree.
internal readonly record struct IncomeDetailSummary(
    bool SharedBuild, bool SharedRank = false, bool SharedRoute = false,
    bool SharedCycle = false, bool AllExact = false)
{
    public static IncomeDetailSummary ForHistory(IReadOnlyList<IncomeSubmarineMetrics> subs)
    {
        if (subs.Count == 0) return default;
        var first = subs[0];
        return new(
            SharedBuild: first.CurrentBuild.IsAvailable && subs.All(sub => sub.CurrentBuild == first.CurrentBuild),
            SharedRank: subs.All(sub => sub.Rank == first.Rank));
    }

    public static IncomeDetailSummary ForProjection(IReadOnlyList<IncomeSubmarineProjection> subs)
    {
        if (subs.Count == 0) return default;
        var first = subs[0];
        return new(
            SharedBuild: first.Build.IsAvailable && subs.All(sub => sub.Build == first.Build),
            SharedRoute: first.Route.Count > 0 && subs.All(sub =>
                sub.RouteSource == first.RouteSource && sub.Route.SequenceEqual(first.Route)),
            SharedCycle: first.FullCycleDuration.HasValue && subs.All(sub =>
                sub.FullCycleDuration == first.FullCycleDuration &&
                sub.VoyageDuration == first.VoyageDuration && sub.CollectionDelay == first.CollectionDelay),
            AllExact: subs.All(sub => sub.IsAvailable && !sub.IsApproximate));
    }
}
