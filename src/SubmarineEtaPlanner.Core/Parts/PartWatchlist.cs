using MessagePack;

namespace SubmarineEtaPlanner.Planner;

/// <summary>Inventory membership and intended fleet size. The tracker owns actual submarines.</summary>
[Serializable]
public sealed record PartCompany(
    string FcIdKey, ulong? GameFreeCompanyId, string Label, string World, int FleetSize,
    bool Watching = true, bool FromTracker = false, int LastTrackedCount = 0)
{
    internal bool Unlinked => !FromTracker && GameFreeCompanyId is null;
    internal string DisplayName => string.IsNullOrEmpty(World) ? Label : $"{Label} - {World}";

    internal static PartCompany ForGameFc(ulong id, string label, string world)
        => id == 0 ? throw new ArgumentOutOfRangeException(nameof(id))
            : new(Convert.ToHexString(MessagePackSerializer.Serialize(id)), id, label, world, PartWatchlist.DefaultFleetSize);

    // Recorded characters are picker candidates only. The user decides which FCs to watch.
    internal static PartCompany[] FromObservations(IReadOnlyList<PartObservation> observations)
        => observations.Where(item => item.FreeCompanyId > 0 && !item.IsChest)
            .GroupBy(item => item.FreeCompanyId)
            .Select(group =>
            {
                var sample = group.MaxBy(item => item.ObservedAtUtc)!;
                return ForGameFc(group.Key, sample.FreeCompanyTag ?? $"FC of {sample.CharacterName}", sample.World)
                    with { Watching = false };
            }).ToArray();
}

[Serializable]
public sealed class PartWatchlist
{
    internal const int DefaultFleetSize = 4;

    public bool AutoWatchNewFcs { get; set; } = true;
    public List<PartCompany> Companies { get; set; } = [];

