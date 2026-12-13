namespace SubmarineEtaPlanner.Planner;

internal sealed class UnlockMapSelection(FcUnlockMapsPresentation presentation)
{
    private readonly bool unlockDataKnown = presentation.UnlockDataKnown;

    // Both views and their tooltips use the same cross-map lookup for this draw.
    public IReadOnlyDictionary<uint, UnlockMapDestinationPresentation> Destinations { get; }
        = presentation.Maps.SelectMany(map => map.Destinations).ToDictionary(item => item.Destination.SectorId);

    public static IReadOnlyList<UnlockMapDestinationPresentation> Search(FcUnlockMapsPresentation presentation, string query)
    {
        var term = query.Trim();
        return presentation.Maps.SelectMany(map => map.Destinations)
            .Where(item => item.Destination.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                           item.Destination.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Destination.MapId).ThenBy(item => item.Destination.SectorId).ToArray();
    }

    public HashSet<uint> Path(uint? selected)
        => Path(selected, includeCompletedSiblings: true);

    public HashSet<uint> TreePath(uint? selected)
        => Path(selected, includeCompletedSiblings: false);

    private HashSet<uint> Path(uint? selected, bool includeCompletedSiblings)
    {
        if (selected is not { } point || !Destinations.TryGetValue(point, out var destination)) return [];
        var path = new HashSet<uint>();
        AddAncestors(point, path);
        // The discovery sequence may start at an already-unlocked sibling. The tree
        // should highlight that branch only while it still blocks this destination.
        foreach (var prerequisite in destination.RemainingUnlockPath)
        {
            if (includeCompletedSiblings || (Destinations.TryGetValue(prerequisite, out var item) && item.IsRemaining))
                path.Add(prerequisite);
        }
        return path;
    }

    private void AddAncestors(uint point, HashSet<uint> visited)
    {
        // A shared ancestor has already been traced. This also terminates cycles in invalid data.
        while (visited.Add(point) && Destinations.TryGetValue(point, out var current) && current.IncomingRule is { } rule)
            point = rule.SourcePoint;
    }

    public HashSet<uint> TreeVisible(bool remainingOnly, uint? selected)
    {
        if (!remainingOnly || !this.unlockDataKnown) return Destinations.Keys.ToHashSet();

        // Keep each departure, even across a map boundary, without expanding its completed ancestors.
        var visible = new HashSet<uint>();
        foreach (var (id, item) in Destinations)
        {
            if (item.IsRemaining || id == selected) visible.Add(id);
            if (item.IsRemaining && item.IncomingRule is { } rule && Destinations.ContainsKey(rule.SourcePoint))
                visible.Add(rule.SourcePoint);
        }
        return visible;
    }

    public HashSet<uint> Visible(bool remainingOnly, uint? selected)
    {
        if (!remainingOnly || !this.unlockDataKnown) return Destinations.Keys.ToHashSet();

        // A sibling in a discovery sequence can be visible before its own ancestors are traced.
        var ancestors = new HashSet<uint>();
        var visible = new HashSet<uint>();
        foreach (var (id, item) in Destinations)
        {
            if (!item.IsRemaining && id != selected) continue;
            AddAncestors(id, ancestors);
            visible.UnionWith(item.RemainingUnlockPath);
        }
        visible.UnionWith(ancestors);
        return visible;
    }
}
