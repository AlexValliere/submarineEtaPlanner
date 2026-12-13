namespace SubmarineEtaPlanner.Planner;

internal readonly record struct UnlockTreePoint(int Column, float Row);

/// <summary>Zero-based positions in the visible unlock forest, independent of canvas size.</summary>
internal sealed record UnlockTreeLayout(
    int ColumnCount,
    int RowCount,
    IReadOnlyDictionary<uint, UnlockTreePoint> Positions)
{
    public static UnlockTreeLayout Calculate(
        IReadOnlyList<RouteDestination> destinations,
        IReadOnlyList<UnlockMapConnection> connections)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        ArgumentNullException.ThrowIfNull(connections);

        var maps = destinations.ToDictionary(destination => destination.SectorId, destination => destination.MapId);
        // A hidden source starts a new branch at its visible child. Resolve ambiguous
        // incoming edges the same way as UnlockMapPresentationBuilder.
        var parents = connections
            .Where(edge => !edge.CrossesMaps && edge.SourcePoint != edge.TargetPoint &&
                maps.TryGetValue(edge.SourcePoint, out var source) && source == edge.SourceMapId &&
                maps.TryGetValue(edge.TargetPoint, out var target) && target == edge.TargetMapId)
            .GroupBy(edge => edge.TargetPoint)
            .ToDictionary(group => group.Key, group => group.Min(edge => edge.SourcePoint));
        var children = parents.OrderBy(pair => pair.Key).ToLookup(pair => pair.Value, pair => pair.Key);
        var positions = new Dictionary<uint, UnlockTreePoint>(maps.Count);
        var columns = 0;
        var rows = 0;

        float Place(uint sector, int column)
        {
            positions[sector] = default; // Mark before descending to break malformed cycles.
            columns = Math.Max(columns, column + 1);
            float? first = null;
            float? last = null;
            foreach (var child in children[sector])
            {
                if (positions.ContainsKey(child)) continue;
                last = Place(child, column + 1);
                first ??= last;
            }

            // Each leaf claims a separate row. Entire branches occupy disjoint row ranges.
            var row = (first + last) / 2f ?? rows++;
            positions[sector] = new UnlockTreePoint(column, row);
            return row;
        }

        // Process roots first, then any components without a root due to cyclic data.
        foreach (var sector in maps.Keys.OrderBy(parents.ContainsKey).ThenBy(id => id))
        {
            if (!positions.ContainsKey(sector))
                Place(sector, 0);
        }

        return new UnlockTreeLayout(columns, rows, positions);
    }
}
