namespace SubmarineEtaPlanner.Planner;

public static class FleetPresentationBuilder
{
    public static FcOperationalProjection Create(
        FcState fc,
        EtaResult? result,
        EtaSettings effectiveSettings,
        ISubmarineCatalog catalog,
        DateTimeOffset now,
        IReadOnlyDictionary<long, SubmarineAssignment>? submarineAssignments = null)
    {
        // A saved target may change before the replacement snapshot reaches the UI.
        if (result?.TargetRank != effectiveSettings.TargetRank)
            result = null;
        var resultBySubmarine = result?.PerSubResults.ToDictionary(item => item.SubmarineId) ?? [];
        var projections = fc.Submarines
            .Select(submarine => CreateSubmarine(
                submarine,
                resultBySubmarine.GetValueOrDefault(submarine.SubmarineId),
                effectiveSettings,
                catalog,
                now,
                submarineAssignments?.GetValueOrDefault(submarine.SubmarineId) ?? SubmarineAssignment.Auto))
            .OrderBy(submarine => submarine.NeedsImmediateAction ? 0 : 1)
            .ThenBy(submarine => submarine.NextActionAtUtc ?? DateTimeOffset.MaxValue)
            .ThenBy(submarine => submarine.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var roleSummary = new FcRoleSummary(
            projections.Count(submarine => submarine.EffectiveRole == EffectiveSubmarineRole.Leveling),
            projections.Count(submarine => submarine.EffectiveRole == EffectiveSubmarineRole.Farming),
            projections.Count(submarine => submarine.EffectiveRole == EffectiveSubmarineRole.Paused));
        var farming = fc.Submarines.Count > 0 && fc.Submarines.All(submarine => submarine.Rank >= effectiveSettings.TargetRank);
        var hasTarget = projections.Any(sub => sub.EffectiveRole == EffectiveSubmarineRole.Leveling && !sub.IsTargetComplete);
        var forecast = hasTarget ? result?.CompletionForecast : null;
        DateTimeOffset? completedAt = hasTarget && result is { IsComplete: true } ? result.FcCompletionAtUtc : null;
        return new FcOperationalProjection(
            fc,
            result,
            effectiveSettings.TargetRank,
            farming ? FleetMode.Farming : FleetMode.Leveling,
            projections,
            forecast?.P50AtUtc ?? completedAt,
            forecast?.P10AtUtc,
            forecast?.P90AtUtc)
        {
            RoleSummary = roleSummary,
        };
    }

    private static SubmarineOperationalProjection CreateSubmarine(
        SubmarineState submarine,
        PerSubEtaResult? result,
        EtaSettings settings,
        ISubmarineCatalog catalog,
        DateTimeOffset now,
        SubmarineAssignment assignment)
    {
        var progress = CurrentVoyageProgressFormatter.Create(submarine, catalog, now);
        var trackedBuild = catalog.ResolveBuild(submarine.BuildParts, submarine.Rank);
        var currentBuild = CurrentBuildPresentation.Create(trackedBuild);
        var state = progress.State switch
        {
            CurrentVoyageProgressState.Underway => OperationalState.Underway,
            CurrentVoyageProgressState.ReadyToCollect => OperationalState.ReadyToCollect,
            CurrentVoyageProgressState.Syncing => OperationalState.Syncing,
            CurrentVoyageProgressState.ReturnDue => OperationalState.ReturnDue,
            _ => OperationalState.Idle,
        };
        var ready = submarine.Rank >= settings.TargetRank;
        var route = state switch
        {
            OperationalState.Underway or OperationalState.ReadyToCollect => submarine.CurrentRoute,
            OperationalState.Idle when !ready => result?.NextRoute ?? [],
            _ => [],
        };
        var plannedVoyage = result?.VoyagePreview.FirstOrDefault(plan => plan.Route.SequenceEqual(route)) ??
                            result?.VoyagePreview.FirstOrDefault();
        var purpose = ready
            ? RoutePurpose.Farming
            : plannedVoyage?.UnlockObjective is not null ||
              plannedVoyage is { UnlocksApplied.Count: > 0 } ||
              plannedVoyage?.DependsOnProjectedUnlocks == true
                ? RoutePurpose.Unlock
                : route.Count > 0 ? RoutePurpose.Leveling : RoutePurpose.Unknown;

        uint? expectedExp = null;
        int? projectedRank = null;
        string? unavailableReason = null;
        if (route.Count == 0)
        {
            unavailableReason = progress.ProgressUnavailableReason ?? (ready
                ? "No previous or current farming route is available."
                : result?.IncompleteReason ?? "A route is not available until the forecast completes.");
        }
        else if (plannedVoyage is not null && !ready && state == OperationalState.Idle)
        {
            // A preview can combine repeated trips, but this row describes the next return.
            if (plannedVoyage.RepeatCount > 1)
            {
                expectedExp = plannedVoyage.ExpPerVoyage;
                projectedRank = catalog.ApplyExp(submarine.Rank, submarine.CurrentExp,
                    plannedVoyage.ExpPerVoyage, catalog.MaximumRank).Rank;
            }
            else
            {
                expectedExp = plannedVoyage.ExpGain;
                projectedRank = plannedVoyage.RankAfter;
            }
        }
        else
        {
            if (trackedBuild is null)
            {
                unavailableReason = "The recorded submarine build is incomplete.";
            }
            else
            {
                expectedExp = catalog.CalculateExp(route, trackedBuild, settings.GetEffectiveExpMode());
                projectedRank = catalog.ApplyExp(
                    submarine.Rank,
                    submarine.CurrentExp,
                    expectedExp.Value,
                    catalog.MaximumRank).Rank;
            }
        }

        var effectiveRole = SubmarineRoleResolver.Resolve(assignment, submarine.Rank, settings.TargetRank);
        var action = SelectAction(state, effectiveRole, route.Count > 0);
        var stateLabel = state switch
        {
            OperationalState.ReadyToCollect => "Ready to collect",
            OperationalState.ReturnDue => CurrentVoyageProgressFormatter.CheckWorkshopLabel,
            OperationalState.Underway => $"Returns {CurrentVoyageProgressFormatter.FormatCountdown(submarine.ReturnAtUtc - now)}",
            OperationalState.Syncing => "Waiting for SubmarineTracker sync",
            _ => "Idle",
        };
        var immediate = state is OperationalState.ReadyToCollect or OperationalState.ReturnDue ||
                        (state == OperationalState.Idle && effectiveRole != EffectiveSubmarineRole.Paused);
        DateTimeOffset? nextAction = immediate
            ? now
            : state == OperationalState.Idle || submarine.ReturnAtUtc == DateTimeOffset.MinValue ? null : submarine.ReturnAtUtc;
        var includedInLevelingTarget = effectiveRole == EffectiveSubmarineRole.Leveling && result?.IncludedInLevelingTarget == true;
        DateTimeOffset? completedAt = result is { IsComplete: true } ? result.EtaAtUtc : null;
        var targetEta = result?.EtaForecast?.P50AtUtc ?? completedAt;
        return new SubmarineOperationalProjection(
            submarine.SubmarineId,
            submarine.Name,
            submarine.Rank,
            settings.TargetRank,
            state,
            stateLabel,
            action,
            immediate,
            nextAction,
            route,
            state == OperationalState.ReturnDue ? [] : ready && route.Count > 0 ? route : result?.NextRoute ?? [],
            purpose,
            expectedExp,
            projectedRank,
            includedInLevelingTarget ? ready ? now : targetEta : null,
            !ready && includedInLevelingTarget && result is { CurrentVoyageUnknown: false }
                ? VoyageProgressFormatter.CountPlannedAndCurrent(result) : 0,
            unavailableReason,
            result?.NextRouteOutcomes ?? [])
        {
            CurrentBuild = currentBuild,
            EffectiveRole = effectiveRole,
            CurrentVoyageFraction = progress.Fraction,
        };
    }

    private static RecommendedAction SelectAction(
        OperationalState state,
        EffectiveSubmarineRole role,
        bool hasKnownRoute)
    {
        if (state == OperationalState.ReturnDue)
            return RecommendedAction.CheckWorkshop;
        if (role == EffectiveSubmarineRole.Paused)
            return RecommendedAction.Paused;
        if (state == OperationalState.Syncing)
            return RecommendedAction.WaitForTracker;
        if (role == EffectiveSubmarineRole.Farming)
        {
            if (!hasKnownRoute)
                return RecommendedAction.ChooseFarmingRoute;
            return state == OperationalState.ReadyToCollect
                ? RecommendedAction.CollectAndResendFarmingRouteNow
                : state == OperationalState.Idle
                    ? RecommendedAction.SendFarmingRouteNow
                    : RecommendedAction.ResendFarmingRouteAfterCollection;
        }

        return state switch
        {
            OperationalState.ReadyToCollect => RecommendedAction.CollectThenWaitForTracker,
            OperationalState.Idle => RecommendedAction.SendLevelingRouteNow,
            _ => RecommendedAction.SendLevelingRouteAfterCollection,
        };
    }
}
