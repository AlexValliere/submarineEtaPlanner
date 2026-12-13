namespace SubmarineEtaPlanner.Planner;

internal static class UnlockMapSelection
{
    public static IReadOnlyList<UnlockMapDestinationPresentation> Search(FcUnlockMapsPresentation presentation, string query)
        => presentation.Maps.SelectMany(map => map.Destinations)
            .Where(item => item.Destination.Code.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) ||
                           item.Destination.Name.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Destination.MapId).ThenBy(item => item.Destination.SectorId).ToArray();

    public static HashSet<uint> Path(FcUnlockMapsPresentation presentation, uint? selected)
        => Path(presentation, selected, includeCompletedSiblings: true);

    public static HashSet<uint> TreePath(FcUnlockMapsPresentation presentation, uint? selected)
        => Path(presentation, selected, includeCompletedSiblings: false);

    private static HashSet<uint> Path(FcUnlockMapsPresentation presentation, uint? selected, bool includeCompletedSiblings)
    {
        if (selected is not { } point) return [];
        var all = presentation.Maps.SelectMany(map => map.Destinations).ToDictionary(item => item.Destination.SectorId);
        if (!all.TryGetValue(point, out var destination)) return [];
        var path = new HashSet<uint> { point };
        // Follow incoming rules as well: already-unlocked prerequisites provide useful context.
        while (all.TryGetValue(point, out var current) && current.IncomingRule is { } rule)
        {
            point = rule.SourcePoint;
            // Invalid/cyclic catalog data must not hang the UI.
            if (!path.Add(point)) break;
        }
        // The discovery sequence may start at an already-unlocked sibling. The tree
        // should highlight that branch only while it still blocks this destination.
        foreach (var prerequisite in destination.RemainingUnlockPath)
        {
            if (includeCompletedSiblings || (all.TryGetValue(prerequisite, out var item) && item.IsRemaining))
                path.Add(prerequisite);
        }
        return path;
    }

    public static HashSet<uint> TreeVisible(FcUnlockMapsPresentation presentation, bool remainingOnly, uint? selected)
    {
        var all = presentation.Maps.SelectMany(map => map.Destinations);
        if (!remainingOnly || !presentation.UnlockDataKnown)
            return all.Select(item => item.Destination.SectorId).ToHashSet();

        // Keep each departure, even across a map boundary, without expanding its completed ancestors.
        var departures = new HashSet<uint>();
        foreach (var item in all)
            if (item.IsRemaining && item.IncomingRule is { } rule)
                departures.Add(rule.SourcePoint);

        return all.Where(item => item.IsRemaining || item.Destination.SectorId == selected ||
                                 departures.Contains(item.Destination.SectorId))
            .Select(item => item.Destination.SectorId).ToHashSet();
    }

    public static HashSet<uint> Visible(FcUnlockMapsPresentation presentation, bool remainingOnly, uint? selected)
    {
        var all = presentation.Maps.SelectMany(map => map.Destinations).ToArray();
        if (!remainingOnly || !presentation.UnlockDataKnown)
            return all.Select(item => item.Destination.SectorId).ToHashSet();
        var visible = new HashSet<uint>();
        foreach (var destination in all.Where(item => item.IsRemaining))
            visible.UnionWith(Path(presentation, destination.Destination.SectorId));
        visible.UnionWith(Path(presentation, selected));
        return visible;
    }
}
