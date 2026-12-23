using System.Text.Json;
using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.IncomeProjectionTestData;

namespace SubmarineEtaPlanner.Tests;

public sealed class FcSetupDraftTests
{
    [Fact]
    public void RouteParserPreservesOrderAndRemovesLaterDuplicates()
    {
        var result = PinnedFarmingRouteParser.Parse("8, 3 8\t5,3", id => id is 3 or 5 or 8);

        Assert.True(result.IsValid);
        Assert.Equal([8u, 3u, 5u], result.SectorIds);
        Assert.Empty(result.Errors);
    }

    [Theory]
    [InlineData("0", "'0' is not a positive sector ID.")]
    [InlineData("-2", "'-2' is not a positive sector ID.")]
    [InlineData("one", "'one' is not a positive sector ID.")]
    [InlineData("4294967296", "'4294967296' is not a positive sector ID.")]
    public void RouteParserRejectsInvalidIds(string input, string expectedError)
    {
        var result = PinnedFarmingRouteParser.Parse(input, _ => true);

        Assert.False(result.IsValid);
        Assert.Contains(expectedError, result.Errors);
    }

    [Fact]
    public void RouteParserReportsUnknownIdsWithoutDeletingThem()
    {
        var result = PinnedFarmingRouteParser.Parse("2, 99, 3, 99", id => id is 2 or 3);

        Assert.False(result.IsValid);
        Assert.Equal([2u, 99u, 3u], result.SectorIds);
        Assert.Contains("Unknown sector IDs: 99.", result.Errors);
    }

    [Fact]
    public void RouteParserRejectsEmptyInputWithClearPinGuidance()
    {
        var result = PinnedFarmingRouteParser.Parse("  ,  ", _ => true);

        Assert.False(result.IsValid);
        Assert.Contains("Clear pin", result.ErrorMessage);
    }

    [Fact]
    public void CapturedRoleDraftSerializesAndRoundTrips()
    {
        var preferences = new FcPreferences
        {
            TargetRankOverride = 120,
            FuelStockMode = FuelStockMode.Character,
            FuelHolderCharacterId = 123,
            ManualCeruleumTanks = 450,
            CeruleumReserve = 90,
            Submarines = new Dictionary<long, SubmarinePreferences>
            {
                [10] = new()
                {
                    Assignment = SubmarineAssignment.Farming,
                    PinnedFarmingRoute = [8, 3, 5],
                    CollectionDelayMinutes = 45,
                },
            },
        };
        var draft = FcSetupDraft.Capture(preferences, [10, 20]);

        var json = JsonSerializer.Serialize(draft);
        var restored = JsonSerializer.Deserialize<FcSetupDraft>(json);

        Assert.NotNull(restored);
        Assert.Equal(120, restored.TargetRankOverride);
        Assert.Equal(FuelStockMode.Character, restored.FuelStockMode);
        Assert.Equal(123UL, restored.FuelHolderCharacterId);
        Assert.Equal(450, restored.ManualCeruleumTanks);
        Assert.Equal(90, restored.CeruleumReserve);
        Assert.Equal(SubmarineAssignment.Farming, restored.Submarines[10].Assignment);
        Assert.Equal([8u, 3u, 5u], restored.Submarines[10].PinnedFarmingRoute);
        Assert.Equal(45, restored.Submarines[10].CollectionDelayMinutes);
        Assert.Equal(SubmarineAssignment.Auto, restored.Submarines[20].Assignment);
        Assert.Null(restored.Submarines[20].PinnedFarmingRoute);
    }

    [Fact]
    public void ApplySavesAssignmentsAndPinsWithoutGeneratingAutomaticPreferenceClutter()
    {
        var preferences = new FcPreferences();
        var draft = FcSetupDraft.Capture(preferences, [10, 20])
            .WithSubmarine(10, new SubmarineSetupDraft(SubmarineAssignment.Leveling, [4, 2]))
            .WithSubmarine(20, SubmarineSetupDraft.Automatic);

        var result = draft.ApplyTo(preferences);

        Assert.True(result.AssignmentChanged);
        Assert.True(result.PinnedRouteChanged);
        Assert.True(result.EtaRefreshRequired);
        var saved = Assert.Single(preferences.Submarines);
        Assert.Equal(10, saved.Key);
        Assert.Equal(SubmarineAssignment.Leveling, saved.Value.Assignment);
        Assert.Equal([4u, 2u], saved.Value.PinnedFarmingRoute);
    }

