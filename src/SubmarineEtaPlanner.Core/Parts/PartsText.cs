namespace SubmarineEtaPlanner.Planner;

/// <summary>The Parts page in words.</summary>
internal static class PartsText
{
    private static string Count(long count, string one) => $"{count:N0} {one}{(count == 1 ? "" : "s")}";

    /// <summary>"3 Whale bridges"</summary>
    public static string Parts(long count, int partId) => Count(count, SubmarineParts.Name(partId));

    /// <summary>"A, B and 4 more", so the first ones can be acted on without opening anything.</summary>
    public static string Names(IReadOnlyList<string> tags, int most = 3)
        => tags.Count <= most ? IncomeText.Names(tags, most) : $"{string.Join(", ", tags.Take(most - 1))} and {tags.Count - most + 1} more";

    public static string? Ready(IReadOnlyCollection<PartNeedRow> rows)
    {
        var fleets = rows.Where(row => row.Ready > 0).OrderByDescending(row => row.Ready)
            .ThenBy(row => row.Plan.Fleet.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
        var submarines = fleets.Sum(row => row.Ready);
        return submarines == 0 ? null : $"{Count(submarines, "submarine")} can be refitted with parts you already have: {Names(Tags(fleets.Select(row => row.Plan)))}.";
    }

    /// <summary>Storage nobody looked into counts as empty, so the numbers can only be too high.</summary>
    public static string? Unseen(IEnumerable<PartPlan> plans)
    {
        var unseen = plans.Where(plan => plan.Sources.Length == 0 && plan.Missing > 0 && plan.Fleet.GameFreeCompanyId is > 0).ToArray();
        return unseen.Length == 0 ? null
            : $"The storage of {Names(Tags(unseen))} was never seen, so {(unseen.Length == 1 ? "this FC" : "these FCs")} may need less.";
    }

    public static string? Unplanned(IEnumerable<PartPlan> plans)
    {
        var broken = plans.Where(plan => plan.Incomplete).ToArray();
        return broken.Length == 0 ? null : $"{Names(Tags(broken))} {(broken.Length == 1 ? "is" : "are")} not fully counted. Open the row to see why.";
    }

    /// <summary>What one FC still needs, said before its parts and submarines are listed.</summary>
    public static string About(PartNeedRow row)
    {
        var plan = row.Plan;
        if (plan.WaitingForTracker) return "SubmarineTracker does not list this FC's submarines at the moment. Their parts are planned again as soon as it does.";
        var parts = new List<string>();
        if (row.Ready > 0) parts.Add($"{Count(row.Ready, "submarine")} can be refitted with parts you already have.");
        if (plan.Missing > 0) parts.Add($"{Count(plan.Missing, "part")} to craft.");
        else if (row.Ready == 0 && plan.Parts.Any(part => part.Needed > 0)) parts.Add("Every part for this is there already.");
        if (plan.Fleet.GameFreeCompanyId is not > 0) parts.Add("This is a plan by name, so it has no storage yet.");
        else if (plan.Sources.Length == 0) parts.Add("Its storage was never seen, so it may need less.");
        return string.Join(" ", parts);
    }

    /// <summary>When the first change is due. Negative time does not exist here: overdue is simply now.</summary>
    public static string When(int ranksAway) => ranksAway <= 0 ? "Now" : $"In {Count(ranksAway, "rank")}";

    public static string Source(PartObservation source) => source.Kind switch
    {
        PartSourceKind.Chest => $"FC chest, tab {source.ChestTab}",
        PartSourceKind.Character => $"Bags of {source.CharacterName}",
        _ => $"{source.RetainerName}, retainer of {source.CharacterName}",
    };

    /// <summary>Where the parts that need no crafting are.</summary>
    public static string? Where(PartPlan plan, PartBalance part)
    {
        var places = plan.Sources.Where(source => source.Counts.ContainsKey(part.PartId)).OrderByDescending(source => source.Counts[part.PartId])
            .Select(source => $"{source.Counts[part.PartId]:N0} in {source.Kind switch
            {
                PartSourceKind.Chest => $"the FC chest, tab {source.ChestTab}",
                PartSourceKind.Character => $"the bags of {source.CharacterName}",
                _ => $"{source.RetainerName}'s inventory, retainer of {source.CharacterName}",
            }}").ToList();
        if (places.Count > 3) places = [.. places.Take(2), $"{places.Count - 2} more places"];
        if (part.Reused > 0) places.Add($"{part.Reused:N0} coming off other submarines");
        return places.Count == 0 ? null : string.Join(", ", places);
    }

    public static string Contents(IReadOnlyDictionary<int, int> counts)
        => counts.Count == 0 ? "No submarine parts" : string.Join(", ", counts.OrderBy(pair => pair.Key).Select(pair => Parts(pair.Value, pair.Key)));

    /// <summary>The list as plain text, for a note or a chat.</summary>
    public static string Copy(IReadOnlyCollection<PartPlan> plans, string scope, bool withFcs)
    {
        var summary = PartCraftSummary.Create(plans);
        var labels = Labels(plans.Select(plan => plan.Fleet).ToArray());
        var lines = new List<string> { $"{Count(summary.Total, "part")} to craft {scope}" };
        lines.AddRange(summary.Rows.Select(row => $"{row.Total:N0} × {SubmarineParts.Name(row.PartId)}" +
            (withFcs ? $" ({string.Join(", ", row.FreeCompanies.Select(need => $"{labels[need.Fleet.FcIdKey]} {need.Missing:N0}{(need.IsEstimate ? "*" : "")}"))})" : "")));
        if (summary.IsEstimate) lines.Add($"* Storage never seen, so {string.Join(", ", summary.Unobserved.Select(fc => labels[fc.FcIdKey]))} may need less.");
        if (summary.Incomplete.Count > 0) lines.Add($"Not fully counted: {string.Join(", ", summary.Incomplete.Select(fc => labels[fc.FcIdKey]))}.");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>The tag where it says enough. Two FCs can share a tag, and even a tag and a world.</summary>
    public static IReadOnlyDictionary<string, string> Labels(IReadOnlyCollection<FcState> fleets)
    {
        var tags = fleets.CountBy(fc => fc.FreeCompanyTag, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        var names = fleets.CountBy(fc => fc.DisplayName, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        return fleets.ToDictionary(fc => fc.FcIdKey, fc => names[fc.DisplayName] > 1 ? $"{fc.DisplayName} ({fc.GameFreeCompanyId?.ToString() ?? "plan"})"
            : string.IsNullOrWhiteSpace(fc.FreeCompanyTag) || tags[fc.FreeCompanyTag] > 1 ? fc.DisplayName : fc.FreeCompanyTag);
    }

    public static string[] Tags(IEnumerable<PartPlan> plans)
        => plans.Select(plan => string.IsNullOrWhiteSpace(plan.Fleet.FreeCompanyTag) ? plan.Fleet.DisplayName : plan.Fleet.FreeCompanyTag).ToArray();
}
