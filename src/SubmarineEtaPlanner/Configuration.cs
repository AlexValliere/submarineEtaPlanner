using Dalamud.Configuration;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = EtaSettingsMigration.CurrentVersion;

    public EtaSettings Settings { get; set; } = null!;

    public bool WindowOpen { get; set; } = true;

    public Dictionary<string, FcPreferences> FreeCompanyPreferences { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public PartWatchlist PartWatchlist { get; set; } = new();

    public OperationsView OperationsView { get; set; } = OperationsView.AllFleets;

    public OperationsSort OperationsSort { get; set; } = OperationsSort.NextReturnActionsFirst;

    public OperationsTimeMode OperationsTimeMode { get; set; } = OperationsTimeMode.TimeLeft;

    public int OperationsReturnWindowHours { get; set; } = OperationsReturnWindowPreferences.DefaultHours;

    public LevelingSort LevelingSort { get; set; } = LevelingSort.FarmReadyEta;

    public LevelingFilter LevelingFilter { get; set; } = LevelingFilter.All;

    public IncomePeriod IncomePeriod { get; set; } = IncomePeriod.Days30;

    public IncomeSort IncomeSort { get; set; } = IncomeSort.GrossGil;

    public IncomeView IncomeView { get; set; } = IncomeViewPreferences.Default;

    public bool ShowIncomeChart { get; set; } = true;

    public IncomeDisplayMode IncomeDisplayMode { get; set; } = IncomeDisplayMode.History;

    public IncomeProjectionHorizon IncomeProjectionHorizon { get; set; } = IncomeProjectionHorizon.Days365;

    public bool ShowIncomeProjectionChart { get; set; }

    public bool AllowPreviousRankIncomeApproximations { get; set; } = true;

    public bool Migrate()
    {
        var changed = false;
        if (PartWatchlist is null)
        {
            PartWatchlist = new();
            changed = true;
        }
        changed |= PartWatchlist.Normalize();
        if (Settings is null)
        {
            Settings = EtaSettings.CreateDefault();
            changed = true;
        }
        if (FreeCompanyPreferences is null)
        {
            FreeCompanyPreferences = new Dictionary<string, FcPreferences>(StringComparer.OrdinalIgnoreCase);
            changed = true;
        }
        else if (!FreeCompanyPreferences.Comparer.Equals(StringComparer.OrdinalIgnoreCase))
        {
            FreeCompanyPreferences = new Dictionary<string, FcPreferences>(FreeCompanyPreferences, StringComparer.OrdinalIgnoreCase);
            changed = true;
        }
        var version = Version;
        if (version < 11 && OperationsView == OperationsView.ReturningSoon)
        {
            OperationsView = OperationsView.AllFleets;
            changed = true;
        }
        changed |= EtaSettingsMigration.Migrate(Settings, ref version);
        Version = version;
        changed |= NormalizeViewPreferences();
        return changed;
    }

    public FcPreferences GetFcPreferences(string fcIdKey)
    {
        if (!FreeCompanyPreferences.TryGetValue(fcIdKey, out var preferences))
        {
            preferences = new FcPreferences();
            FreeCompanyPreferences[fcIdKey] = preferences;
        }

        return preferences;
    }

    public bool IsFcVisible(string fcIdKey)
        => !GetFcPreferences(fcIdKey).Hidden;

    // Alternative Tracker encodings may coexist. Keep both sets of setup and voyage preferences.
    // When linking a plan, the real FC's own farming build takes precedence.
    internal void CopyInventoryPreferences(string oldKey, string newKey)
    {
        if (string.Equals(oldKey, newKey, StringComparison.OrdinalIgnoreCase) ||
            !FreeCompanyPreferences.TryGetValue(oldKey, out var previous)) return;
        var destination = GetFcPreferences(newKey);
        destination.Favorite |= previous.Favorite;
        destination.IgnoreForCrafting |= previous.IgnoreForCrafting;
        destination.FarmingBuildOverride ??= previous.FarmingBuildOverride;
    }

    internal bool LinkPartPlan(PartCompany plan, PartCompany destination)
    {
        if (!PartWatchlist.Link(plan, destination)) return false;
        CopyInventoryPreferences(plan.FcIdKey, destination.FcIdKey);
        FreeCompanyPreferences.Remove(plan.FcIdKey);
        return true;
    }

    public IReadOnlySet<string> GetHiddenFreeCompanyIds()
        => FreeCompanyPreferences
            .Where(pair => pair.Value?.Hidden == true)
            .Select(pair => pair.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, FcSimulationOverride> GetSimulationOverrides()
        => FreeCompanyPreferences
            .Select(pair => new
            {
                pair.Key,
                SimulationOverride = FcSimulationOverride.FromPreferences(pair.Value),
            })
            .Where(pair => pair.SimulationOverride is not null)
            .ToDictionary(
                pair => pair.Key,
                pair => pair.SimulationOverride!,
                StringComparer.OrdinalIgnoreCase);

    private bool NormalizeViewPreferences()
    {
        var changed = false;
        if (!Enum.IsDefined(OperationsView) || OperationsView == global::SubmarineEtaPlanner.OperationsView.ReturningSoon) { OperationsView = global::SubmarineEtaPlanner.OperationsView.AllFleets; changed = true; }
        if (!Enum.IsDefined(OperationsSort)) { OperationsSort = global::SubmarineEtaPlanner.OperationsSort.NextReturnActionsFirst; changed = true; }
        if (!Enum.IsDefined(OperationsTimeMode)) { OperationsTimeMode = global::SubmarineEtaPlanner.OperationsTimeMode.TimeLeft; changed = true; }
        var normalizedReturnWindow = OperationsReturnWindowPreferences.Normalize(OperationsReturnWindowHours);
        if (OperationsReturnWindowHours != normalizedReturnWindow) { OperationsReturnWindowHours = normalizedReturnWindow; changed = true; }
        if (!Enum.IsDefined(LevelingSort)) { LevelingSort = global::SubmarineEtaPlanner.LevelingSort.FarmReadyEta; changed = true; }
        if (!Enum.IsDefined(LevelingFilter)) { LevelingFilter = global::SubmarineEtaPlanner.LevelingFilter.All; changed = true; }
        if (!Enum.IsDefined(IncomePeriod)) { IncomePeriod = global::SubmarineEtaPlanner.IncomePeriod.Days30; changed = true; }
        var normalizedIncomeSort = IncomeSortPreferences.Normalize(IncomeSort);
        if (IncomeSort != normalizedIncomeSort) { IncomeSort = normalizedIncomeSort; changed = true; }
        var normalizedIncomeView = IncomeViewPreferences.Normalize(IncomeView);
        if (IncomeView != normalizedIncomeView) { IncomeView = normalizedIncomeView; changed = true; }
        var normalizedIncomeMode = IncomeProjectionPreferences.Normalize(IncomeDisplayMode);
        if (IncomeDisplayMode != normalizedIncomeMode) { IncomeDisplayMode = normalizedIncomeMode; changed = true; }
        var normalizedProjectionHorizon = IncomeProjectionPreferences.Normalize(IncomeProjectionHorizon);
        if (IncomeProjectionHorizon != normalizedProjectionHorizon) { IncomeProjectionHorizon = normalizedProjectionHorizon; changed = true; }
        foreach (var key in FreeCompanyPreferences.Keys.ToArray())
        {
            var preferences = FreeCompanyPreferences[key];
            if (preferences is null)
            {
                FreeCompanyPreferences[key] = new FcPreferences();
                changed = true;
                continue;
            }
            if (preferences.StrategyOverride is { } strategy && !Enum.IsDefined(strategy))
            {
                preferences.StrategyOverride = null;
                changed = true;
            }
            if (preferences.TargetRankOverride is <= 0)
            {
                preferences.TargetRankOverride = 1;
                changed = true;
            }
            changed |= FcPreferencesMigration.Normalize(preferences);
        }

        return changed;
    }
}

public enum OperationsView { ReturningSoon = 0, AllFleets = 1, Leveling = 2, Farming = 3 }
public enum OperationsSort { NextReturnActionsFirst, FarmReadyEta, FcName }
public enum LevelingSort { FarmReadyEta, LowestRank, NextAction, FcName }
public enum LevelingFilter { All, Actionable, Favorites }
public enum IncomePeriod { Days7 = 0, Days30 = 1, Days90 = 2, Lifetime = 3, Days365 = 4 }