    [Fact]
    public void RevertedDraftAppliesNoChanges()
    {
        var preferences = new FcPreferences
        {
            Submarines = new Dictionary<long, SubmarinePreferences>
            {
                [10] = new()
                {
                    Assignment = SubmarineAssignment.Farming,
                    PinnedFarmingRoute = [4, 2],
                },
            },
        };
        var original = FcSetupDraft.Capture(preferences, [10]);
        var edited = original.WithSubmarine(10, new SubmarineSetupDraft(SubmarineAssignment.Paused, [7]));

        var reverted = FcSetupDraft.Capture(preferences, edited.Submarines.Keys);
        var result = reverted.ApplyTo(preferences);

        Assert.False(result.FcSettingsChanged);
        Assert.False(result.FuelSettingsChanged);
        Assert.False(result.AssignmentChanged);
        Assert.False(result.PinnedRouteChanged);
        Assert.False(result.EtaRefreshRequired);
        Assert.Equal(SubmarineAssignment.Farming, preferences.Submarines[10].Assignment);
        Assert.Equal([4u, 2u], preferences.Submarines[10].PinnedFarmingRoute);
    }

    [Fact]
    public void ComparingReportsEditsWithoutSavingAndUndoingThemByHandLeavesNothing()
    {
        var preferences = new FcPreferences
        {
            TargetRankOverride = 100,
            CeruleumReserve = 50,
            Submarines = new Dictionary<long, SubmarinePreferences>
            {
                [10] = new() { Assignment = SubmarineAssignment.Farming, PinnedFarmingRoute = [4, 2], CollectionDelayMinutes = 30 },
            },
        };
        var original = FcSetupDraft.Capture(preferences, [10, 20]);
        var farmer = original.Submarines[10];
        Assert.False(original.CompareTo(preferences).Any);

        Assert.True((original with { TargetRankOverride = 101 }).CompareTo(preferences).FcSettingsChanged);
        Assert.True((original with { StrategyOverride = FcStrategyPreset.SlotsFirstThenImmediateExp }).CompareTo(preferences).FcSettingsChanged);
        Assert.True((original with { CeruleumReserve = null }).CompareTo(preferences).FuelSettingsChanged);
        Assert.True(original.WithSubmarine(20, SubmarineSetupDraft.Automatic with { Assignment = SubmarineAssignment.Paused }).CompareTo(preferences).AssignmentChanged);
        Assert.True(original.WithSubmarine(10, farmer.WithPinnedFarmingRoute([2, 4])).CompareTo(preferences).PinnedRouteChanged);
        Assert.True(original.WithSubmarine(10, farmer with { CollectionDelayMinutes = null }).CompareTo(preferences).FuelSettingsChanged);
        Assert.Equal(100, preferences.TargetRankOverride);
        Assert.Equal([4u, 2u], preferences.Submarines[10].PinnedFarmingRoute);
        Assert.Single(preferences.Submarines);

        var undone = original.WithSubmarine(10, farmer.WithPinnedFarmingRoute(null)).WithSubmarine(10, farmer.WithPinnedFarmingRoute([4, 2]));
        Assert.False(undone.CompareTo(preferences).Any);
    }

    [Fact]
    public void FuelChangesStayInDraftAndSaveWithoutEtaRefresh()
    {
        var preferences = new FcPreferences
        {
            FuelStockMode = FuelStockMode.Automatic,
            FuelHolderCharacterId = 10,
            ManualCeruleumTanks = 2_400,
            CeruleumReserve = null,
        };
        var captured = FcSetupDraft.Capture(preferences, []);
        var edited = captured with
        {
            FuelStockMode = FuelStockMode.Manual,
            FuelHolderCharacterId = 20,
            ManualCeruleumTanks = 1_800,
            CeruleumReserve = 500,
        };

        Assert.Equal(FuelStockMode.Automatic, preferences.FuelStockMode);
        Assert.Null(preferences.CeruleumReserve);

        var result = edited.ApplyTo(preferences);

        Assert.True(result.FuelSettingsChanged);
        Assert.False(result.FcSettingsChanged);
        Assert.False(result.AssignmentChanged);
        Assert.False(result.EtaRefreshRequired);
        Assert.Equal(FuelStockMode.Manual, preferences.FuelStockMode);
        Assert.Equal(20UL, preferences.FuelHolderCharacterId);
        Assert.Equal(1_800, preferences.ManualCeruleumTanks);
        Assert.Equal(500, preferences.CeruleumReserve);
    }