    /// <summary>How many submarines each tracked FC is planned to have. An FC off the list has no plan, so it keeps the ones it has.</summary>
    internal IReadOnlyDictionary<string, int> PlannedFleetSizes()
        => Companies.Where(company => company.FromTracker)
            .DistinctBy(company => company.FcIdKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(company => company.FcIdKey, company => company.Watching ? company.FleetSize : 0, StringComparer.OrdinalIgnoreCase);

    /// <summary>What <see cref="Sync"/> is going to plan for an FC it has not seen.</summary>
    internal int FleetSizeOfNewFcs => AutoWatchNewFcs ? DefaultFleetSize : 0;

    internal bool Normalize()
    {
        var clean = (Companies ?? []).Where(company => company is not null &&
                company.FcIdKey is { Length: > 0 } key && key.Length % 2 == 0 && key.All(Uri.IsHexDigit) &&
                company.GameFreeCompanyId != 0 && company.Label is not null && company.World is not null)
            .DistinctBy(company => company.FcIdKey, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(company => company.GameFreeCompanyId is { } id ? $"fc-{id}" : company.FcIdKey)
            .Select(company => company with
            {
                FcIdKey = company.FcIdKey.ToUpperInvariant(),
                FleetSize = Math.Clamp(company.FleetSize, 0, 4),
                LastTrackedCount = Math.Max(0, company.LastTrackedCount),
            }).ToList();
        if (Companies is not null && Companies.SequenceEqual(clean)) return false;
        Companies = clean;
        return true;
    }

    // A numeric FC ID is the same across alts, renames and alternative MessagePack encodings.
    // Tags and worlds are display labels and cannot safely identify a company.
    internal bool Sync(IReadOnlyList<FcState> tracked, Action<string, string>? onKeyChanged = null)
    {
        var changed = false;
        // A re-encoded ID can leave two rows. Prefer a populated row and break ties consistently.
        foreach (var fc in tracked.OrderByDescending(row => row.Submarines.Count)
                     .ThenBy(row => row.FcIdKey, StringComparer.Ordinal)
                     .DistinctBy(row => row.GameFreeCompanyId is > 0 ? $"fc-{row.GameFreeCompanyId}" : row.FcIdKey))
        {
            var id = fc.GameFreeCompanyId is > 0 ? fc.GameFreeCompanyId : null;
            var key = fc.FcIdKey;
            var index = Companies.FindIndex(item => item.FcIdKey == key || (id.HasValue && item.GameFreeCompanyId == id));
            var previous = index < 0 ? null : Companies[index];
            var next = new PartCompany(key, id, fc.FreeCompanyTag, fc.World,
                previous?.FleetSize ?? DefaultFleetSize,
                previous?.Watching ?? AutoWatchNewFcs, true, fc.Submarines.Count);
            if (previous == next) continue;
            if (previous is not null && previous.FcIdKey != key)
                onKeyChanged?.Invoke(previous.FcIdKey, key);
            if (index < 0) Companies.Add(next);
            else Companies[index] = next;
            changed = true;
        }
        return changed;
    }

    internal bool UpdateLocalLabel(ulong id, string label, string world)
    {
        var index = Companies.FindIndex(company => !company.FromTracker && company.GameFreeCompanyId == id);
        if (index < 0 || string.IsNullOrWhiteSpace(label)) return false;
        var previous = Companies[index];
        if (previous.Label == label && previous.World == world) return false;
        Companies[index] = previous with { Label = label, World = world };
        return true;
    }

    internal PartCompany? AddPlan(string name, string world, int size = DefaultFleetSize)
    {
        name = name.Trim();
        world = world.Trim();
        if (name.Length == 0 || world.Length == 0 || Companies.Any(item => item.Unlinked &&
            string.Equals(item.Label, name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(item.World, world, StringComparison.OrdinalIgnoreCase))) return null;

        var company = new PartCompany(Convert.ToHexString(Guid.NewGuid().ToByteArray()), null,
            name, world, Math.Clamp(size, 1, 4));
        Companies.Add(company);
        return company;
    }

    internal void Watch(PartCompany company, int size)
    {
        var index = Companies.FindIndex(item => item.FcIdKey == company.FcIdKey ||
            (company.GameFreeCompanyId.HasValue && company.GameFreeCompanyId == item.GameFreeCompanyId));
        var updated = (index < 0 ? company : Companies[index]) with
        {
            Watching = true,
            FleetSize = Math.Clamp(size, 0, 4),
        };
        if (index < 0) Companies.Add(updated);
        else Companies[index] = updated;
    }

    internal void Remove(PartCompany company)
    {
        var index = Companies.IndexOf(company);
        if (index < 0) return;
        // Keep a membership decision for known FCs so a refresh cannot add them back.
        if (company.Unlinked) Companies.RemoveAt(index);
        else Companies[index] = company with { Watching = false };
    }

    // A character seen only in the picker has no saved fleet size to merge into the plan.
    internal int LinkedFleetSize(PartCompany plan, PartCompany destination)
        => destination.Watching || Companies.Contains(destination)
            ? Math.Max(plan.FleetSize, destination.FleetSize) : plan.FleetSize;

    internal bool Link(PartCompany plan, PartCompany destination)
    {
        if (!plan.Unlinked || destination.Unlinked || !Companies.Remove(plan)) return false;
        Watch(destination, LinkedFleetSize(plan, destination));
        return true;
    }

    internal IEnumerable<(FcState Fleet, int TargetSize, bool Waiting)> Resolve(IReadOnlyList<FcState> tracked)
    {
        var fleets = tracked.ToDictionary(fc => fc.FcIdKey);
        foreach (var item in Companies.Where(company => company.Watching))
        {
            if (fleets.TryGetValue(item.FcIdKey, out var fleet))
            {
                yield return (fleet, item.FleetSize, false);
                continue;
            }

            // This empty fleet only supplies an inventory identity. Never send it to the simulator.
            var local = new FcState(Convert.FromHexString(item.FcIdKey), item.Label, item.World,
                new HashSet<uint>(), new HashSet<uint>(), [])
            {
                GameFreeCompanyId = item.GameFreeCompanyId,
                UnlockDataKnown = false,
            };
            // A temporarily missing fleet must not turn its existing boats into starter requests.
            var waiting = item.LastTrackedCount > 0;
            yield return (local, waiting ? 0 : item.FleetSize, waiting);
        }
    }
}
