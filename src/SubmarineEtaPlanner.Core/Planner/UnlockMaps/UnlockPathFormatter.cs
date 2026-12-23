namespace SubmarineEtaPlanner.Planner;

/// <summary>One sector on a path, with the text that joins it to the one before.</summary>
internal readonly record struct UnlockPathStep(string Separator, uint Sector, string Label);

internal static class UnlockPathFormatter
{
    private const string Then = ", then ";

    public static string Format(UnlockMapDestinationPresentation destination, IReadOnlyDictionary<uint, UnlockMapDestinationPresentation> all)
        => string.Concat(Steps(destination, all).Select(step => step.Separator + step.Label));

    public static IReadOnlyList<UnlockPathStep> Steps(
        UnlockMapDestinationPresentation destination,
        IReadOnlyDictionary<uint, UnlockMapDestinationPresentation> all)
    {
        UnlockMapDestinationPresentation? Find(uint point)
            => point == destination.Destination.SectorId ? destination : all.GetValueOrDefault(point);

        // The path records discovery order. Siblings require another visit to their
        // shared source, so join steps only when the previous target is the next source.
        var steps = new List<(string Separator, uint Sector)>();
        foreach (var target in destination.RemainingUnlockPath)
        {
            var item = Find(target);
            if (item is { IsRemaining: false }) continue;
            var source = item?.IncomingRule?.SourcePoint;
            if (source is { } departure && departure != target && (steps.Count == 0 || steps[^1].Sector != departure))
                steps.Add((Then, departure));
            steps.Add((source is null || source == target ? Then : " → ", target));
        }

        var acrossMaps = steps.Any(step => Find(step.Sector) is { } item && item.Destination.MapId != destination.Destination.MapId);
        var map = 0u;
        return steps.Select((step, index) =>
        {
            var label = step.Sector.ToString();
            if (Find(step.Sector)?.Destination is { } sector)
            {
                // A map is named where the path enters it.
                label = acrossMaps && sector.MapId != map ? $"{sector.MapName} {sector.Code}" : sector.Code;
                map = sector.MapId;
            }
            return new UnlockPathStep(index == 0 ? "" : step.Separator, step.Sector, label);
        }).ToArray();
    }
}
