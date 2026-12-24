namespace SubmarineEtaPlanner.Planner;

/// <summary>A sector on the way that takes longer than the limit at a rank that can go there.</summary>
/// <param name="FitsFromRank">The rank from which it is always visited in time, or null when a submarine never gets that fast while it levels.</param>
internal sealed record SectorOverLimit(uint Point, int? FitsFromRank);

/// <summary>
/// What a limit on the length of voyages costs until the target rank. A sector is asked from the rank it needs:
/// submarines get faster later, but everything behind the sector waits until then. Builds of your own can also get slower.
/// </summary>
internal static class LimitReach
{
    public static IReadOnlyList<SectorOverLimit> Find(ISubmarineCatalog catalog, EtaSettings settings)
    {
        var hours = settings.GetEffectiveDurationLimitHours();
        if (hours <= 0) return [];
        var limit = TimeSpan.FromHours(hours);
        var builds = new BuildResolver(catalog);
        // Whoever is at the target rank no longer levels, so the rank before it is the last that counts.
        var last = Math.Clamp(settings.TargetRank - 1, 1, catalog.MaximumRank);
        var byRank = Enumerable.Range(1, last).Select(rank => builds.ResolveBuildForRank(rank, settings)).ToArray();
        var over = new List<SectorOverLimit>();
        foreach (var point in new RouteUnlockGraph(catalog).GetSectorsToVisit(settings))
        {
            var opens = Math.Clamp(catalog.GetPointRequiredRank(point), 1, last);
            var tooFar = Enumerable.Range(opens, last - opens + 1).LastOrDefault(rank => catalog.CalculateDuration([point], byRank[rank - 1]) > limit);
            if (tooFar > 0) over.Add(new(point, tooFar == last ? null : tooFar + 1));
        }
        return over;
    }

    /// <summary>The cost in one or two sentences, or null when everything on the way fits.</summary>
    public static string? Text(IReadOnlyList<SectorOverLimit> over, EtaSettings settings)
    {
        if (over.Count == 0) return null;
        var one = over.Count == 1;
        var never = over.Count(sector => sector.FitsFromRank is null);
        var until = over.Max(sector => sector.FitsFromRank);
        var sectors = $"{(one ? "1 sector on the way takes" : $"{over.Count} sectors on the way take")} longer than {settings.GetEffectiveDurationLimitHours()}h to visit";
        var ranks = never == 0 ? one ? $" until rank {until}" : $", the last of them until rank {until}"
            : $", {(never == over.Count ? "" : $"{never} of them ")}all the way to rank {settings.TargetRank}";
        var cost = settings.AllowLongerUnlockVoyages ? "Only voyages that unlock something may take longer."
            : $"What comes after {(one ? "it" : "them")} stays closed{(never == over.Count ? "" : one ? " until then" : " until they fit")}.";
        return $"{sectors}{ranks}. {cost}";
    }

    /// <summary>Every sector with the rank until which it takes too long, one on each line.</summary>
    public static string Details(IReadOnlyList<SectorOverLimit> over, EtaSettings settings, Func<uint, string> pointName)
        => string.Join("\n", over.Select(sector => $"{pointName(sector.Point)}: over {settings.GetEffectiveDurationLimitHours()}h {(sector.FitsFromRank is { } rank ? $"until rank {rank}" : $"all the way to rank {settings.TargetRank}")}"));
}