    [Fact]
    public void RevertRestoresFuelDraftIncludingInactiveManualValue()
    {
        var preferences = new FcPreferences
        {
            FuelStockMode = FuelStockMode.Character,
            FuelHolderCharacterId = 10,
            ManualCeruleumTanks = 2_400,
            CeruleumReserve = null,
        };
        var edited = FcSetupDraft.Capture(preferences, []) with
        {
            FuelStockMode = FuelStockMode.Manual,
            ManualCeruleumTanks = 1,
            CeruleumReserve = 500,
        };

        var reverted = FcSetupDraft.Capture(preferences, edited.Submarines.Keys);

        Assert.Equal(FuelStockMode.Character, reverted.FuelStockMode);
        Assert.Equal(10UL, reverted.FuelHolderCharacterId);
        Assert.Equal(2_400, reverted.ManualCeruleumTanks);
        Assert.Null(reverted.CeruleumReserve);
    }

    [Fact]
    public void FarmingDelayPreviewSaveAndResetRespectGlobalDelayAndLeaveLevelingAlone()
    {
        var saved = new FcPreferences();
        var fc = Fc(1, Sub(1, 10), Sub(2, 10));
        var catalog = new ProjectionCatalog();
        var settings = Settings;
        var captured = FcSetupDraft.Capture(saved, [1, 2]);
        var draft = captured.WithSubmarine(1, captured.Submarines[1] with { CollectionDelayMinutes = 240 });
        var preview = new FcPreferences
        {
            Submarines = draft.Submarines.ToDictionary(pair => pair.Key, pair => pair.Value.ToPreferences()),
        };

        TimeSpan[] Cycles(FcPreferences prefs)
        {
            var routes = FarmingRoutePlanResolver.Resolve(fc, prefs, settings.TargetRank, catalog, catalog);
            return FarmingCyclePlanBuilder.Build(fc, routes, prefs, settings, Now)
                .Select(plan => plan.FullCycleDuration).ToArray();
        }

        decimal? Daily(FcPreferences prefs) => Calculate([fc], new Dictionary<string, FcPreferences> { ["01"] = prefs })
            .FreeCompanies.Single().Totals.GilPerDay;

        var globalCycle = TimeSpan.FromHours(48);
        Assert.Equal([globalCycle, globalCycle], Cycles(saved));
        Assert.Equal([TimeSpan.FromHours(50), globalCycle], Cycles(preview));
        Assert.Equal(100_000m, Daily(saved));
        Assert.Equal(98_000m, Daily(preview));
        Assert.Null(FcSetupDraft.Capture(saved, [1, 2]).Submarines[1].CollectionDelayMinutes);

        var changed = draft.ApplyTo(saved);
        Assert.True(changed.FuelSettingsChanged);
        Assert.False(changed.EtaRefreshRequired);
        Assert.Null(FcSimulationOverride.FromPreferences(saved));
        Assert.Equal(Cycles(preview), Cycles(saved));
        Assert.Equal(Daily(preview), Daily(saved));
        Assert.Equal(120, settings.CollectionDelayMinutes);

        var restored = FcSetupDraft.Capture(saved, [1, 2]);
        Assert.Equal(240, restored.Submarines[1].CollectionDelayMinutes);
        var reset = restored.WithSubmarine(1, restored.Submarines[1] with { CollectionDelayMinutes = null });
        Assert.False(reset.ApplyTo(saved).EtaRefreshRequired);
        Assert.Empty(saved.Submarines);
        Assert.Equal([globalCycle, globalCycle], Cycles(saved));
        Assert.Equal(100_000m, Daily(saved));
    }

