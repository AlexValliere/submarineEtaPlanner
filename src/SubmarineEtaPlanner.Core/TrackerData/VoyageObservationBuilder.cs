using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.TrackerData;

internal readonly record struct VoyageObservationRawRow(
    byte[] FcId,
    long SubmarineId,
    DateTimeOffset ReturnAtUtc,
    uint SectorId,
    int Rank,
    int Surveillance,
    int Retrieval,
    int Favor,
    uint PrimaryItemId,
    long PrimaryItemCount,
    uint AdditionalItemId,
    long AdditionalItemCount)
{
    public string FcIdKey => Convert.ToHexString(FcId);
}

internal static class VoyageObservationBuilder
{
    public static IReadOnlyList<VoyageObservation> Build(
        IEnumerable<VoyageObservationRawRow> rows,
        IReadOnlyList<SalvageItemValue> salvageItems,
        ICollection<string> warnings)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(salvageItems);
        ArgumentNullException.ThrowIfNull(warnings);

        var ordered = rows.OrderBy(row => row.FcIdKey, StringComparer.Ordinal)
            .ThenBy(row => row.SubmarineId)
            .ThenBy(row => row.ReturnAtUtc);
        return BuildOrdered(ordered, salvageItems, warnings, CancellationToken.None).ToArray();
    }

    // SQLite already orders by FC, submarine and return. Keep only the current voyage's
    // aggregates and emit a snapshot of them before reusing the buffers for the next one.
    public static IEnumerable<VoyageObservation> BuildOrdered(
        IEnumerable<VoyageObservationRawRow> rows,
        IReadOnlyList<SalvageItemValue> salvageItems,
        ICollection<string> warnings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var itemValues = salvageItems.ToDictionary(item => item.ItemId);
        var sectors = new HashSet<uint>();
        var quantities = new Dictionary<uint, long>();
        var conflictingStats = new HashSet<VoyageStats>();
        VoyageObservationRawRow first = default;
        string? fcIdKey = null;
        ulong? gameFcId = null;
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var changedFc = fcIdKey is null || !row.FcId.AsSpan().SequenceEqual(first.FcId);
            if (changedFc || row.SubmarineId != first.SubmarineId || row.ReturnAtUtc != first.ReturnAtUtc)
            {
                if (fcIdKey is not null)
                {
                    yield return FinishVoyage(fcIdKey);
                    cancellationToken.ThrowIfCancellationRequested();
                    sectors.Clear();
                    quantities.Clear();
                    conflictingStats.Clear();
                }
                if (changedFc)
                {
                    fcIdKey = row.FcIdKey;
                    gameFcId = FreeCompanyIdDecoder.TryDecode(row.FcId);
                }
                first = row;
            }
            if (VoyageStats.From(row) != VoyageStats.From(first))
                conflictingStats.Add(VoyageStats.From(row));
            sectors.Add(row.SectorId);
            AddItem(quantities, itemValues, row.PrimaryItemId, row.PrimaryItemCount);
            AddItem(quantities, itemValues, row.AdditionalItemId, row.AdditionalItemCount);
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (fcIdKey is not null) yield return FinishVoyage(fcIdKey);

        VoyageObservation FinishVoyage(string key)
        {
            var returned = first.ReturnAtUtc.ToUniversalTime();
            if (conflictingStats.Count > 0)
            {
                warnings.Add(
                    $"Historical voyage {key}/{first.SubmarineId} returning at {returned:O} " +
                    $"has inconsistent rank or stats; retained the first values {VoyageStats.From(first)} " +
                    $"and observed {string.Join(", ", conflictingStats)}.");
            }

            var items = quantities.OrderBy(pair => pair.Key).Select(pair =>
            {
                var item = itemValues[pair.Key];
                return new SalvageItemTotal(item.ItemId, item.Name, item.NpcSalePrice, pair.Value);
            }).ToArray();
            return new VoyageObservation(key, gameFcId, first.SubmarineId, returned, sectors.Order().ToArray(),
                first.Rank, first.Surveillance, first.Retrieval, first.Favor, items);
        }
    }

    private static void AddItem(
        IDictionary<uint, long> quantities,
        IReadOnlyDictionary<uint, SalvageItemValue> itemValues,
        uint itemId,
        long quantity)
    {
        if (quantity <= 0 || !itemValues.ContainsKey(itemId))
            return;

        quantities.TryGetValue(itemId, out var currentQuantity);
        quantities[itemId] = checked(currentQuantity + quantity);
    }

    private readonly record struct VoyageStats(
        int Rank,
        int Surveillance,
        int Retrieval,
        int Favor)
    {
        public static VoyageStats From(VoyageObservationRawRow row)
            => new(row.Rank, row.Surveillance, row.Retrieval, row.Favor);

        public override string ToString()
            => $"(rank {Rank}, surveillance {Surveillance}, retrieval {Retrieval}, favor {Favor})";
    }
}
