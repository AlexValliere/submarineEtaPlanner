namespace SubmarineEtaPlanner.Planner;

internal sealed class OrderedRouteDistances
{
    private readonly Dictionary<string, uint> distances;

    public OrderedRouteDistances(IEnumerable<(uint[] Sectors, uint Distance)> routes)
    {
        routes.TryGetNonEnumeratedCount(out var count);
        this.distances = new Dictionary<string, uint>(count, StringComparer.Ordinal);
        // Keep the first match in the catalog's stable order.
        foreach (var (sectors, distance) in routes)
            this.distances.TryAdd(Key(sectors), distance);
    }

    public uint? Find(IReadOnlyList<uint> route)
        => this.distances.TryGetValue(Key(route), out var distance) ? distance : null;

    private static string Key(IEnumerable<uint> route) => string.Join(',', route);
}

internal sealed class RouteSelectionValidator(ISubmarineCatalog catalog, Func<uint, uint?> findMap)
{
    public RouteSelectionValidation ValidateOrdered(
        IReadOnlyList<uint> route,
        SubmarineBuild build,
        IReadOnlySet<uint> unlockedPoints,
        OrderedRouteDistances distances,
        IRouteOperationalCatalog operations)
    {
        var (errors, _, structurallyValid) = CheckDestinations(route, build, unlockedPoints);
        if (!structurallyValid)
            return new RouteSelectionValidation(route.ToArray(), errors.ToArray(), null, null);

        if (distances.Find(route) is { } distance)
            CheckRange(errors, distance, build.Range);
        else
            errors.Add("This ordered route is not available in the current voyage data.");

        // The picker can still preview fuel and duration for a route the current build cannot run.
        var (ordered, fuel, duration) = operations.AnalyzeOrderedRoute(route, build);
        return new RouteSelectionValidation(ordered, errors.ToArray(),
            fuel.IsComplete ? fuel.CeruleumTanks : null, duration > TimeSpan.Zero ? duration : null);
    }

    public RouteSelectionValidation ValidateBySectorDistance(
        IReadOnlyList<uint> route,
        SubmarineBuild build,
        IReadOnlySet<uint> unlockedPoints,
        Func<uint, uint> sectorDistance)
    {
        var (errors, allKnown, _) = CheckDestinations(route, build, unlockedPoints);
        var selected = route.ToArray();
        if (allKnown)
            CheckRange(errors, selected.Sum(point => (long)sectorDistance(point)), build.Range);

        return new RouteSelectionValidation(selected, errors.ToArray(), null,
            errors.Count == 0 ? catalog.CalculateDuration(selected, build) : null);
    }

    private (List<string> Errors, bool AllKnown, bool StructurallyValid) CheckDestinations(
        IReadOnlyList<uint> route, SubmarineBuild build, IReadOnlySet<uint> unlockedPoints)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(unlockedPoints);

        var errors = new List<string>();
        if (route.Count == 0)
            errors.Add("Select at least one destination.");
        if (route.Count > 5)
            errors.Add("A voyage can visit at most five destinations.");
        var hasDuplicates = route.Distinct().Count() != route.Count;
        if (hasDuplicates)
            errors.Add("A destination can only be selected once.");

        List<uint> unknown = [];
        List<string> locked = [];
        List<string> aboveRank = [];
        uint? firstMap = null;
        var mixedMaps = false;
        foreach (var point in route)
        {
            if (findMap(point) is not { } map)
            {
                unknown.Add(point);
                continue;
            }

            firstMap ??= map;
            mixedMaps |= firstMap != map;
            if (!unlockedPoints.Contains(point))
                locked.Add(catalog.PointName(point));
            if (catalog.GetPointRequiredRank(point) > build.Rank)
                aboveRank.Add(catalog.PointName(point));
        }

        if (unknown.Count > 0)
            errors.Add($"Unknown destinations: {string.Join(", ", unknown)}.");
        if (locked.Count > 0)
            errors.Add($"Not unlocked: {string.Join(", ", locked)}.");
        if (aboveRank.Count > 0)
            errors.Add($"Requires a higher rank: {string.Join(", ", aboveRank)}.");
        if (mixedMaps)
            errors.Add("Every destination must be on the same map.");
        var allKnown = unknown.Count == 0;
        var structurallyValid = route.Count is >= 1 and <= 5 && allKnown && !hasDuplicates && !mixedMaps;
        return (errors, allKnown, structurallyValid);
    }

    private static void CheckRange(List<string> errors, long distance, int range)
    {
        if (distance > range)
            errors.Add($"This route needs {distance:N0} range; the current build has {range:N0}.");
    }
}
