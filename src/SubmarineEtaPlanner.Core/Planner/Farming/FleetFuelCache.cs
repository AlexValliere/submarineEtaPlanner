namespace SubmarineEtaPlanner.Planner;

/// <summary>One saved forecast per fleet and one isolated preview for the active FC Setup draft.</summary>
internal sealed class FleetFuelCache(ISubmarineCatalog catalog, IRouteOperationalCatalog operationalCatalog)
{
    private readonly PresentationCache<FleetFuelPresentation> saved = new();
    private readonly PresentationCache<FleetFuelPresentation> preview = new();

    public void Retain(IReadOnlySet<string> ids) => saved.Retain(ids);

    public FleetFuelPresentation Get(FcState fc, int target, FcPreferences preferences, ResolvedFuelStock stock,
        EtaSettings settings, DateTimeOffset now, bool draft = false)
    {
        var key = FuelPresentationFingerprint.Create(fc, preferences, target, settings.CollectionDelayMinutes, stock);
        return (draft ? preview : saved).Get(draft ? "draft" : fc.FcIdKey, key, now, () =>
        {
            var fuel = Build(fc, target, preferences, stock, settings, now);
            var boundary = fc.Submarines.Select(sub => sub.ReturnAtUtc)
                .Concat(fuel.Cycles.Select(cycle => cycle.NextDepartureAtUtc))
                .Where(value => value > now).Select(value => (DateTimeOffset?)value).Min();
            if (fuel.Forecast.Status == FuelRunwayStatus.Healthy && fuel.Forecast.RefillBeforeUtc is { } refill)
            {
                var lowAt = refill - FuelRunwayCalculator.LowRunwayThreshold;
                if (lowAt > now && (boundary is null || lowAt < boundary)) boundary = lowAt;
            }
            return (fuel, boundary);
        });
    }

    private FleetFuelPresentation Build(
        FcState freeCompany,
        int effectiveTargetRank,
        FcPreferences preferences,
        ResolvedFuelStock stock,
        EtaSettings settings,
        DateTimeOffset now)
    {
        var routePlans = FarmingRoutePlanResolver.Resolve(
            freeCompany,
            preferences,
            effectiveTargetRank,
            catalog,
            operationalCatalog);
        var cycles = FarmingCyclePlanBuilder.Build(
            freeCompany,
            routePlans,
            preferences,
            settings,
            now,
            catalog);

        var forecast = FuelRunwayCalculator.Calculate(
            stock,
            cycles,
            routePlans.Count,
            preferences.CeruleumReserve,
            now);
        if (routePlans.Any(plan => plan.Source == FarmingRouteSource.Pinned && !plan.IsUsable))
        {
            var reasons = routePlans.Where(plan => plan.Source == FarmingRouteSource.Pinned && !plan.IsUsable)
                .Select(plan => $"{plan.SubmarineName} · Review pin in FC Setup. {string.Join(" ", plan.Warnings)}");
            forecast = forecast with { Warnings = [.. reasons, .. forecast.Warnings] };
        }
        return new FleetFuelPresentation(stock, routePlans, cycles, forecast);
    }
}
