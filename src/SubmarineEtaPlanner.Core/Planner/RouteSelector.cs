namespace SubmarineEtaPlanner.Planner;

public sealed class RouteSelector(ISubmarineCatalog catalog, RouteUnlockGraph unlockGraph)
{
    private const int LongerStepHours = 12;

    public RouteCandidate SelectNextRoute(
        SubmarineState submarine,
        UnlockState unlockState,
        SubmarineBuild build,
        EtaSettings settings,
        bool fleetMode,
        DateTimeOffset? deadlineUtc = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var objective = unlockGraph.GetNextObjective(
            unlockState,
            settings,
            build.Rank,
            settings.TargetRank,
            fleetMode);

        if (objective is not null)
        {
            var required = SectorMask.From([objective.RequiredPoint]);
            var objectiveResult = FindBest(build, unlockState, required, settings, deadlineUtc, cancellationToken);
            if (objectiveResult is null && settings.AllowLongerUnlockVoyages && settings.GetEffectiveDurationLimitHours() > 0)
                objectiveResult = FindLonger(build, unlockState, required, settings, deadlineUtc, cancellationToken);
            if (objectiveResult is not null)
            {
                return ReservePendingUnlocks(
                    objectiveResult with
                    {
                        AdvancesUnlockObjective = true,
                        UnlockObjective = objective,
                    },
                    unlockState,
                    fleetMode);
            }
        }

        var fallback = FindBest(
            build,
            unlockState,
            new SectorMask(),
            settings,
            deadlineUtc,
            cancellationToken);
        if (fallback is not null)
            return ReservePendingUnlocks(fallback, unlockState, fleetMode);

        return new RouteCandidate(
            [],
            0,
            TimeSpan.Zero,
            0,
            [],
            settings.EtaModel,
            settings.GetEffectiveDurationLimitHours() > 0);
    }

    /// <summary>The best route that is only as much over the limit as it has to be, in steps of half a day.</summary>
    private RouteCandidate? FindLonger(
        SubmarineBuild build,
        UnlockState unlockState,
        SectorMask required,
        EtaSettings settings,
        DateTimeOffset? deadlineUtc,
        CancellationToken cancellationToken)
    {
        // Without any limit first: a sector out of range needs no further search.
        if (Within(0) is not { } any) return null;
        for (var hours = settings.GetEffectiveDurationLimitHours() + LongerStepHours; any.Duration > TimeSpan.FromHours(hours); hours += LongerStepHours)
            if (Within(hours) is { } shorter) return shorter with { LongerThanLimit = true };
        return any with { LongerThanLimit = true };

        RouteCandidate? Within(int hours) => FindBest(build, unlockState, required,
            settings with { DurationLimitHours = hours, PracticalMaxVoyageHours = hours }, deadlineUtc, cancellationToken);
    }

    private RouteCandidate? FindBest(
        SubmarineBuild build,
        UnlockState unlockState,
        SectorMask mustInclude,
        EtaSettings settings,
        DateTimeOffset? deadlineUtc,
        CancellationToken cancellationToken)
        => catalog.FindBestRoute(new RouteSearchRequest(
            build,
            unlockState.UnlockedPoints,
            SectorMask.From(unlockState.UnlockedPoints),
            mustInclude,
            settings,
            ExcludedSectors(unlockState, settings),
            deadlineUtc,
            cancellationToken)).Route;

    /// <summary>
    /// Enough submarines trying an unlock only means that nobody else has to go for it. Its sector stays open:
    /// it is often part of the best route, and passing through is one more chance at the unlock.
    /// Only a certain unlock makes another visit pointless.
    /// </summary>
    private SectorMask ExcludedSectors(UnlockState unlockState, EtaSettings settings)
        => settings.UnlockSuccessProbability >= 1.0
            ? SectorMask.From(unlockGraph.GetSaturatedUnlockSourcePoints(unlockState, settings))
            : default;

    private RouteCandidate ReservePendingUnlocks(RouteCandidate route, UnlockState unlockState, bool fleetMode)
    {
        var unlocks = fleetMode
            ? unlockGraph.ReserveRoute(route.Route, unlockState)
            : unlockGraph.GetUnlockTargetsForRoute(route.Route, unlockState, rank: int.MaxValue);

        return route with { UnlockTargets = unlocks };
    }
}
