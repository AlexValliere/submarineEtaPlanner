namespace SubmarineEtaPlanner.Planner;

/// <summary>
/// The sends of the submarines that level beside an FC's farmers, because they take their tanks from the same stock.
/// Their routes get longer as they gain ranks, so the forecast says what each send costs, up to the target rank.
/// </summary>
internal static class LevelingCyclePlanBuilder
{
    /// <returns>The sends, and the names of submarines whose next route is not known.</returns>
    public static (IReadOnlyList<FarmingCyclePlan> Cycles, IReadOnlyList<string> Unknown) Build(
        FcState fc,
        EtaResult? forecast,
        FcPreferences preferences,
        int targetRank,
        EtaSettings settings,
        DateTimeOffset now,
        ISubmarineCatalog catalog,
        IRouteOperationalCatalog routes)
    {
        var cycles = new List<FarmingCyclePlan>();
        var unknown = new List<string>();
        // Leveling always uses the global delay. A submarine's own delay starts with its farming.
        var levelingDelay = TimeSpan.FromMinutes(settings.CollectionDelayMinutes);
        foreach (var submarine in fc.Submarines)
        {
            var saved = preferences.Submarines.GetValueOrDefault(submarine.SubmarineId);
            var assignment = saved?.Assignment ?? SubmarineAssignment.Auto;
            if (SubmarineRoleResolver.Resolve(assignment, submarine.Rank, targetRank) != EffectiveSubmarineRole.Leveling) continue;
            // An automatic one farms from the target rank on. One that was set to leveling is done there.
            var stops = assignment == SubmarineAssignment.Leveling;
            var result = forecast?.PerSubResults.FirstOrDefault(item => item.SubmarineId == submarine.SubmarineId);
            // FC setup asks with roles and a target that are not saved yet, so the forecast can be for others.
            if (result is { IncludedInLevelingTarget: false }) result = null;
            var plans = result?.VoyagePreview.TakeWhile(plan => plan.RankBefore < targetRank).ToArray() ?? [];
            var arrives = result is not null && (plans.Length < result.VoyagePreview.Count || result.FinalRank >= targetRank);
            if (stops && (submarine.Rank >= targetRank || plans.Length == 0 && arrives)) continue;
            var farms = arrives && !stops;
            var delay = farms && saved?.CollectionDelayMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : levelingDelay;

            var next = submarine.ReturnAtUtc > now ? submarine.ReturnAtUtc + (plans.Length == 0 ? delay : levelingDelay) : now;
            // The forecast can be older than now. What it planned has not happened yet, so all of it moves.
            var late = plans.Length > 0 && next > plans[0].DepartAtUtc ? next - plans[0].DepartAtUtc : TimeSpan.Zero;
            var sends = new List<PlannedSend>();
            foreach (var plan in plans)
            {
                if (Tanks(plan.Route) is not { } cost || plan.PerVoyageDuration <= TimeSpan.Zero)
                {
                    sends.Clear();
                    break;
                }
                for (var repeat = 0; repeat < plan.RepeatCount; repeat++)
                    sends.Add(new(plan.DepartAtUtc + late + plan.PerVoyageDuration * repeat, cost));
            }

            var build = catalog.ResolveBuild(submarine.BuildParts, submarine.Rank);
            var planned = sends.Count > 0;
            var route = planned ? plans[^1].Route : FarmingRoutePlanResolver.OrderedLastRoute(submarine, catalog as IRouteSelectionCatalog);
            var duration = planned ? plans[^1].PerVoyageDuration - levelingDelay
                : build is null || route.Count == 0 ? TimeSpan.Zero : routes.AnalyzeOrderedRoute(route, build).Duration;
            DateTimeOffset? repeatsFrom = !planned ? null
                : stops && arrives ? DateTimeOffset.MaxValue
                : sends[^1].AtUtc + duration + delay;
            // A pin is for farming, so it takes over at the target rank.
            if (farms && build is not null && saved?.PinnedFarmingRoute is { Count: > 0 } pin && Tanks(pin) is not null &&
                routes.AnalyzeOrderedRoute(pin, build).Duration is var pinned && pinned > TimeSpan.Zero)
                (route, duration) = (pin, pinned);
            if (Tanks(route) is not { } tanks || duration <= TimeSpan.Zero)
            {
                unknown.Add(submarine.Name);
                continue;
            }
            cycles.Add(new FarmingCyclePlan(submarine.SubmarineId, submarine.Name, route.ToArray(), tanks, duration, delay, duration + delay,
                (planned ? sends[0].AtUtc : next).ToUniversalTime(),
                CurrentVoyageProgressFormatter.Create(submarine, catalog, now).DepartedAtUtc?.ToUniversalTime(),
                submarine.ReturnAtUtc != DateTimeOffset.MinValue,
                planned ? FarmingRouteSource.Forecast
                    : submarine.ReturnAtUtc != DateTimeOffset.MinValue ? FarmingRouteSource.CurrentTrackerRoute : FarmingRouteSource.LastVoyage)
            {
                IsLeveling = true,
                SendsBefore = sends,
                RepeatsFromUtc = repeatsFrom,
            });
        }
        return (cycles, unknown);

        int? Tanks(IReadOnlyList<uint> route)
            => routes.CalculateFuel(route) is { IsComplete: true, CeruleumTanks: > 0 } fuel ? fuel.CeruleumTanks : null;
    }
}
