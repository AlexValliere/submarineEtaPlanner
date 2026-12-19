namespace SubmarineEtaPlanner;

internal enum PartSourceKind { Chest, Character, Retainer }

/// <summary>One chest tab, character inventory or retainer inventory. Counts use SubmarinePart row IDs.</summary>
public sealed record PartObservation(
    ulong FreeCompanyId,
    int ChestTab,
    ulong CharacterId,
    string CharacterName,
    string World,
    ulong RetainerId,
    string RetainerName,
    IReadOnlyDictionary<int, int> Counts,
    DateTimeOffset ObservedAtUtc)
{
    // Older files have no tag. Identity and scan confirmation use the numeric FC ID.
    public string? FreeCompanyTag { get; init; }

    // Infer the source from the IDs so saved chest and retainer observations need no migration.
    internal PartSourceKind Kind => ChestTab != 0 ? PartSourceKind.Chest
        : RetainerId != 0 ? PartSourceKind.Retainer : PartSourceKind.Character;
    internal bool IsChest => Kind == PartSourceKind.Chest;
    internal bool IsCharacter => Kind == PartSourceKind.Character;
    internal bool IsRetainer => Kind == PartSourceKind.Retainer;

    // Characters and retainers keep their own identities through FC changes.
    internal (PartSourceKind Kind, ulong Id, int Tab) SourceKey =>
        (Kind, IsChest ? FreeCompanyId : IsCharacter ? CharacterId : RetainerId, ChestTab);

    // FC zero is a confirmed departure. Keep the owner's sources out of all fleets until they rejoin.
    internal bool IsValid =>
        (IsChest
            ? FreeCompanyId != 0 && ChestTab is >= 1 and <= 5 && RetainerId == 0 && CharacterId == 0
            : CharacterId != 0 && !string.IsNullOrWhiteSpace(CharacterName) && !string.IsNullOrWhiteSpace(World)
              && (IsCharacter ? string.IsNullOrEmpty(RetainerName) : !string.IsNullOrWhiteSpace(RetainerName))) &&
        Counts is not null && Counts.All(pair => pair.Key is >= 1 and <= 40 && pair.Value > 0);

    internal bool Matches(PartObservation other)
        => FreeCompanyId == other.FreeCompanyId && ChestTab == other.ChestTab &&
           CharacterId == other.CharacterId && CharacterName == other.CharacterName && World == other.World &&
           RetainerId == other.RetainerId && RetainerName == other.RetainerName && Counts.Count == other.Counts.Count &&
           Counts.All(pair => other.Counts.TryGetValue(pair.Key, out var count) && count == pair.Value);

    internal static PartObservation[] Normalize(IEnumerable<PartObservation> observations)
    {
        var sources = new Dictionary<(PartSourceKind Kind, ulong Id, int Tab), PartObservation>();
        var owners = new Dictionary<ulong, PartObservation>();
        var tags = new Dictionary<ulong, PartObservation>();
        foreach (var item in observations)
        {
            if (item is not { IsValid: true }) continue;
            // A newer inventory read with no tag must not erase the last confirmed tag.
            if (!item.IsChest && item.FreeCompanyId > 0 && !string.IsNullOrWhiteSpace(item.FreeCompanyTag) &&
                (!tags.TryGetValue(item.FreeCompanyId, out var tagged) || tagged.ObservedAtUtc <= item.ObservedAtUtc))
                tags[item.FreeCompanyId] = item;
            if (sources.TryGetValue(item.SourceKey, out var previous) && previous.ObservedAtUtc > item.ObservedAtUtc)
                continue;
            sources[item.SourceKey] = item;
            if (item.CharacterId != 0 && (!owners.TryGetValue(item.CharacterId, out var owner) ||
                owner.ObservedAtUtc <= item.ObservedAtUtc))
                owners[item.CharacterId] = item;
        }

        // A confirmed change of FC applies to the character and their retainers. Keep each
        // inventory's own contents and observation time until it is read again.
        return sources.Values.Select(item =>
        {
            var owner = owners.GetValueOrDefault(item.CharacterId, item);
            return item with
            {
                FreeCompanyId = owner.FreeCompanyId,
                FreeCompanyTag = item.IsChest ? null : tags.GetValueOrDefault(owner.FreeCompanyId)?.FreeCompanyTag?.Trim(),
                CharacterName = owner.CharacterName,
                World = owner.World,
                ObservedAtUtc = item.ObservedAtUtc.ToUniversalTime(),
            };
        }).ToArray();
    }
}
