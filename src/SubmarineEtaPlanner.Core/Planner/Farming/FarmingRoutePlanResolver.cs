namespace SubmarineEtaPlanner.Planner;

public enum FarmingRouteSource
{
    Pinned,
    CurrentTrackerRoute,
    /// <summary>The submarine waits in port, and this is the voyage it last came back from.</summary>
    LastVoyage,
    /// <summary>The submarine is still leveling, and the forecast says where it goes.</summary>
    Forecast,
    Missing,
}

public sealed record FarmingRoutePlan(
    long SubmarineId,
    string SubmarineName,
    FarmingRouteSource Source,
    IReadOnlyList<uint> Route,
    CurrentBuildPresentation Build,
    RouteFuelProfile Fuel,
    TimeSpan? VoyageDuration,
    IReadOnlyList<string> Warnings)
{
    public bool IsUsable =>
        Route.Count > 0 &&
        Build.IsAvailable &&
        Fuel.IsComplete &&
        VoyageDuration.HasValue &&
        VoyageDuration.Value > TimeSpan.Zero;
}

public static class FarmingRoutePlanResolver
{
    public static IReadOnlyList<FarmingRoutePlan> Resolve(
        FcState freeCompany,
        FcPreferences preferences,
        int effectiveTargetRank,
        ISubmarineCatalog submarineCatalog,
        IRouteOperationalCatalog operationalCatalog)
    {
        ArgumentNullException.ThrowIfNull(freeCompany);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(submarineCatalog);
        ArgumentNullException.ThrowIfNull(operationalCatalog);

        return freeCompany.Submarines
            .Select(submarine => (
                Submarine: submarine,
                Preferences: preferences.Submarines.GetValueOrDefault(submarine.SubmarineId)))
            .Where(item => SubmarineRoleResolver.Resolve(
                item.Preferences?.Assignment ?? SubmarineAssignment.Auto,
                item.Submarine.Rank,
                effectiveTargetRank) == EffectiveSubmarineRole.Farming)
            .Select(item => ResolveSubmarine(
                freeCompany,
                item.Submarine,
                item.Preferences?.PinnedFarmingRoute,
                submarineCatalog,
                operationalCatalog))
            .ToArray();
    }

    private static FarmingRoutePlan ResolveSubmarine(
        FcState freeCompany,
        SubmarineState submarine,
        IReadOnlyList<uint>? pinnedRoute,
        ISubmarineCatalog submarineCatalog,
        IRouteOperationalCatalog operationalCatalog)
    {
        var selection = submarineCatalog as IRouteSelectionCatalog ?? operationalCatalog as IRouteSelectionCatalog;
        var (source, route) = SelectRoute(submarine, pinnedRoute, selection);
        var build = submarineCatalog.ResolveBuild(submarine.BuildParts, submarine.Rank);
        var buildPresentation = CurrentBuildPresentation.Create(build);

        RouteFuelProfile fuel;
        TimeSpan? duration;
        if (route.Count == 0)
        {
            fuel = new RouteFuelProfile(null, IsComplete: false, UnknownSectors: []);
            duration = null;
        }
        else if (build is null)
        {
            fuel = SnapshotFuel(operationalCatalog.CalculateFuel(route));
            duration = null;
        }
        else
        {
            // A saved pin describes a future send. It can become impossible after a
            // build change, even though its duration and fuel cost still calculate.
            // In port, the same goes for the last route. It was sailed, so every stop is unlocked and any order will do.
            var validation = source == FarmingRouteSource.Pinned ? ValidatePin(freeCompany, route, build, selection)
                : source == FarmingRouteSource.LastVoyage ? selection?.ValidateRoute(selection.OrderStops(route), build, route.ToHashSet()) : null;
            if (validation is not null)
            {
                if (!validation.IsRunnable)
                    return new FarmingRoutePlan(submarine.SubmarineId, submarine.Name, source, route,
                        buildPresentation, new RouteFuelProfile(null, false, []), null, validation.Errors);
            }

            var operationalProfile = operationalCatalog.AnalyzeOrderedRoute(route, build);
            fuel = SnapshotFuel(operationalProfile.Fuel);
            duration = operationalProfile.Duration > TimeSpan.Zero
                ? operationalProfile.Duration
                : null;
        }

        var warnings = BuildWarnings(route, buildPresentation, fuel, duration);
        return new FarmingRoutePlan(
            submarine.SubmarineId,
            submarine.Name,
            source,
            route,
            buildPresentation,
            fuel,
            duration,
            warnings);
    }

    internal static RouteSelectionValidation ValidatePin(
        FcState freeCompany, IReadOnlyList<uint> route, SubmarineBuild? build, IRouteSelectionCatalog? catalog)
    {
        if (build is null)
            return Unavailable("The current submarine build could not be resolved.");
        if (!freeCompany.UnlockDataKnown)
            return Unavailable("Cannot verify this route until SubmarineTracker records the FC's unlocked destinations.");
        if (catalog is null)
            return Unavailable("Route validation is unavailable.");
        return catalog.ValidateRoute(route, build, freeCompany.UnlockedPoints);

        RouteSelectionValidation Unavailable(string reason) => new(route.ToArray(), [reason], null, null);
    }

    private static (FarmingRouteSource Source, IReadOnlyList<uint> Route) SelectRoute(
        SubmarineState submarine,
        IReadOnlyList<uint>? pinnedRoute,
        IRouteSelectionCatalog? selection)
    {
        if (pinnedRoute is { Count: > 0 })
            return (FarmingRouteSource.Pinned, pinnedRoute.ToArray());

        if (submarine.CurrentVoyageKnown && submarine.CurrentRoute.Count > 0)
            return (FarmingRouteSource.CurrentTrackerRoute, submarine.CurrentRoute.ToArray());

        if (submarine.ReturnAtUtc == DateTimeOffset.MinValue && submarine.LastRoute.Count > 0)
            return (FarmingRouteSource.LastVoyage, OrderedLastRoute(submarine, selection).ToArray());

        return (FarmingRouteSource.Missing, []);
    }

    /// <summary>The voyage history knows the stops but not their order, so they get the one the route picker would use.</summary>
    internal static IReadOnlyList<uint> OrderedLastRoute(SubmarineState submarine, IRouteSelectionCatalog? selection)
        => submarine.ReturnAtUtc != DateTimeOffset.MinValue || submarine.RouteBeforePort.Count > 0 || selection is null
            ? submarine.LastRoute : selection.OrderStops(submarine.LastRoute);

    private static RouteFuelProfile SnapshotFuel(RouteFuelProfile fuel)
        => new(
            fuel.CeruleumTanks,
            fuel.IsComplete,
            fuel.UnknownSectors.Distinct().Order().ToArray());

    private static IReadOnlyList<string> BuildWarnings(
        IReadOnlyList<uint> route,
        CurrentBuildPresentation build,
        RouteFuelProfile fuel,
        TimeSpan? duration)
    {
        var warnings = new List<string>(5);
        // Without a route there is nothing else to check, and one thing to do.
        if (route.Count == 0)
            return ["No farming route yet."];
        if (!build.IsAvailable)
            warnings.Add("Current build could not be resolved.");
        if (fuel.UnknownSectors.Count > 0)
            warnings.Add($"Route contains unknown sectors: {string.Join(", ", fuel.UnknownSectors)}.");
        if (duration is null || duration <= TimeSpan.Zero)
            warnings.Add("Voyage duration is zero or unavailable.");
        if (!fuel.IsComplete)
            warnings.Add("Fuel calculation is incomplete.");
        return warnings.ToArray();
    }
}