    [Fact]
    public void DelayCanBeZeroAndSurvivesAssignmentAndPinEditsUntilExplicitlyReset()
    {
        var prefs = new FcPreferences();
        var initial = FcSetupDraft.Capture(prefs, [1]).WithSubmarine(1,
            new SubmarineSetupDraft(SubmarineAssignment.Auto, null, -5));
        initial.ApplyTo(prefs);
        Assert.Equal(0, prefs.Submarines[1].CollectionDelayMinutes);

        var saved = FcSetupDraft.Capture(prefs, [1]);
        var paused = saved.Submarines[1].WithPinnedFarmingRoute([2, 1]) with { Assignment = SubmarineAssignment.Paused };
        saved.WithSubmarine(1, paused).ApplyTo(prefs);
        Assert.Equal(0, prefs.Submarines[1].CollectionDelayMinutes);

        var reset = FcSetupDraft.Capture(prefs, [1]).WithSubmarine(1, paused with { CollectionDelayMinutes = null });
        Assert.False(reset.ApplyTo(prefs).EtaRefreshRequired);
        Assert.Null(prefs.Submarines[1].CollectionDelayMinutes);
        Assert.Equal([2u, 1u], prefs.Submarines[1].PinnedFarmingRoute);
        Assert.Equal(SubmarineAssignment.Paused, prefs.Submarines[1].Assignment);
    }

    [Fact]
    public void PinnedRouteOnlySaveDoesNotRequireEtaRefresh()
    {
        var preferences = new FcPreferences
        {
            Submarines = new Dictionary<long, SubmarinePreferences>
            {
                [10] = new()
                {
                    Assignment = SubmarineAssignment.Farming,
                    PinnedFarmingRoute = [4, 2],
                },
            },
        };
        var draft = FcSetupDraft.Capture(preferences, [10])
            .WithSubmarine(10, new SubmarineSetupDraft(SubmarineAssignment.Farming, [7, 8]));

        var result = draft.ApplyTo(preferences);

        Assert.False(result.FcSettingsChanged);
        Assert.False(result.AssignmentChanged);
        Assert.True(result.PinnedRouteChanged);
        Assert.False(result.EtaRefreshRequired);
    }

    [Fact]
    public void SimulationRequestIncludesAssignmentOnlyOverridesAndHiddenFleetIds()
    {
        var config = new Configuration { Settings = Planner.EtaSettings.CreateDefault() };
        config.GetFcPreferences("ab").Hidden = true;
        config.GetFcPreferences("cd").Favorite = true;
        var preferences = config.GetFcPreferences("fc");
        var draft = FcSetupDraft.Capture(preferences, [10])
            .WithSubmarine(10, new SubmarineSetupDraft(SubmarineAssignment.Paused, null));
        draft.ApplyTo(preferences);

        var request = new Planner.PlannerCalculationRequest(config.Settings, config.GetSimulationOverrides())
        {
            HiddenFreeCompanyIds = config.GetHiddenFreeCompanyIds(),
        };

        Assert.Single(request.HiddenFreeCompanyIds);
        Assert.Contains("AB", request.HiddenFreeCompanyIds);
        Assert.Single(request.FreeCompanyOverrides);
        Assert.Equal(SubmarineAssignment.Paused, request.FreeCompanyOverrides["FC"].SubmarineAssignments[10]);
    }

    [Fact]
    public void ApplyPreservesSavedPreferencesOutsideTheDisplayedFleet()
    {
        var preferences = new FcPreferences
        {
            Submarines = new Dictionary<long, SubmarinePreferences>
            {
                [99] = new()
                {
                    Assignment = SubmarineAssignment.Farming,
                    PinnedFarmingRoute = [7, 8],
                },
            },
        };
        var displayedFleetDraft = FcSetupDraft.Capture(preferences, [10]);

        displayedFleetDraft.ApplyTo(preferences);

        var preserved = Assert.Single(preferences.Submarines);
        Assert.Equal(99, preserved.Key);
        Assert.Equal(SubmarineAssignment.Farming, preserved.Value.Assignment);
        Assert.Equal([7u, 8u], preserved.Value.PinnedFarmingRoute);
    }
}
