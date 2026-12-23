using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner;

internal enum BalanceSort { Total, Company, Characters, Chest, Seen }

/// <summary>One FC in the balances list: its counted characters, its chest, and how old the oldest of those counts is.</summary>
internal sealed record FcBalanceRow(FcState State, FcGilBalance Balance)
{
    public bool CharactersMissing => Balance.Characters.Count == 0;
    public bool ChestMissing => Balance.Chest is null;

    public DateTimeOffset? OldestAtUtc { get; } = Balance.Chest is { } chest && !(Balance.OldestWalletObservationAtUtc < chest.ObservedAtUtc)
        ? chest.ObservedAtUtc : Balance.OldestWalletObservationAtUtc;

    /// <summary>Largest first; for the date, the count that most needs another look.</summary>
    /// <param name="held">The order on screen. Leaving a character out lowers its FC's total, and the row must not move away from the pointer.</param>
    public static FcBalanceRow[] Order(IEnumerable<FcBalanceRow> rows, BalanceSort sort, Func<string, bool> isFavorite, IReadOnlyList<string>? held = null)
    {
        var pinned = rows.OrderByDescending(row => isFavorite(row.State.FcIdKey));
        if (held is not null)
        {
            var places = held.Select((id, index) => (id, index)).ToDictionary(item => item.id, item => item.index, StringComparer.OrdinalIgnoreCase);
            return pinned.ThenBy(row => places.GetValueOrDefault(row.State.FcIdKey, int.MaxValue)).ToArray();
        }
        var sorted = sort switch
        {
            BalanceSort.Company => pinned,
            BalanceSort.Characters => pinned.ThenByDescending(row => row.Balance.WalletGil ?? -1),
            BalanceSort.Chest => pinned.ThenByDescending(row => row.Balance.ChestGil ?? -1),
            BalanceSort.Seen => pinned.ThenBy(row => row.OldestAtUtc ?? DateTimeOffset.MinValue),
            _ => pinned.ThenByDescending(row => row.Balance.RecordedGil ?? -1),
        };
        return sorted.ThenBy(row => row.State.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>What to do about gil that is not in the total, or nothing when everything was seen.</summary>
    public static string? Missing(IReadOnlyCollection<FcBalanceRow> rows)
    {
        var chests = rows.Count(row => row.ChestMissing);
        var characters = rows.Count(row => row.CharactersMissing);
        var parts = new List<string>();
        if (chests > 0) parts.Add($"open the FC chest of {Companies(chests)}");
        if (characters > 0) parts.Add($"log in on a character of {Companies(characters)}");
        return parts.Count == 0 ? null : $"There may be more: {string.Join(" and ", parts)} to count that gil too.";

        static string Companies(int count) => count == 1 ? "1 FC" : $"{count} FCs";
    }
}
