namespace SubmarineEtaPlanner.Planner;

internal sealed record PartCraftNeed(FcState Fleet, long Missing, bool IsEstimate);

internal sealed record PartCraftRow(int PartId, IReadOnlyList<PartCraftNeed> FreeCompanies)
{
    public long Total => FreeCompanies.Sum(need => need.Missing);
    public bool IsEstimate => FreeCompanies.Any(need => need.IsEstimate);
}

internal sealed record PartCraftSummary(IReadOnlyList<PartCraftRow> Rows, int FcCount,
    IReadOnlyList<FcState> Incomplete, IReadOnlyList<FcState> Unobserved)
{
    public long Total => Rows.Sum(row => row.Total);
    public bool IsEstimate => Unobserved.Count > 0;

    /// <summary>Combine the selected FCs' shortages after each has used its own spare and reusable parts.</summary>
    public static PartCraftSummary Create(IEnumerable<PartPlan> plans)
    {
        var ordered = plans.Where(plan => !plan.IgnoreForCrafting)
            .OrderBy(plan => plan.Fleet.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(plan => plan.Fleet.FcIdKey, StringComparer.Ordinal).ToArray();
        var shortages = ordered.Where(plan => plan.Missing > 0).ToArray();
        var rows = shortages.SelectMany(plan => plan.Parts.Where(part => part.Missing > 0)
                .Select(part => (part.PartId, Need: new PartCraftNeed(plan.Fleet, part.Missing, plan.Sources.Length == 0))))
            .GroupBy(entry => entry.PartId)
            .OrderBy(group => group.Key)
            .Select(group => new PartCraftRow(group.Key, group.Select(entry => entry.Need).ToArray()))
            .ToArray();

        // A missing tracker fleet may have no rows at all. Keep its warning visible even then.
        return new(rows, shortages.Length,
            ordered.Where(plan => plan.Incomplete).Select(plan => plan.Fleet).ToArray(),
            shortages.Where(plan => plan.Sources.Length == 0).Select(plan => plan.Fleet).ToArray());
    }
}
