using System.Collections.ObjectModel;
using System.Globalization;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner;

public sealed record PinnedFarmingRouteParseResult(
    IReadOnlyList<uint> SectorIds,
    IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;

    public string ErrorMessage => string.Join(" ", Errors);
}

public static class PinnedFarmingRouteParser
{
    private static readonly char[] Separators = [',', ' ', '\t', '\r', '\n'];

    public static PinnedFarmingRouteParseResult Parse(
        string? input,
        Func<uint, bool> isKnownSector)
    {
        ArgumentNullException.ThrowIfNull(isKnownSector);

        if (string.IsNullOrWhiteSpace(input))
        {
            return new PinnedFarmingRouteParseResult(
                [],
                ["Enter at least one positive sector ID, or use Clear pin."]);
        }

        var sectorIds = new List<uint>();
        var errors = new List<string>();
        var seen = new HashSet<uint>();
        var tokens = input.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return new PinnedFarmingRouteParseResult(
                [],
                ["Enter at least one positive sector ID, or use Clear pin."]);
        }

        foreach (var token in tokens)
        {
            if (!long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ||
                value <= 0 ||
                value > uint.MaxValue)
            {
                errors.Add($"'{token}' is not a positive sector ID.");
                continue;
            }

            var sectorId = checked((uint)value);
            if (seen.Add(sectorId))
                sectorIds.Add(sectorId);
        }

        var unknownSectorIds = sectorIds.Where(sectorId => !isKnownSector(sectorId)).ToArray();
        if (unknownSectorIds.Length > 0)
            errors.Add($"Unknown sector IDs: {string.Join(", ", unknownSectorIds)}.");

        return new PinnedFarmingRouteParseResult(
            new ReadOnlyCollection<uint>(sectorIds),
            new ReadOnlyCollection<string>(errors));
    }
}

public sealed record SubmarineSetupDraft(
    SubmarineAssignment Assignment,
    IReadOnlyList<uint>? PinnedFarmingRoute,
    int? CollectionDelayMinutes = null)
{
    public static SubmarineSetupDraft Automatic { get; } = new(SubmarineAssignment.Auto, null);

    public SubmarineSetupDraft WithPinnedFarmingRoute(IReadOnlyList<uint>? route)
        => this with { PinnedFarmingRoute = CopyRoute(route) };

    internal SubmarinePreferences ToPreferences() => new()
    {
        Assignment = Assignment,
        PinnedFarmingRoute = PinnedFarmingRoute is { Count: > 0 } ? PinnedFarmingRoute.ToList() : null,
        CollectionDelayMinutes = CollectionDelayMinutes is { } minutes ? Math.Max(0, minutes) : null,
    };

    internal static IReadOnlyList<uint>? CopyRoute(IReadOnlyList<uint>? route)
        => route is null || route.Count == 0
            ? null
            : new ReadOnlyCollection<uint>(route.ToArray());
}

