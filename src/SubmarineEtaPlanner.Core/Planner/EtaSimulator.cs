namespace SubmarineEtaPlanner.Planner;

public sealed class EtaSimulator(
    BuildResolver buildResolver,
    RouteUnlockGraph unlockGraph,
    RouteSelector routeSelector,
    ISubmarineCatalog catalog) : IEtaSimulator
{
    private const int TargetProbabilitySamples = 256;
    private const int MinimumProbabilitySamples = 64;

    public EtaResult Simulate(FcState fc, EtaSettings settings, DateTimeOffset now)
        => Simulate(fc, settings, now, null, CancellationToken.None);

    public EtaResult Simulate(FcState fc, EtaSettings settings, DateTimeOffset now, DateTimeOffset? deadlineUtc)
        => Simulate(fc, settings, now, deadlineUtc, CancellationToken.None);

    public EtaResult Simulate(
        FcState fc,
        EtaSettings settings,
        DateTimeOffset now,
        DateTimeOffset? deadlineUtc,
        CancellationToken cancellationToken)
        => Simulate(
            fc,
            settings,
            EtaSimulationScope.CreateDefault(fc, settings.TargetRank),
            now,
            deadlineUtc,
            cancellationToken);

    public EtaResult Simulate(
        FcState fc,
        EtaSettings settings,
        EtaSimulationScope scope,
        DateTimeOffset now,
        DateTimeOffset? deadlineUtc,
        CancellationToken cancellationToken)
        => SimulateProbabilistic(fc, settings, scope, now, deadlineUtc, cancellationToken);

    private EtaResult SimulateTrial(
        FcState fc,
        EtaSettings settings,
        EtaSimulationScope scope,
        DateTimeOffset now,
        DateTimeOffset? deadlineUtc,
        CancellationToken cancellationToken,
        Func<UnlockRule, bool> unlockSucceeded)
        => settings.SimulationMode switch
        {
            SimulationMode.OptimisticPerSub => SimulateOptimistic(fc, settings, scope, now, deadlineUtc, cancellationToken, unlockSucceeded),
            _ => SimulateFleet(fc, settings, scope, now, deadlineUtc, cancellationToken, unlockSucceeded),
        };

    private EtaResult SimulateProbabilistic(
        FcState fc,
        EtaSettings settings,
        EtaSimulationScope scope,
        DateTimeOffset now,
        DateTimeOffset? deadlineUtc,
        CancellationToken cancellationToken)
    {
        var targetIds = GetTargetSubmarineIds(fc, scope);
        if (targetIds.Count == 0)
            return CreateNoTargetResult(fc, settings, now);

        var trialScope = new EtaSimulationScope(targetIds)
        {
            NewSubmarines = Math.Clamp(scope.NewSubmarines, 0, Math.Max(0, FcState.MaximumSubmarines - fc.Submarines.Count)),
        };
        var probability = Math.Clamp(settings.UnlockSuccessProbability, 0.01, 1.0);
        var trials = new List<EtaResult>(TargetProbabilitySamples);
        var stoppedByDeadline = false;
        for (var sample = 0; sample < TargetProbabilitySamples; sample++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sample > 0 && IsTimedOut(deadlineUtc))
            {
                stoppedByDeadline = true;
                break;
            }

            var random = new Random(CreateDeterministicSeed(fc, settings, sample));
            var trial = SimulateTrial(
                fc,
                settings,
                trialScope,
                now,
                deadlineUtc,
                cancellationToken,
                _ => random.NextDouble() < probability);
            trials.Add(trial);
            if (!trial.IsComplete && IsTimedOut(deadlineUtc))
            {
                stoppedByDeadline = true;
                break;
            }
            if ((sample + 1) >= MinimumProbabilitySamples &&
                (sample + 1) % 32 == 0 &&
                ProbabilityForecastConverged(trials, now))
            {
                break;
            }
        }

        return AggregateProbabilityTrials(fc, settings, now, trials, stoppedByDeadline, trialScope.NewSubmarines);
    }

    private EtaResult SimulateOptimistic(
        FcState fc,
        EtaSettings settings,
        EtaSimulationScope scope,
        DateTimeOffset now,
        DateTimeOffset? deadlineUtc,
        CancellationToken cancellationToken,
        Func<UnlockRule, bool> unlockSucceeded)
    {
        var targetIds = GetTargetSubmarineIds(fc, scope);
        var results = new List<PerSubEtaResult>();
        var allPlans = new List<VoyagePlan>();
        var allMilestones = new List<UnlockMilestone>();
        var warnings = new List<string>();
        string? timeLimitReason = null;
        var trialTimedOut = false;

        foreach (var sub in fc.Submarines.Where(submarine => targetIds.Contains(submarine.SubmarineId)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsTimedOut(deadlineUtc))
            {
                timeLimitReason = CreateTimeLimitReason(fc);
                warnings.Add(timeLimitReason);
                break;
            }

            var trialFc = fc with
            {
                Submarines = fc.Submarines
                    .Where(candidate =>
                        candidate.SubmarineId == sub.SubmarineId ||
                        !targetIds.Contains(candidate.SubmarineId))
                    .ToArray(),
            };
            var trial = SimulateFleet(
                trialFc,
                settings,
                new EtaSimulationScope(new HashSet<long> { sub.SubmarineId }),
                now,
                deadlineUtc,
                cancellationToken,
                unlockSucceeded,
                fleetRouteSelection: false);
            var result = trial.PerSubResults.Single(candidate => candidate.SubmarineId == sub.SubmarineId);
            results.Add(result);
            allPlans.AddRange(trial.PlannedRoutes);
            allMilestones.AddRange(trial.UnlockMilestones);
            warnings.AddRange(trial.Warnings);
            trialTimedOut |= trial.TimedOut;
        }

        // On its own as well: each one starts on the first visit on which any of the others opens a slot for it.
        var newSubmarines = new List<NewSubmarineForecast>();
        if (scope.NewSubmarines > 0)
        {
            var free = unlockGraph.CountOpenSlots(fc.ExploredPoints) - fc.Submarines.Count;
            var opened = allMilestones
                .Where(milestone => milestone.Kind == UnlockMilestoneKind.SubmarineSlotUnlocked)
                .GroupBy(milestone => milestone.UnlockedPoint)
                .Select(slot => slot.Min(milestone => milestone.ReturnAtUtc))
                .Order()
                // Fewer slots than submarines means that visits are missing from the data: these slots are in use.
                .Skip(Math.Max(0, -free));
            foreach (var builtAt in Enumerable.Repeat(now, Math.Max(0, free)).Concat(opened).Take(scope.NewSubmarines))
            {
                var submarine = CreateNewSubmarine(fc, fc.Submarines.Count + newSubmarines.Count + 1, settings);
                // The slot is only open because of what the others found by then, so that is open to the new one as well.
                var found = allMilestones.Where(milestone => milestone.ReturnAtUtc <= builtAt)
                    .ToLookup(milestone => milestone.Kind, milestone => milestone.UnlockedPoint);
                var trial = SimulateFleet(
                    fc with
                    {
                        Submarines = [submarine],
                        UnlockedPoints = fc.UnlockedPoints.Concat(found[UnlockMilestoneKind.SectorUnlocked]).ToHashSet(),
                        ExploredPoints = fc.ExploredPoints.Concat(found[UnlockMilestoneKind.SectorExplored]).ToHashSet(),
                    },
                    settings,
                    new EtaSimulationScope(new HashSet<long> { submarine.SubmarineId }),
                    builtAt,
                    deadlineUtc,
                    cancellationToken,
                    unlockSucceeded,
                    fleetRouteSelection: false);
                newSubmarines.Add(CreateNewSubmarineForecast(trial.PerSubResults.Single(), builtAt));
                allPlans.AddRange(trial.PlannedRoutes);
                warnings.AddRange(trial.Warnings);
                trialTimedOut |= trial.TimedOut;
            }
        }

        var distinctMilestones = allMilestones.Distinct().ToArray();
        results.AddRange(fc.Submarines
            .Where(submarine => !targetIds.Contains(submarine.SubmarineId))
            .Select(submarine => CreatePassiveResult(
                submarine,
                now,
                distinctMilestones
                    .Where(milestone => milestone.SubmarineId == submarine.SubmarineId)
                    .ToArray())));

        return CreateEtaResult(
            fc,
            settings,
            targetIds,
            now,
            results,
            allPlans,
            distinctMilestones,
            warnings,
            timeLimitReason,
            timedOut: timeLimitReason is not null || trialTimedOut,
            newSubmarines);
    }

    private EtaResult SimulateFleet(
        FcState fc,
        EtaSettings settings,
        EtaSimulationScope scope,
        DateTimeOffset now,
        DateTimeOffset? deadlineUtc,
        CancellationToken cancellationToken,
        Func<UnlockRule, bool> unlockSucceeded,
        bool fleetRouteSelection = true)
    {
        var targetIds = GetTargetSubmarineIds(fc, scope);
        var unlockState = CreateUnlockState(fc);
        var states = fc.Submarines.ToDictionary(
            s => s.SubmarineId,
            s => new MutableSubState(
                s,
                targetIds.Contains(s.SubmarineId) && s.Rank < settings.TargetRank
                    ? GetStartingAvailableTime(s, settings, now)
                    : now,
                s.Rank,
                s.CurrentExp,
                s.NextLevelExp,
                targetIds.Contains(s.SubmarineId)));

        var queue = new PriorityQueue<long, DateTimeOffset>();
        var plans = new List<VoyagePlan>();
        var warnings = new List<string>();
        var finished = new HashSet<long>();
        var perSubPlans = states.Keys.ToDictionary(id => id, _ => new List<VoyagePlan>());
        var perSubWarnings = states.Keys.ToDictionary(id => id, _ => new List<string>());
        // Explicit reasons a submarine stopped before its target; warnings stay display-only.
        var perSubIncompleteReasons = new Dictionary<long, string>();
        string? timeLimitReason = null;
        var newStates = new List<(MutableSubState State, DateTimeOffset BuiltAtUtc)>();
        var awaited = targetIds.ToHashSet();

        foreach (var state in states.Values)
        {
            if (state.IncludedInLevelingTarget && state.Rank >= settings.TargetRank)
            {
                state.CurrentVoyageApplied = true;
                finished.Add(state.Source.SubmarineId);
                continue;
            }

            var currentRoute = GetKnownCurrentRoute(state.Source);
            if (currentRoute.Count > 0 && state.Source.CurrentVoyageKnown)
            {
                var currentBuild = catalog.ResolveBuild(state.Source.BuildParts, state.Rank) ??
                                   buildResolver.ResolveBuildForRank(state.Rank, settings);
                var currentReturn = GetProjectedCollectionAt(state.Source, settings, now);
                var reservedUnlocks = unlockGraph.ReserveRoute(currentRoute, unlockState);
                state.PendingVoyage = new PendingVoyage(
                    currentRoute,
                    currentBuild.Code,
                    catalog.CalculateExp(currentRoute, currentBuild, settings.GetEffectiveExpMode()),
                    now,
                    currentReturn,
                    currentReturn - now,
                    1,
                    settings.EtaModel,
                    DurationCapApplied: false,
                    IsCurrentVoyage: true,
                    ReservedUnlockTargets: reservedUnlocks,
                    UnlockObjective: null);
                state.NextAvailableAt = currentReturn;
                state.CurrentVoyageApplied = true;
            }

            if (!state.IncludedInLevelingTarget && state.PendingVoyage is null)
            {
                state.CurrentVoyageApplied = true;
                finished.Add(state.Source.SubmarineId);
                continue;
            }

            if (!state.Source.HasUnconfirmedVoyage && currentRoute.Count == 0)
                state.CurrentVoyageApplied = true;

            queue.Enqueue(state.Source.SubmarineId, state.NextAvailableAt);
        }

        foreach (var submarineId in BuildInOpenSlots(now)) queue.Enqueue(submarineId, now);
        while (queue.Count > 0 && awaited.Any(targetId => !finished.Contains(targetId)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsTimedOut(deadlineUtc))
            {
                timeLimitReason = CreateTimeLimitReason(fc);
                warnings.Add(timeLimitReason);
                break;
            }

            queue.TryDequeue(out var firstSubmarineId, out var eventAt);
            var dueSubmarines = new List<long> { firstSubmarineId };
            while (queue.TryPeek(out var nextSubmarineId, out var nextEventAt) && nextEventAt == eventAt)
            {
                queue.Dequeue();
                dueSubmarines.Add(nextSubmarineId);
            }

            var readyToDispatch = new List<long>();
            foreach (var submarineId in dueSubmarines)
            {
                var mutable = states[submarineId];
                if (finished.Contains(submarineId))
                    continue;

                if (mutable.PendingVoyage is not null)
                {
                    var completedPlan = CompletePendingVoyage(mutable, unlockState, settings, unlockSucceeded);
                    mutable.PendingVoyage = null;
                    if (completedPlan is not null)
                    {
                        mutable.VoyageCount += completedPlan.RepeatCount;
                        perSubPlans[submarineId].Add(completedPlan);
                        plans.Add(completedPlan);
                    }
                }

                if (!mutable.IncludedInLevelingTarget)
                {
                    finished.Add(submarineId);
                    continue;
                }

                if (!mutable.CurrentVoyageApplied && mutable.Source.HasUnconfirmedVoyage)
                {
                    var warning = $"Current voyage route is unknown for {mutable.Source.Name}.";
                    warnings.Add(warning);
                    perSubWarnings[submarineId].Add(warning);
                    mutable.CurrentVoyageApplied = true;
                    if (settings.UnknownCurrentVoyagePolicy == UnknownCurrentVoyagePolicy.BlockSimulation)
                    {
                        perSubIncompleteReasons.TryAdd(submarineId, warning);
                        finished.Add(submarineId);
                        continue;
                    }
                }

                if (mutable.Rank >= settings.TargetRank)
                {
                    finished.Add(submarineId);
                    continue;
                }

                readyToDispatch.Add(submarineId);
            }

            readyToDispatch.AddRange(BuildInOpenSlots(eventAt));
            foreach (var submarineId in readyToDispatch)
            {
                var mutable = states[submarineId];
                if (mutable.VoyageCount >= settings.SimulationSafetyVoyageCapPerSubmarine)
                {
                    var warning = $"Simulation stopped for {mutable.Source.Name} at the {settings.SimulationSafetyVoyageCapPerSubmarine}-voyage cap.";
                    warnings.Add(warning);
                    perSubWarnings[submarineId].Add(warning);
                    perSubIncompleteReasons.TryAdd(submarineId, warning);
                    finished.Add(submarineId);
                    continue;
                }

                var build = buildResolver.ResolveBuildForRank(mutable.Rank, settings);
                var route = routeSelector.SelectNextRoute(
                    mutable.Source,
                    unlockState,
                    build,
                    settings,
                    fleetMode: fleetRouteSelection,
                    deadlineUtc,
                    cancellationToken);
                if (route.Route.Count == 0 || route.Exp == 0)
                {
                    var limit = settings.GetEffectiveDurationLimitHours();
                    var warning = limit > 0
                        ? $"No valid route found for {mutable.Source.Name} within the {limit}-hour limit. Check the longest voyage in Settings, the build and unlocked sectors."
                        : $"No valid route found for {mutable.Source.Name}. Check the build and unlocked sectors.";
                    warnings.Add(warning);
                    perSubWarnings[submarineId].Add(warning);
                    perSubIncompleteReasons.TryAdd(submarineId, warning);
                    finished.Add(submarineId);
                    continue;
                }

                queue.TryPeek(out _, out var nextFleetEventAt);
                var batchCount = CalculateBatchCount(
                    route,
                    unlockState,
                    settings,
                    mutable.Rank,
                    mutable.CurrentExp,
                    mutable.NextLevelExp,
                    mutable.VoyageCount,
                    mutable.NextAvailableAt,
                    readyToDispatch.Count > 1
                        ? mutable.NextAvailableAt
                        : queue.Count > 0 ? nextFleetEventAt : null);
                mutable.PendingVoyage = CreatePendingVoyage(
                    route,
                    build.Code,
                    settings,
                    mutable.NextAvailableAt,
                    batchCount);
                mutable.NextAvailableAt = mutable.PendingVoyage.ReturnAtUtc;
                queue.Enqueue(submarineId, mutable.NextAvailableAt);
            }
        }

        return CreateEtaResult(
            fc,
            settings,
            targetIds,
            now,
            states.Values.Where(state => newStates.All(item => item.State != state)).Select(CreateResult).ToArray(),
            plans,
            unlockState.UnlockMilestones,
            warnings,
            timeLimitReason,
            timedOut: timeLimitReason is not null,
            newStates.Select(item => CreateNewSubmarineForecast(CreateResult(item.State), item.BuiltAtUtc)).ToArray());

        // The slot is found when the voyage is collected, so the new submarine is built and sent on the same visit.
        IReadOnlyList<long> BuildInOpenSlots(DateTimeOffset at)
        {
            if (newStates.Count >= scope.NewSubmarines) return [];
            var built = new List<long>();
            var open = unlockGraph.CountOpenSlots(unlockState.ExploredPoints);
            while (newStates.Count < scope.NewSubmarines && states.Count < open)
            {
                var submarine = CreateNewSubmarine(fc, states.Count + 1, settings);
                var state = new MutableSubState(submarine, at, submarine.Rank, submarine.CurrentExp, submarine.NextLevelExp, includedInLevelingTarget: true)
                {
                    CurrentVoyageApplied = true,
                };
                states.Add(submarine.SubmarineId, state);
                perSubPlans.Add(submarine.SubmarineId, []);
                perSubWarnings.Add(submarine.SubmarineId, []);
                awaited.Add(submarine.SubmarineId);
                newStates.Add((state, at));
                built.Add(submarine.SubmarineId);
            }
            return built;
        }

        PerSubEtaResult CreateResult(MutableSubState state)
        {
            if (!state.IncludedInLevelingTarget)
            {
                return CreatePassiveResult(
                    state.Source,
                    now,
                    unlockState.UnlockMilestones
                        .Where(milestone => milestone.SubmarineId == state.Source.SubmarineId)
                        .ToArray());
            }

            var subPlans = perSubPlans[state.Source.SubmarineId];
            var firstPlan = subPlans.FirstOrDefault();
            var etaAt = state.NextAvailableAt;
            var build = firstPlan?.BuildCode ?? buildResolver.GetBuildCodeForRank(state.Source.Rank, settings);
            var subWarnings = perSubWarnings[state.Source.SubmarineId].ToList();
            var incompleteReason = perSubIncompleteReasons.GetValueOrDefault(state.Source.SubmarineId);
            var status = state.Rank >= settings.TargetRank && incompleteReason is null
                ? CalculationStatus.Complete
                : CalculationStatus.Partial;
            var reason = status == CalculationStatus.Complete
                ? null
                : incompleteReason ??
                  timeLimitReason ??
                  $"{state.Source.Name} reached rank {state.Rank}, below target rank {settings.TargetRank}.";

            if (status != CalculationStatus.Complete && reason is not null && !subWarnings.Contains(reason))
                subWarnings.Add(reason);

            return new PerSubEtaResult(
                state.Source.SubmarineId,
                state.Source.Name,
                state.Source.Rank,
                state.Rank,
                etaAt,
                etaAt - now,
                state.VoyageCount,
                build,
                firstPlan?.Route ?? [],
                subPlans.ToArray(),
                unlockState.UnlockMilestones.Where(m => m.SubmarineId == state.Source.SubmarineId).ToArray(),
                subWarnings,
                status,
                reason)
            {
                CurrentRoute = GetCurrentRoute(state.Source),
                CurrentReturnAtUtc = GetCurrentReturnAtUtc(state.Source),
                CurrentVoyageUnknown = state.Source.HasUnconfirmedVoyage,
                IncludedInLevelingTarget = true,
            };
        }
    }

    /// <summary>The next submarine of the FC as it leaves the workshop. Its number keeps it apart from recorded ones, which never have a negative ID.</summary>
    private SubmarineState CreateNewSubmarine(FcState fc, int number, EtaSettings settings) => new(
        fc.FcId,
        -number,
        $"Submarine {number}",
        1,
        0,
        catalog.ApplyExp(1, 0, 0, settings.TargetRank).NextLevelExp,
        SubmarineBuildParts.Empty,
        DateTimeOffset.MinValue,
        [],
        false,
        []);

    private static NewSubmarineForecast CreateNewSubmarineForecast(PerSubEtaResult result, DateTimeOffset builtAt)
        => new((int)-result.SubmarineId, builtAt, result.IsComplete ? result.EtaAtUtc : null, result.VoyageCount)
        {
            IncompleteReason = result.IncompleteReason,
        };

    private PendingVoyage CreatePendingVoyage(
        RouteCandidate route,
        string buildCode,
        EtaSettings settings,
        DateTimeOffset departAt,
        int repeatCount)
    {
        var perVoyageDuration = route.Duration + TimeSpan.FromMinutes(settings.CollectionDelayMinutes);
        return new PendingVoyage(
            route.Route,
            buildCode,
            route.Exp,
            departAt,
            departAt + TimeSpan.FromTicks(perVoyageDuration.Ticks * repeatCount),
            perVoyageDuration,
            repeatCount,
            route.EtaModel,
            route.DurationCapApplied,
            IsCurrentVoyage: false,
            ReservedUnlockTargets: route.UnlockTargets,
            UnlockObjective: route.UnlockObjective,
            LongerThanLimit: route.LongerThanLimit);
    }

    private VoyagePlan? CompletePendingVoyage(
        MutableSubState state,
        UnlockState unlockState,
        EtaSettings settings,
        Func<UnlockRule, bool> unlockSucceeded)
    {
        var pending = state.PendingVoyage!;
        var rankBefore = state.Rank;
        var expBefore = state.CurrentExp;
        var gainedExp = state.IncludedInLevelingTarget
            ? checked((uint)Math.Min(
                (ulong)uint.MaxValue,
                (ulong)pending.ExpPerVoyage * (ulong)pending.RepeatCount))
            : 0;
        var rankResult = state.IncludedInLevelingTarget
            ? catalog.ApplyExp(state.Rank, state.CurrentExp, gainedExp, settings.TargetRank)
            : (state.Rank, state.CurrentExp, state.NextLevelExp);
        unlockGraph.ReleaseRouteReservations(pending.ReservedUnlockTargets, unlockState);
        var unlocks = unlockGraph.MarkRouteReturn(
            pending.Route,
            unlockState,
            state.Source.SubmarineId,
            pending.ReturnAtUtc,
            unlockSucceeded);

        state.Rank = rankResult.Rank;
        state.CurrentExp = rankResult.CurrentExp;
        state.NextLevelExp = rankResult.NextLevelExp;
        state.NextAvailableAt = pending.ReturnAtUtc;

        if (pending.IsCurrentVoyage)
            return null;

        return new VoyagePlan(
            state.Source.SubmarineId,
            state.Source.Name,
            pending.DepartAtUtc,
            pending.ReturnAtUtc,
            pending.BuildCode,
            pending.Route,
            gainedExp,
            rankBefore,
            rankResult.Rank,
            expBefore,
            rankResult.CurrentExp,
            unlocks,
            pending.RepeatCount > 1 ? [$"Batched {pending.RepeatCount} identical voyages."] : [],
            pending.ReturnAtUtc - pending.DepartAtUtc,
            pending.ExpPerVoyage / Math.Max(pending.PerVoyageDuration.TotalHours, 0.01),
            pending.EtaModel,
            pending.DurationCapApplied,
            pending.RepeatCount,
            pending.ExpPerVoyage,
            pending.PerVoyageDuration)
        {
            UnlockObjective = pending.UnlockObjective,
            LongerThanLimit = pending.LongerThanLimit,
        };
    }

    private static int CalculateBatchCount(
        RouteCandidate route,
        UnlockState unlockState,
        EtaSettings settings,
        int rank,
        uint currentExp,
        uint nextLevelExp,
        int voyageCount,
        DateTimeOffset departAt,
        DateTimeOffset? nextFleetEventAt)
    {
        if (!CanBatch(route, unlockState, settings))
            return 1;

        var remainingCap = settings.SimulationSafetyVoyageCapPerSubmarine - voyageCount;
        if (remainingCap <= 1)
            return 1;

        var expNeeded = nextLevelExp > currentExp ? nextLevelExp - currentExp : nextLevelExp;
        if (expNeeded == 0 || rank >= settings.TargetRank)
            return 1;

        var voyagesToNextRank = (int)Math.Ceiling(expNeeded / (double)Math.Max(route.Exp, 1));
        var batchCount = Math.Clamp(voyagesToNextRank, 1, remainingCap);
        if (nextFleetEventAt is not null)
        {
            var perVoyageDuration = route.Duration + TimeSpan.FromMinutes(settings.CollectionDelayMinutes);
            if (perVoyageDuration > TimeSpan.Zero)
            {
                var availableTicks = Math.Max(0, (nextFleetEventAt.Value - departAt).Ticks);
                var voyagesBeforeEvent = (int)(availableTicks / perVoyageDuration.Ticks);
                if (voyagesBeforeEvent > 0)
                    batchCount = Math.Min(batchCount, voyagesBeforeEvent);
                else
                    batchCount = 1;
            }
        }

        return batchCount;
    }

    private static bool CanBatch(RouteCandidate route, UnlockState unlockState, EtaSettings settings)
    {
        if (settings.EtaModel != EtaModel.PracticalLeveling || route.AdvancesUnlockObjective)
            return false;
        if (route.UnlockTargets.Count > 0)
            return false;
        if (route.Route.Any(point => !unlockState.ExploredPoints.Contains(point)))
            return false;

        return true;
    }

    private static IReadOnlyList<uint> GetKnownCurrentRoute(SubmarineState sub)
        => sub.ManualCurrentRouteOverride.Count > 0
            ? sub.ManualCurrentRouteOverride
            : sub.CurrentRoute;

    private static IReadOnlyList<uint> GetCurrentRoute(SubmarineState sub)
    {
        if (!sub.CurrentVoyageKnown)
            return [];

        return GetKnownCurrentRoute(sub).ToArray();
    }

    private static DateTimeOffset? GetCurrentReturnAtUtc(SubmarineState sub)
        => sub.HasUnconfirmedVoyage || sub.CurrentVoyageKnown && GetKnownCurrentRoute(sub).Count > 0
            ? sub.ReturnAtUtc
            : null;

    private static UnlockState CreateUnlockState(FcState fc) => new(
        new HashSet<uint>(fc.UnlockedPoints),
        new HashSet<uint>(fc.ExploredPoints),
        [],
        [])
    {
        KnownSubmarineSlots = Math.Clamp(fc.Submarines.Count, 1, 4),
    };

    private static DateTimeOffset GetStartingAvailableTime(SubmarineState sub, EtaSettings settings, DateTimeOffset now)
    {
        return GetCurrentReturnAtUtc(sub) is not null
            ? GetProjectedCollectionAt(sub, settings, now)
            : now;
    }

    private static DateTimeOffset GetProjectedCollectionAt(SubmarineState sub, EtaSettings settings, DateTimeOffset now)
    {
        var expectedCollectionAt = sub.ReturnAtUtc + TimeSpan.FromMinutes(settings.CollectionDelayMinutes);
        return expectedCollectionAt > now ? expectedCollectionAt : now;
    }

    private static bool IsTimedOut(DateTimeOffset? deadlineUtc)
        => deadlineUtc is not null && DateTimeOffset.UtcNow >= deadlineUtc.Value;

    private static string CreateTimeLimitReason(FcState fc)
        => $"Calculation time limit reached for {fc.DisplayName}.";

    internal EtaResult AggregateProbabilityTrials(
        FcState fc,
        EtaSettings settings,
        DateTimeOffset now,
        IReadOnlyList<EtaResult> trials,
        bool stoppedByDeadline,
        int newSubmarines = 0)
    {
        if (trials.Count == 0)
            throw new InvalidOperationException($"No probability samples were produced for {fc.DisplayName}.");

        // A slot that only a few of the simulations open says nothing about the usual course.
        var shown = trials
            .SelectMany(result => result.NewSubmarines)
            .GroupBy(item => item.Number)
            .Count(group => group.Count() * 2 >= trials.Count);
        // The date of the FC is the one of the submarines that are shown. Simulations without all of them would make it
        // earlier than the date of the last one, and submarines that are not shown would make it later.
        trials = trials.Select(result => KeepNewSubmarines(result, shown)).ToArray();
        var completed = trials.Where(result => result.IsComplete).OrderBy(result => result.FcCompletionAtUtc).ToArray();
        var sameFleet = completed.Where(result => result.NewSubmarines.Count == shown).ToArray();
        if (sameFleet.Length == 0) sameFleet = completed;
        var completedRange = completed.Length == 0
            ? null
            : CreatePercentiles(sameFleet.Select(result => result.FcCompletionAtUtc), completed.Length);
        var timedOut = stoppedByDeadline || trials.Any(trial => trial.TimedOut);
        var coverage = DescribeCoverage(trials.Count, completedRange,
            trials.Where(trial => !trial.IsComplete).Select(trial => trial.IncompleteReason));
        var complete = !timedOut && completed.Length == trials.Count && completed.Length >= MinimumProbabilitySamples;
        // Every date comes from the same simulations as the date of the FC, so that none of them can be later.
        IReadOnlyList<EtaResult> dating = complete ? sameFleet : trials;
        // A stopped trial still has a useful route preview, but its stop time is not an ETA.
        var representative = completedRange is null
            ? trials.OrderByDescending(trial => trial.PerSubResults.Count(sub => sub.IncludedInLevelingTarget && sub.IsComplete))
                .ThenByDescending(trial => trial.VoyageCount)
                .First()
            : sameFleet.OrderBy(result => Math.Abs((result.FcCompletionAtUtc - completedRange.P50AtUtc).Ticks))
                .ThenBy(result => result.VoyageCount)
                .First();

        var perSubResults = representative.PerSubResults.Select(selected =>
        {
            if (!selected.IncludedInLevelingTarget)
                return selected;

            // A fleetmate failing must neither discard this submarine's results nor bias its route probabilities.
            var sampled = trials
                .SelectMany(result => result.PerSubResults)
                .Where(result => result.SubmarineId == selected.SubmarineId)
                .ToArray();
            var finished = sampled.Where(result => result.IsComplete).ToArray();
            var range = finished.Length == 0
                ? null
                : CreatePercentiles(
                    dating.SelectMany(result => result.PerSubResults)
                        .Where(result => result.SubmarineId == selected.SubmarineId && result.IsComplete)
                        .Select(result => result.EtaAtUtc),
                    finished.Length);
            // Optimistic simulation can time out before visiting every submarine in the last trial.
            var stops = sampled.Where(result => !result.IsComplete).Select(result => result.IncompleteReason);
            if (sampled.Length < trials.Count)
                stops = stops.Concat(Enumerable.Repeat(CreateTimeLimitReason(fc), trials.Count - sampled.Length));
            var subCoverage = DescribeCoverage(trials.Count, range, stops);
            var reliable = finished.Length == trials.Count && finished.Length >= MinimumProbabilitySamples;
            var forecast = reliable ? range : null;
            var outcomes = sampled
                .Where(result => result.NextRoute.Count > 0)
                .GroupBy(result => string.Join(",", result.NextRoute))
                .Select(group =>
                {
                    var route = group.First().NextRoute.ToArray();
                    return new RouteOutcome(
                        route,
                        group.Count() / (double)Math.Max(1, sampled.Length),
                        route.Where(point => !fc.UnlockedPoints.Contains(point)).Distinct().ToArray());
                })
                .OrderByDescending(outcome => outcome.Probability)
                .ThenBy(outcome => string.Join(",", outcome.Route))
                .ToArray();
            var preview = selected.VoyagePreview.Select(plan => MarkProjectedPlan(plan, fc.UnlockedPoints)).ToArray();

            return selected with
            {
                EtaAtUtc = forecast?.P50AtUtc ?? selected.EtaAtUtc,
                Remaining = forecast is null ? selected.Remaining : forecast.P50AtUtc - now,
                VoyagePreview = preview,
                EtaForecast = forecast,
                Coverage = subCoverage,
                Status = reliable ? CalculationStatus.Complete : CalculationStatus.Partial,
                IncompleteReason = reliable ? null : selected.IncompleteReason ?? subCoverage.Detail,
                NextRouteOutcomes = outcomes,
            };
        }).ToArray();

        // Runs that were cut short are missing from the group, so without enough whole ones there is no date, as for the others.
        var dated = trials.Count >= MinimumProbabilitySamples && trials.All(trial => !trial.TimedOut);
        var toBuild = dating
            .SelectMany(result => result.NewSubmarines)
            .GroupBy(item => item.Number)
            .OrderBy(group => group.Key)
            .Select(group => new NewSubmarineForecast(
                group.Key,
                CreatePercentiles(group.Select(item => item.BuiltAtUtc), group.Count()).P50AtUtc,
                dated && group.All(item => item.ReadyAtUtc is not null)
                    ? CreatePercentiles(group.Select(item => item.ReadyAtUtc!.Value), group.Count()).P50AtUtc
                    : null,
                group.Select(item => item.VoyageCount).Order().ElementAt(group.Count() / 2))
            {
                IncompleteReason = group.Select(item => item.IncompleteReason).FirstOrDefault(item => item is not null),
            })
            .ToArray();

        var sampleWarning = completed.Length < MinimumProbabilitySamples
            ? $"{coverage.Summary} Fleet ETA requires {MinimumProbabilitySamples} minimum probability samples."
            : coverage.Completed < coverage.Attempted ? coverage.Detail : null;
        var warnings = representative.Warnings
            .Concat(sampleWarning is null ? [] : [sampleWarning])
            .Distinct()
            .ToArray();
        var reason = complete
            ? null
            : timedOut
                ? CreateTimeLimitReason(fc)
                : representative.IncompleteReason ?? coverage.Detail;

        return representative with
        {
            PerSubResults = perSubResults,
            FcCompletionAtUtc = completedRange?.P50AtUtc ?? representative.FcCompletionAtUtc,
            PlannedRoutes = representative.PlannedRoutes.Select(plan => MarkProjectedPlan(plan, fc.UnlockedPoints)).ToArray(),
            Warnings = warnings,
            Status = complete ? CalculationStatus.Complete : CalculationStatus.Partial,
            IncompleteReason = reason,
            CompletionForecast = complete ? completedRange : null,
            ActiveUnlockAttempts = GetActiveUnlockAttempts(fc, settings, now),
            Coverage = coverage,
            TimedOut = timedOut,
            NewSubmarines = toBuild,
            NewSubmarinesWithoutSlot = Math.Max(0, newSubmarines - toBuild.Length),
        };
    }

    private static EtaResult KeepNewSubmarines(EtaResult result, int count)
    {
        if (result.NewSubmarines.Count <= count) return result;
        var kept = result.NewSubmarines.Take(count).ToArray();
        var left = result.NewSubmarines.Skip(count).ToArray();
        var targets = result.PerSubResults.Where(item => item.IncludedInLevelingTarget).ToArray();
        // One that does not count cannot be what the forecast is missing either.
        var complete = result.IsComplete || !result.TimedOut && targets.All(item => item.IsComplete) && kept.All(item => item.ReadyAtUtc is not null);
        return result with
        {
            NewSubmarines = kept,
            Status = complete ? CalculationStatus.Complete : result.Status,
            IncompleteReason = complete ? null : result.IncompleteReason,
            Warnings = result.Warnings.Where(warning => left.All(item => item.IncompleteReason != warning)).ToArray(),
            FcCompletionAtUtc = !complete ? result.FcCompletionAtUtc
                : targets.Select(item => item.EtaAtUtc).Concat(kept.Select(item => item.ReadyAtUtc!.Value)).Max(),
            VoyageCount = result.VoyageCount - left.Sum(item => item.VoyageCount),
            PlannedRoutes = result.PlannedRoutes.Where(plan => left.All(item => plan.SubmarineId != -item.Number)).ToArray(),
        };
    }

    private static SimulationCoverage DescribeCoverage(
        int attempted, EtaPercentiles? range, IEnumerable<string?> stopReasons)
    {
        var completed = range?.SampleCount ?? 0;
        var stops = stopReasons
            .GroupBy(reason => reason ?? "The target was not reached.")
            .Select(group => new SimulationStop(group.Key, group.Count()))
            .OrderByDescending(stop => stop.Count)
            .ToArray();
        return new SimulationCoverage(attempted, completed, stops,
            completed >= MinimumProbabilitySamples && completed < attempted ? range : null);
    }

    private static VoyagePlan MarkProjectedPlan(VoyagePlan plan, IReadOnlySet<uint> initiallyUnlocked)
    {
        var required = plan.Route.Where(point => !initiallyUnlocked.Contains(point)).Distinct().ToArray();
        return plan with
        {
            DependsOnProjectedUnlocks = required.Length > 0,
            RequiredProjectedUnlocks = required,
        };
    }

    private IReadOnlyList<UnlockAttemptForecast> GetActiveUnlockAttempts(
        FcState fc,
        EtaSettings settings,
        DateTimeOffset now)
    {
        var state = CreateUnlockState(fc);
        var attempts = new List<(UnlockRule Rule, SubmarineState Submarine)>();
        foreach (var submarine in fc.Submarines.Where(submarine => submarine.ReturnAtUtc > now && submarine.CurrentVoyageKnown))
        {
            var route = submarine.ManualCurrentRouteOverride.Count > 0
                ? submarine.ManualCurrentRouteOverride
                : submarine.CurrentRoute;
            foreach (var source in route.Distinct())
            {
                var rule = unlockGraph.GetNextLockedRuleForSource(source, state, submarine.Rank);
                if (rule is not null)
                    attempts.Add((rule, submarine));
            }
        }

        var probability = Math.Clamp(settings.UnlockSuccessProbability, 0.01, 1.0);
        return attempts
            .GroupBy(item => (item.Rule.SourcePoint, item.Rule.UnlocksPoint))
            .Select(group =>
            {
                var submarines = group.Select(item => item.Submarine).DistinctBy(submarine => submarine.SubmarineId).ToArray();
                return new UnlockAttemptForecast(
                    group.Key.SourcePoint,
                    group.Key.UnlocksPoint,
                    submarines.Select(submarine => submarine.SubmarineId).ToArray(),
                    submarines.Select(submarine => submarine.Name).ToArray(),
                    submarines.Min(submarine => submarine.ReturnAtUtc),
                    submarines.Max(submarine => submarine.ReturnAtUtc),
                    1.0 - Math.Pow(1.0 - probability, submarines.Length));
            })
            .OrderBy(attempt => attempt.LatestReturnAtUtc)
            .ThenBy(attempt => attempt.TargetPoint)
            .ToArray();
    }

    private static EtaPercentiles CreatePercentiles(IEnumerable<DateTimeOffset> values, int sampleCount)
    {
        var ordered = values.OrderBy(value => value).ToArray();
        if (ordered.Length == 0)
            throw new InvalidOperationException("Cannot calculate percentiles without samples.");

        DateTimeOffset At(double percentile)
        {
            var index = (int)Math.Round((ordered.Length - 1) * percentile, MidpointRounding.AwayFromZero);
            return ordered[Math.Clamp(index, 0, ordered.Length - 1)];
        }

        return new EtaPercentiles(At(0.10), At(0.50), At(0.90), sampleCount);
    }

    private static bool ProbabilityForecastConverged(IReadOnlyList<EtaResult> trials, DateTimeOffset now)
    {
        var completed = trials.Where(result => result.IsComplete).Select(result => result.FcCompletionAtUtc).ToArray();
        if (completed.Length < MinimumProbabilitySamples || completed.Length < 64)
            return false;

        var previousCount = completed.Length - 32;
        if (previousCount < 32)
            return false;

        var current = CreatePercentiles(completed, completed.Length);
        var previous = CreatePercentiles(completed.Take(previousCount), previousCount);
        var medianDuration = current.P50AtUtc - now;
        var tolerance = TimeSpan.FromTicks(Math.Max(
            TimeSpan.FromHours(6).Ticks,
            (long)(Math.Abs(medianDuration.Ticks) * 0.01)));

        return (current.P10AtUtc - previous.P10AtUtc).Duration() <= tolerance &&
               (current.P50AtUtc - previous.P50AtUtc).Duration() <= tolerance &&
               (current.P90AtUtc - previous.P90AtUtc).Duration() <= tolerance;
    }

    private static int CreateDeterministicSeed(FcState fc, EtaSettings settings, int sample)
    {
        unchecked
        {
            uint hash = 2166136261;
            void Add(long value)
            {
                for (var shift = 0; shift < 64; shift += 8)
                {
                    hash ^= (byte)(value >> shift);
                    hash *= 16777619;
                }
            }

            foreach (var value in fc.FcId)
                Add(value);
            foreach (var point in fc.UnlockedPoints.Order())
                Add(point);
            foreach (var submarine in fc.Submarines.OrderBy(submarine => submarine.SubmarineId))
            {
                Add(submarine.SubmarineId);
                Add(submarine.Rank);
                Add(submarine.CurrentExp);
                Add(submarine.ReturnAtUtc.UtcTicks);
                foreach (var point in submarine.CurrentRoute)
                    Add(point);
            }

            Add(settings.TargetRank);
            Add(BitConverter.DoubleToInt64Bits(Math.Clamp(settings.UnlockSuccessProbability, 0.01, 1.0)));
            Add((int)settings.EtaModel);
            Add((int)settings.RouteGoal);
            Add(sample);
            return (int)hash;
        }
    }

    private static EtaResult CreateEtaResult(
        FcState fc,
        EtaSettings settings,
        IReadOnlySet<long> targetSubmarineIds,
        DateTimeOffset now,
        IReadOnlyList<PerSubEtaResult> results,
        IEnumerable<VoyagePlan> plans,
        IEnumerable<UnlockMilestone> milestones,
        IEnumerable<string> warnings,
        string? fcIncompleteReason = null,
        bool timedOut = false,
        IReadOnlyList<NewSubmarineForecast>? newSubmarines = null)
    {
        newSubmarines ??= [];
        var resultArray = results.ToArray();
        var targetResults = resultArray.Where(result => result.IncludedInLevelingTarget).ToArray();
        var completion = targetResults.Select(result => result.EtaAtUtc)
            .Concat(newSubmarines.Select(item => item.ReadyAtUtc ?? item.BuiltAtUtc))
            .DefaultIfEmpty(now)
            .Max();
        var planArray = plans.ToArray();
        var warningArray = warnings.Distinct().ToArray();
        var status = targetResults.Length == targetSubmarineIds.Count && targetResults.All(result => result.IsComplete) &&
                     newSubmarines.All(item => item.ReadyAtUtc is not null)
            ? CalculationStatus.Complete
            : CalculationStatus.Partial;
        var reason = status == CalculationStatus.Complete
            ? null
            : targetResults.FirstOrDefault(result => !result.IsComplete)?.IncompleteReason ??
              fcIncompleteReason ??
              newSubmarines.FirstOrDefault(item => item.ReadyAtUtc is null)?.IncompleteReason ??
              "Calculation stopped before all leveling submarines reached the target rank.";

        return new EtaResult(
            fc.FcId,
            fc.DisplayName,
            now,
            settings.TargetRank,
            settings.SimulationMode,
            resultArray,
            completion,
            targetResults.Sum(result => result.VoyageCount) + newSubmarines.Sum(item => item.VoyageCount),
            planArray,
            milestones.ToArray(),
            warningArray,
            status,
            reason)
        {
            TimedOut = timedOut && status != CalculationStatus.Complete,
            NewSubmarines = newSubmarines,
        };
    }

    private EtaResult CreateNoTargetResult(FcState fc, EtaSettings settings, DateTimeOffset now)
    {
        var result = CreateEtaResult(
            fc,
            settings,
            new HashSet<long>(),
            now,
            fc.Submarines.Select(submarine => CreatePassiveResult(submarine, now)).ToArray(),
            [],
            [],
            []);
        // No leveling targets means no probability trials were needed.
        var exactForecast = new EtaPercentiles(now, now, now, 0);
        return result with
        {
            CompletionForecast = exactForecast,
            PerSubResults = result.PerSubResults
                .Select(submarine => submarine with { EtaForecast = exactForecast })
                .ToArray(),
            ActiveUnlockAttempts = GetActiveUnlockAttempts(fc, settings, now),
        };
    }

    private static IReadOnlySet<long> GetTargetSubmarineIds(FcState fc, EtaSimulationScope scope)
    {
        var knownIds = fc.Submarines.Select(submarine => submarine.SubmarineId).ToHashSet();
        return scope.TargetSubmarineIds.Where(knownIds.Contains).ToHashSet();
    }

    private static PerSubEtaResult CreatePassiveResult(
        SubmarineState submarine,
        DateTimeOffset now,
        IReadOnlyList<UnlockMilestone>? milestones = null)
        => new(
            submarine.SubmarineId,
            submarine.Name,
            submarine.Rank,
            submarine.Rank,
            now,
            TimeSpan.Zero,
            0,
            string.Empty,
            [],
            [],
            milestones ?? [],
            [],
            CalculationStatus.Complete,
            null)
        {
            IncludedInLevelingTarget = false,
            CurrentRoute = GetCurrentRoute(submarine),
            CurrentReturnAtUtc = GetCurrentReturnAtUtc(submarine),
            CurrentVoyageUnknown = submarine.HasUnconfirmedVoyage,
        };

    private sealed class MutableSubState(
        SubmarineState source,
        DateTimeOffset nextAvailableAt,
        int rank,
        uint currentExp,
        uint nextLevelExp,
        bool includedInLevelingTarget)
    {
        public SubmarineState Source { get; } = source;

        public DateTimeOffset NextAvailableAt { get; set; } = nextAvailableAt;

        public int Rank { get; set; } = rank;

        public uint CurrentExp { get; set; } = currentExp;

        public uint NextLevelExp { get; set; } = nextLevelExp;

        public bool IncludedInLevelingTarget { get; } = includedInLevelingTarget;

        public int VoyageCount { get; set; }

        public bool CurrentVoyageApplied { get; set; }

        public PendingVoyage? PendingVoyage { get; set; }
    }

    private sealed record PendingVoyage(
        IReadOnlyList<uint> Route,
        string BuildCode,
        uint ExpPerVoyage,
        DateTimeOffset DepartAtUtc,
        DateTimeOffset ReturnAtUtc,
        TimeSpan PerVoyageDuration,
        int RepeatCount,
        EtaModel EtaModel,
        bool DurationCapApplied,
        bool IsCurrentVoyage,
        IReadOnlyList<uint> ReservedUnlockTargets,
        UnlockObjective? UnlockObjective,
        bool LongerThanLimit = false);
}
