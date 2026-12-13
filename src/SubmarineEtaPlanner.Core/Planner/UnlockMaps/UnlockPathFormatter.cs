namespace SubmarineEtaPlanner.Planner;

internal static class UnlockPathFormatter
{
    public static string Format(
        UnlockMapDestinationPresentation destination,
        IReadOnlyDictionary<uint, UnlockMapDestinationPresentation> all)
    {
        UnlockMapDestinationPresentation? Find(uint point)
            => point == destination.Destination.SectorId ? destination : all.GetValueOrDefault(point);

        // The path records discovery order. Siblings require another visit to their
        // shared source, so join steps only when the previous target is the next source.
        var chains = new List<List<uint>>();
        foreach (var target in destination.RemainingUnlockPath)
        {
            var item = Find(target);
            if (item is { IsRemaining: false }) continue;
            if (item?.IncomingRule is not { } rule || rule.SourcePoint == target)
            {
                chains.Add([target]);
                continue;
            }

            if (chains.Count == 0 || chains[^1][^1] != rule.SourcePoint)
                chains.Add([rule.SourcePoint]);
            chains[^1].Add(target);
        }

        var acrossMaps = chains.SelectMany(chain => chain)
            .Any(point => Find(point) is { } item && item.Destination.MapId != destination.Destination.MapId);
        string Label(uint point)
        {
            if (Find(point) is not { } item) return point.ToString();
            var sector = item.Destination;
            return acrossMaps ? $"{sector.MapName}:{sector.Code}" : sector.Code;
        }

        return string.Join(", ", chains.Select(chain => string.Join(" → ", chain.Select(Label))));
    }
}