public sealed record FcSetupDraft(
    int? TargetRankOverride,
    FcStrategyPreset? StrategyOverride,
    FuelStockMode FuelStockMode,
    ulong? FuelHolderCharacterId,
    int ManualCeruleumTanks,
    int? CeruleumReserve,
    IReadOnlyDictionary<long, SubmarineSetupDraft> Submarines)
{
    /// <summary>The same number entered again is a new count, so the moment decides what changed.</summary>
    public ManualFuelCount ManualCount { get; init; } = ManualFuelCount.Unknown;

    public static FcSetupDraft Capture(
        FcPreferences preferences,
        IEnumerable<long> submarineIds)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(submarineIds);

        var submarines = submarineIds
            .Distinct()
            .ToDictionary(
                submarineId => submarineId,
                submarineId => preferences.Submarines is not null &&
                               preferences.Submarines.TryGetValue(submarineId, out var saved) &&
                               saved is not null
                    ? new SubmarineSetupDraft(
                        saved.Assignment,
                        SubmarineSetupDraft.CopyRoute(saved.PinnedFarmingRoute),
                        saved.CollectionDelayMinutes)
                    : SubmarineSetupDraft.Automatic);
        return new FcSetupDraft(
            preferences.TargetRankOverride,
            preferences.StrategyOverride,
            preferences.FuelStockMode,
            preferences.FuelHolderCharacterId,
            Math.Max(0, preferences.ManualCeruleumTanks.GetValueOrDefault()),
            preferences.CeruleumReserve,
            new ReadOnlyDictionary<long, SubmarineSetupDraft>(submarines))
        {
            ManualCount = ManualFuelCount.Saved(preferences),
        };
    }

    public FcSetupDraft WithSubmarine(long submarineId, SubmarineSetupDraft submarine)
    {
        ArgumentNullException.ThrowIfNull(submarine);
        var submarines = Submarines.ToDictionary(pair => pair.Key, pair => pair.Value);
        submarines[submarineId] = submarine with
        {
            PinnedFarmingRoute = SubmarineSetupDraft.CopyRoute(submarine.PinnedFarmingRoute),
        };
        return this with
        {
            Submarines = new ReadOnlyDictionary<long, SubmarineSetupDraft>(submarines),
        };
    }

    /// <summary>What saving this draft would change. Undoing an edit by hand brings it back to nothing.</summary>
    public FcSetupDraftApplyResult CompareTo(FcPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        var fcSettingsChanged = preferences.TargetRankOverride != TargetRankOverride ||
                                preferences.StrategyOverride != StrategyOverride;
        var fuelSettingsChanged = preferences.FuelStockMode != FuelStockMode ||
                                  preferences.FuelHolderCharacterId != FuelHolderCharacterId ||
                                  preferences.ManualCeruleumTanks.GetValueOrDefault() != NormalizedManualTanks ||
                                  preferences.ManualCountedAtUtc != ManualCount.AtUtc ||
                                  preferences.CeruleumReserve != NormalizedReserve;
        var assignmentChanged = false;
        var pinnedRouteChanged = false;
        foreach (var (submarineId, draft) in Submarines)
        {
            var saved = preferences.Submarines?.GetValueOrDefault(submarineId);
            var updated = draft.ToPreferences();
            assignmentChanged |= (saved?.Assignment ?? SubmarineAssignment.Auto) != draft.Assignment;
            pinnedRouteChanged |= !RoutesEqual(SubmarineSetupDraft.CopyRoute(saved?.PinnedFarmingRoute), updated.PinnedFarmingRoute);
            fuelSettingsChanged |= saved?.CollectionDelayMinutes != updated.CollectionDelayMinutes;
        }
        return new(fcSettingsChanged, fuelSettingsChanged, assignmentChanged, pinnedRouteChanged);
    }

    public FcSetupDraftApplyResult ApplyTo(FcPreferences preferences)
    {
        var changes = CompareTo(preferences);
        preferences.Submarines ??= [];
        preferences.TargetRankOverride = TargetRankOverride;
        preferences.StrategyOverride = StrategyOverride;
        preferences.FuelStockMode = Enum.IsDefined(FuelStockMode) ? FuelStockMode : FuelStockMode.Automatic;
        preferences.FuelHolderCharacterId = FuelHolderCharacterId is null or 0 ? null : FuelHolderCharacterId;
        preferences.ManualCeruleumTanks = NormalizedManualTanks;
        ManualCount.SaveTo(preferences);
        preferences.CeruleumReserve = NormalizedReserve;

        foreach (var (submarineId, draft) in Submarines)
        {
            var updated = draft.ToPreferences();
            if (updated.Assignment == SubmarineAssignment.Auto &&
                updated.PinnedFarmingRoute is null && updated.CollectionDelayMinutes is null)
                preferences.Submarines.Remove(submarineId);
            else
                preferences.Submarines[submarineId] = updated;
        }

        return changes;
    }

    private int NormalizedManualTanks => Math.Max(0, ManualCeruleumTanks);
    private int? NormalizedReserve => CeruleumReserve is { } reserve ? Math.Max(0, reserve) : null;

    private static bool RoutesEqual(IReadOnlyList<uint>? left, IReadOnlyList<uint>? right)
        => left is null ? right is null : right is not null && left.SequenceEqual(right);
}

public sealed record FcSetupDraftApplyResult(
    bool FcSettingsChanged,
    bool FuelSettingsChanged,
    bool AssignmentChanged,
    bool PinnedRouteChanged)
{
    public bool Any => FcSettingsChanged || FuelSettingsChanged || AssignmentChanged || PinnedRouteChanged;
    public bool EtaRefreshRequired => FcSettingsChanged || AssignmentChanged;
}
