namespace SubmarineEtaPlanner.Planner;

/// <summary>One kind of part: how many there are in all, and each FC's share of them.</summary>
internal sealed record PartBoardCell(int PartId, long Total, IReadOnlyDictionary<string, long> ByFc);

/// <summary>One hull type, with its four places in the order of a build code. A place without any part has no cell.</summary>
internal sealed record PartBoardRow(string Letter, string Name, PartBoardCell?[] Cells);

/// <summary>Every part of a build code at a glance: hull types down the side, hull, stern, bow and bridge across.</summary>
internal sealed record PartBoard(PartBoardRow[] Rows, long Total, long Highest)
{
    public PartBoardCell? Find(int partId) => Rows.SelectMany(row => row.Cells).FirstOrDefault(cell => cell?.PartId == partId);

    /// <summary>Hull types that nobody has or needs take no room.</summary>
    public static PartBoard Create(IEnumerable<(string FcId, int PartId, long Count)> parts)
    {
        var cells = parts.Where(part => part.Count > 0).GroupBy(part => part.PartId).ToDictionary(group => group.Key,
            group => new PartBoardCell(group.Key, group.Sum(part => part.Count),
                group.GroupBy(part => part.FcId).ToDictionary(fc => fc.Key, fc => fc.Sum(part => part.Count))));
        var rows = new List<PartBoardRow>();
        for (var type = 0; type < SubmarineParts.TypeCount; type++)
            foreach (var modified in new[] { false, true })
            {
                var row = SubmarineParts.Slots(SubmarineParts.Set(type, modified)).Select(id => cells.GetValueOrDefault(id)).ToArray();
                if (row.Any(cell => cell is not null)) rows.Add(new(SubmarineParts.Letter(type, modified), SubmarineParts.TypeName(type, modified), row));
            }
        return new(rows.ToArray(), cells.Values.Sum(cell => cell.Total), cells.Values.Select(cell => cell.Total).DefaultIfEmpty().Max());
    }
}

internal enum PartNeedSort { ToCraft, Company, Have, Needed, NextChange }

/// <summary>One FC in the list of parts to craft, for every part or for a single one.</summary>
internal sealed record PartNeedRow(PartPlan Plan, long ToCraft, long Needed)
{
    /// <summary>In storage, or coming off another submarine of the same FC in time.</summary>
    public long Have => Needed - ToCraft;
    public int Ready { get; } = Plan.CountReady();
    public int? RanksAway { get; } = Plan.RanksAway();

    public static PartNeedRow Create(PartPlan plan, int? partId)
    {
        var parts = plan.Parts.Where(part => part.Needed > 0 && (partId is null || part.PartId == partId)).ToArray();
        return new(plan, parts.Sum(part => part.Missing), parts.Sum(part => (long)part.Needed));
    }

    public static PartNeedRow[] Order(IEnumerable<PartNeedRow> rows, PartNeedSort sort, Func<string, bool> isFavorite)
    {
        var pinned = rows.OrderByDescending(row => isFavorite(row.Plan.Fleet.FcIdKey));
        var sorted = sort switch
        {
            PartNeedSort.Company => pinned,
            PartNeedSort.Have => pinned.ThenByDescending(row => row.Plan.Sources.Length == 0 ? -1 : row.Have),
            PartNeedSort.Needed => pinned.ThenByDescending(row => row.Needed),
            // What can be done today comes first, then what is due the longest.
            PartNeedSort.NextChange => pinned.ThenByDescending(row => row.Ready).ThenBy(row => row.RanksAway ?? int.MaxValue).ThenByDescending(row => row.ToCraft),
            _ => pinned.ThenByDescending(row => row.ToCraft),
        };
        return sorted.ThenBy(row => row.Plan.Fleet.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}

internal enum PartStockSort { Total, Company, Chest, Bags, Retainers, Seen }

/// <summary>One FC in the list of stored parts. A place that was never looked into has no number, which is not the same as zero.</summary>
internal sealed record PartStockRow(PartPlan Plan, long? Chest, long? Bags, long? Retainers)
{
    public long Total => (Chest ?? 0) + (Bags ?? 0) + (Retainers ?? 0);
    public DateTimeOffset? OldestAtUtc { get; } = Plan.Sources.Select(source => (DateTimeOffset?)source.ObservedAtUtc).DefaultIfEmpty().Min();

    public static PartStockRow Create(PartPlan plan, int? partId)
    {
        long? Count(PartSourceKind kind)
        {
            var sources = plan.Sources.Where(source => source.Kind == kind).ToArray();
            return sources.Length == 0 ? null
                : sources.Sum(source => partId is { } id ? source.Counts.GetValueOrDefault(id) : source.Counts.Values.Sum(count => (long)count));
        }
        return new(plan, Count(PartSourceKind.Chest), Count(PartSourceKind.Character), Count(PartSourceKind.Retainer));
    }

    public static PartStockRow[] Order(IEnumerable<PartStockRow> rows, PartStockSort sort, Func<string, bool> isFavorite)
    {
        var pinned = rows.OrderByDescending(row => isFavorite(row.Plan.Fleet.FcIdKey));
        var sorted = sort switch
        {
            PartStockSort.Company => pinned,
            PartStockSort.Chest => pinned.ThenByDescending(row => row.Chest ?? -1),
            PartStockSort.Bags => pinned.ThenByDescending(row => row.Bags ?? -1),
            PartStockSort.Retainers => pinned.ThenByDescending(row => row.Retainers ?? -1),
            PartStockSort.Seen => pinned.ThenBy(row => row.OldestAtUtc ?? DateTimeOffset.MaxValue),
            _ => pinned.ThenByDescending(row => row.Total),
        };
        return sorted.ThenBy(row => row.Plan.Fleet.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
