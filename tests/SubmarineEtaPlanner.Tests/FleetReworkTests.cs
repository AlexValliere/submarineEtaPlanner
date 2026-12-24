using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class FleetReworkTests
{
    [Theory]
    [InlineData(FcStrategyPreset.Recommended, EtaModel.PracticalLeveling, RouteGoal.UnlockLevelingRoutesThenLevel, true)]
    [InlineData(FcStrategyPreset.ImmediateExpOnly, EtaModel.ExactRouteSearch, RouteGoal.FastestLevelingOnly, false)]
    [InlineData(FcStrategyPreset.SlotsFirstThenImmediateExp, EtaModel.ExactRouteSearch, RouteGoal.UnlockSubSlotsThenLevel, true)]
    [InlineData(FcStrategyPreset.UnlockEverythingThenLevel, EtaModel.ExactRouteSearch, RouteGoal.UnlockEverythingThenLevel, true)]
    public void EffectiveSettingsApplyEveryStrategyPreset(
        FcStrategyPreset preset,
        EtaModel expectedModel,
        RouteGoal expectedGoal,
        bool expectedSlotPriority)
    {
        var global = EtaSettings.CreateDefault() with { TargetRank = 90 };

        var effective = EffectiveEtaSettingsResolver.Resolve(
            global,
            new FcSimulationOverride(999, preset),
            maximumRank: 120);

        Assert.Equal(120, effective.TargetRank);
        Assert.Equal(expectedModel, effective.EtaModel);
        Assert.Equal(expectedGoal, effective.RouteGoal);
        Assert.Equal(expectedSlotPriority, effective.PrioritizeSubSlots);
        Assert.NotSame(global, effective);
    }

    [Fact]
    public void EffectiveSettingsInheritWithoutMutatingGlobal()
    {
        var global = EtaSettings.CreateDefault() with { TargetRank = 85 };
        var effective = EffectiveEtaSettingsResolver.Resolve(global, null, 120);

        effective.TargetRank = 100;

        Assert.Equal(85, global.TargetRank);
        Assert.Equal(global.RouteGoal, effective.RouteGoal);
    }

    [Theory]
    [InlineData(50, true, true, RecommendedAction.CollectThenWaitForTracker, "Ready")]
    [InlineData(50, false, false, RecommendedAction.SendLevelingRouteNow, "Send")]
    [InlineData(50, false, true, RecommendedAction.SendLevelingRouteAfterCollection, "Underway")]
    [InlineData(100, true, true, RecommendedAction.CollectAndResendFarmingRouteNow, "Ready")]
    [InlineData(100, false, true, RecommendedAction.ResendFarmingRouteAfterCollection, "Underway")]
    public void ActionProjectionUsesRankAndVoyageState(
        int rank,
        bool returned,
        bool hasRoute,
        RecommendedAction expectedAction,
        string expectedSlot)
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var route = hasRoute ? new uint[] { 1 } : [];
        var returnAt = returned ? now.AddMinutes(-1) : hasRoute ? now.AddHours(2) : DateTimeOffset.MinValue;
        var fc = CreateFc(rank, returnAt, route, currentKnown: true);
        var projection = FleetPresentationBuilder.Create(fc, CreateResult(fc, 90, now),
            EtaSettings.CreateDefault() with { TargetRank = 90 }, new StubCatalog(), now);

        var submarine = Assert.Single(projection.Submarines);
        Assert.Equal(expectedAction, submarine.Action);
        Assert.Equal(expectedSlot, VisitSlot.Create(fc, submarine, null, now).Kind.ToString());
        Assert.Equal(rank >= 90 ? FleetMode.Farming : FleetMode.Leveling, projection.Mode);
    }

    [Fact]
    public void SyncingVoyageExplainsTrackerDependency()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fc = CreateFc(50, now.AddHours(2), [], currentKnown: false);

        var submarine = Assert.Single(FleetPresentationBuilder.Create(
            fc,
            CreateResult(fc, 90, now),
            EtaSettings.CreateDefault() with { TargetRank = 90 },
            new StubCatalog(),
            now).Submarines);

        Assert.Equal(OperationalState.Syncing, submarine.State);
        Assert.Equal(RecommendedAction.WaitForTracker, submarine.Action);
        Assert.Equal("2h 0m", submarine.CurrentVoyage?.Countdown);
        Assert.Equal(VisitSlotKind.Underway, VisitSlot.Create(fc, submarine, null, now).Kind);
    }

    [Fact]
    public void EachSubmarineHasItsOwnReturnCountdown()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var original = CreateFc(50, now.AddHours(2), [1], currentKnown: true);
        var prototype = original.Submarines[0];
        var fc = original with
        {
            Submarines =
            [
                prototype with { SubmarineId = 1, Name = "Early", ReturnAtUtc = now.AddHours(2) },
                prototype with { SubmarineId = 2, Name = "Late", ReturnAtUtc = now.AddHours(5).AddMinutes(30) },
            ],
        };

        var projection = FleetPresentationBuilder.Create(
            fc,
            CreateResult(fc, 90, now),
            EtaSettings.CreateDefault() with { TargetRank = 90 },
            new StubCatalog(),
            now);

        var labels = projection.Submarines.ToDictionary(
            submarine => submarine.Name,
            submarine => submarine.CurrentVoyage?.Countdown);

        Assert.Equal("2h 0m", labels["Early"]);
        Assert.Equal("5h 30m", labels["Late"]);
    }

    [Fact]
    public void PassiveSubmarineHasNoTargetEtaOrRemainingLevelingVoyages()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fc = CreateFc(50, now.AddHours(2), [1], currentKnown: true);
        var result = CreateResult(fc, 90, now);
        result = result with
        {
            PerSubResults =
            [
                result.PerSubResults[0] with { IncludedInLevelingTarget = false },
            ],
        };

        var submarine = Assert.Single(FleetPresentationBuilder.Create(
            fc,
            result,
            EtaSettings.CreateDefault() with { TargetRank = 90 },
            new StubCatalog(),
            now,
            new Dictionary<long, SubmarineAssignment>
            {
                [1] = SubmarineAssignment.Farming,
            }).Submarines);

        Assert.Null(submarine.TargetEtaAtUtc);
        Assert.Equal(0, submarine.VoyagesRemaining);
    }

    [Fact]
    public void TargetReadySubmarineWithoutKnownRouteRequiresAChoice()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fc = CreateFc(90, DateTimeOffset.MinValue, [], currentKnown: true);

        var submarine = Assert.Single(FleetPresentationBuilder.Create(
            fc,
            CreateResult(fc, 90, now),
            EtaSettings.CreateDefault() with { TargetRank = 90 },
            new StubCatalog(),
            now).Submarines);

        Assert.Equal(RecommendedAction.ChooseFarmingRoute, submarine.Action);
        Assert.Empty(submarine.DisplayedRoute);
        Assert.Equal(VisitSlotKind.ChooseRoute, VisitSlot.Create(fc, submarine, null, now).Kind);
    }

    [Fact]
    public void AnUnavailableForecastLeavesTheNextRankUnknown()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fc = CreateFc(64, DateTimeOffset.MinValue, [], currentKnown: true);
        var submarine = Assert.Single(FleetPresentationBuilder.Create(
            fc, null, EtaSettings.CreateDefault() with { TargetRank = 90 }, new StubCatalog(), now).Submarines);

        Assert.Null(submarine.ProjectedRank);
    }

    [Fact]
    public void ForecastExplanationUsesPlainLanguageInsteadOfPercentileNames()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        var fc = CreateFc(50, DateTimeOffset.MinValue, [], currentKnown: true);
        var projection = FleetPresentationBuilder.Create(
            fc, CreateResult(fc, 90, now), EtaSettings.CreateDefault() with { TargetRank = 90 }, new StubCatalog(), now) with
        {
            CompletionP10AtUtc = now.AddDays(2),
            CompletionP50AtUtc = now.AddDays(4),
            CompletionP90AtUtc = now.AddDays(7),
        };

        var explanation = ForecastExplanation.Of(projection);

        Assert.Contains("middle 80%", explanation);
        Assert.DoesNotContain("P10", explanation);
        Assert.DoesNotContain("P90", explanation);
        Assert.DoesNotContain("build", explanation);
        Assert.Null(ForecastExplanation.ToBuild(projection));
        Assert.StartsWith("The date counts 1 submarine you still have to build. ",
            ForecastExplanation.Of(projection with { NewSubmarines = [new(4, now, now.AddDays(4), 9)] }));
        // Simulations without the new submarines are not in the range.
        Assert.EndsWith("middle 80% of simulated completion dates.", explanation);
        Assert.EndsWith("middle 80% of those that build it.", ForecastExplanation.Of(projection with { NewSubmarines = [new(4, now, null, 9)] }));
        Assert.EndsWith("middle 80% of those that build them.", ForecastExplanation.Of(projection with { NewSubmarines = [new(3, now, null, 9), new(4, now, null, 9)] }));
        Assert.Equal("The date counts 2 submarines you still have to build. 1 planned submarine is left out, because this forecast does not open a slot for it.",
            ForecastExplanation.ToBuild(projection with { NewSubmarines = [new(2, now, null, 9), new(3, now, null, 9)], NewSubmarinesWithoutSlot = 1 }));
        Assert.Equal("The forecast counts 1 submarine you still have to build.",
            ForecastExplanation.ToBuild(projection with { CompletionP50AtUtc = null, NewSubmarines = [new(4, now, null, 9)] }));
        Assert.Equal("2 planned submarines are left out, because this forecast does not open a slot for them.",
            ForecastExplanation.ToBuild(projection with { NewSubmarinesWithoutSlot = 2 }));
    }

    [Fact]
    public void OperationsModeFilterIncludesOnlyRequestedFleetType()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        var levelingFc = CreateFc(50, DateTimeOffset.MinValue, [], currentKnown: true);
        var farmingFc = CreateFc(100, DateTimeOffset.MinValue, [], currentKnown: true);
        var settings = EtaSettings.CreateDefault() with { TargetRank = 90 };
        var catalog = new StubCatalog();
        var leveling = FleetPresentationBuilder.Create(levelingFc, CreateResult(levelingFc, 90, now), settings, catalog, now);
        var farming = FleetPresentationBuilder.Create(farmingFc, CreateResult(farmingFc, 90, now), settings, catalog, now);

        Assert.True(FleetPresentationFiltering.Includes(leveling, null));
        Assert.True(FleetPresentationFiltering.Includes(leveling, FleetMode.Leveling));
        Assert.False(FleetPresentationFiltering.Includes(leveling, FleetMode.Farming));
        Assert.True(FleetPresentationFiltering.Includes(farming, FleetMode.Farming));
    }

    [Fact]
    public void RowsAndFleetSummaryNeverApplyTheOldDateToANewTarget()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fc = CreateFc(80, DateTimeOffset.MinValue, [], currentKnown: true);
        var projection = FleetPresentationBuilder.Create(fc, CreateResult(fc, 90, now),
            EtaSettings.CreateDefault() with { TargetRank = 100 }, new StubCatalog(), now);
        Assert.Null(projection.Result);
        Assert.Null(projection.CompletionP50AtUtc);
        Assert.Null(Assert.Single(projection.Submarines).TargetEtaAtUtc);
        Assert.Equal("No date for rank 100 yet.", LevelingFleet.Create(CompactInterfaceTests.Visit(projection, now: now))?.Summary());
    }

    [Fact]
    public void IdlePausedSubmarineHasNoNextActionOrLevelingDate()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fc = CreateFc(50, DateTimeOffset.MinValue, [], currentKnown: true);
        var projection = FleetPresentationBuilder.Create(fc, CreateResult(fc, 90, now),
            EtaSettings.CreateDefault(), new StubCatalog(), now,
            new Dictionary<long, SubmarineAssignment> { [1] = SubmarineAssignment.Paused });
        Assert.False(Assert.Single(projection.Submarines).NeedsImmediateAction);
        Assert.Null(Assert.Single(projection.Submarines).NextActionAtUtc);
        Assert.Null(Assert.Single(projection.Submarines).TargetEtaAtUtc);
        Assert.Equal(0, Assert.Single(projection.Submarines).VoyagesRemaining);
        Assert.Null(projection.CompletionP50AtUtc);
        Assert.Null(LevelingFleet.Create(CompactInterfaceTests.Visit(projection, now: now)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void PausedVoyageStillAppearsInReturnAndCollectionCounters(int hours)
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fc = CreateFc(50, now.AddHours(hours), [1], currentKnown: true);
        var projection = FleetPresentationBuilder.Create(fc, null, EtaSettings.CreateDefault(),
            new StubCatalog(), now, new Dictionary<long, SubmarineAssignment> { [1] = SubmarineAssignment.Paused });
        var sub = Assert.Single(projection.Submarines);
        Assert.Equal(hours < 0, sub.NeedsImmediateAction);
        var slot = VisitSlot.Create(fc, sub, null, now);
        Assert.Equal(hours < 0 ? VisitSlotKind.Ready : VisitSlotKind.Underway, slot.Kind);
        Assert.False(slot.Resends);
    }

    [Fact]
    public void FleetProjectionUsesCurrentTrackedBuildAndExplainsMissingBuildData()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        var fc = CreateFc(115, now.AddHours(2), [1], currentKnown: true);
        var settings = EtaSettings.CreateDefault() with { TargetRank = 120 };

        var resolved = Assert.Single(FleetPresentationBuilder.Create(
            fc,
            CreateResult(fc, 120, now),
            settings,
            new StubCatalog { BuildCode = "WSCU++" },
            now).Submarines);

        Assert.Equal("WSCU++", resolved.CurrentBuild.Code);
        Assert.Null(resolved.CurrentBuild.UnavailableReason);

        var incompleteFc = fc with
        {
            Submarines = [fc.Submarines[0] with { BuildParts = SubmarineBuildParts.Empty }],
        };
        var incomplete = Assert.Single(FleetPresentationBuilder.Create(
            incompleteFc,
            CreateResult(incompleteFc, 120, now),
            settings,
            new StubCatalog(),
            now).Submarines);

        Assert.Equal("—", incomplete.CurrentBuild.Code);
        Assert.NotNull(incomplete.CurrentBuild.UnavailableReason);
    }

    [Fact]
    public void FarmingVoyageProjectsPastTheFcTargetToCatalogMaximum()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var fc = CreateFc(90, now.AddHours(2), [1], currentKnown: true);

        var submarine = Assert.Single(FleetPresentationBuilder.Create(
            fc,
            CreateResult(fc, 90, now),
            EtaSettings.CreateDefault() with { TargetRank = 90 },
            new StubCatalog(),
            now).Submarines);

        Assert.Equal((uint)1_000, submarine.ExpectedExp);
        Assert.Equal(100, submarine.ProjectedRank);
    }

    [Fact]
    public void IncomeExcludesVoyagesWithoutTrackedSalvageAndHonorsWindow()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var fc = CreateFc(90, DateTimeOffset.MinValue, [], currentKnown: true);
        var submarine = fc.Submarines[0] with
        {
            Salvage = new SubmarineSalvageSummary(3, now.AddDays(-40), now.AddDays(-1), [])
            {
                Voyages =
                [
                    new(fc.FcIdKey, 1, now.AddDays(-40), [new SalvageItemTotal(1, "Old", 100, 10)]),
                    new(fc.FcIdKey, 1, now.AddDays(-2), [new SalvageItemTotal(1, "Salvage", 100, 10)]),
                    new(fc.FcIdKey, 1, now.AddDays(-1), []),
                ],
            },
        };
        fc = fc with { Submarines = [submarine] };

        var metrics = IncomeMetricsCalculator.Calculate(fc, now, TimeSpan.FromDays(30));

        Assert.Equal(1_000, metrics.GrossGil);
        Assert.Equal(1, metrics.VoyageCount);
        Assert.Equal(1_000, metrics.GilPerVoyage);
        Assert.Equal(now.AddDays(-2), metrics.FirstReturnAtUtc);
    }

    [Theory]
    [InlineData(null, "Best EXP per hour")]
    [InlineData(UnlockObjectiveKind.SectorUnlock, "To unlock Point 3")]
    [InlineData(UnlockObjectiveKind.ExploreSubmarineSlot, "Toward a submarine slot")]
    [InlineData(UnlockObjectiveKind.MainProgression, "To unlock Point 3")]
    public void VoyagePurposeExplainsWhyRouteWasSelected(UnlockObjectiveKind? kind, string expected)
    {
        var plan = new VoyagePlan(
            1, "Sub", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(1), "TEST", [2], 100,
            10, 11, 0, 0, [], [], TimeSpan.FromHours(1), 100, EtaModel.PracticalLeveling, false)
        {
            UnlockObjective = kind is null ? null : new UnlockObjective(2, 3, kind.Value),
        };

        var stretch = new VoyageStretch([plan], false, []);

        Assert.Equal(expected, stretch.Purpose(point => $"Point {point}"));
        Assert.NotEmpty(stretch.Reason(point => $"Point {point}"));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 3)]
    public void SubmarineSlotTooltipNamesTheSectorToVisit(int required, int target)
    {
        var plan = new VoyagePlan(
            1, "Sub", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(1), "TEST", [(uint)required], 100,
            10, 11, 0, 0, [], [], TimeSpan.FromHours(1), 100, EtaModel.PracticalLeveling, false)
        {
            UnlockObjective = new UnlockObjective((uint)required, (uint)target, UnlockObjectiveKind.ExploreSubmarineSlot),
        };

        var reason = new VoyageStretch([plan], false, []).Reason(point => $"Point {point}");

        Assert.Contains($"Visit Point {required}", reason);
        Assert.Equal(required != target, reason.Contains($"chance to discover Point {target}", StringComparison.Ordinal));
        Assert.Contains("submarine slot", reason);
    }

    [Fact]
    public void EarlierReturnsMoveToTheTop()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        var original = CreateFc(115, now.AddHours(4), [1], currentKnown: true);
        var fc = original with
        {
            Submarines = new[] { 115, 115, 116, 114 }.Select((rank, index) => original.Submarines[0] with
            {
                SubmarineId = index + 1,
                Rank = rank,
                ReturnAtUtc = now.AddHours(4 - index),
            }).ToArray(),
        };
        var projection = FleetPresentationBuilder.Create(fc, null, EtaSettings.CreateDefault(), new StubCatalog(), now);

        Assert.Equal([4L, 3L, 2L, 1L], projection.Submarines.Select(sub => sub.SubmarineId));
    }

    [Fact]
    public void IncomeMetricsIncludeCurrentRankAndTrackedBuild()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        var fc = CreateFc(115, DateTimeOffset.MinValue, [], currentKnown: true);

        var metric = IncomeMetricsCalculator.Calculate(
            fc,
            now,
            period: null,
            catalog: new StubCatalog { BuildCode = "WSCC" });

        var submarine = Assert.Single(metric.Submarines);
        Assert.Equal(115, submarine.Rank);
        Assert.Equal("WSCC", submarine.CurrentBuild.Code);
        Assert.Null(submarine.CurrentBuild.UnavailableReason);
    }

    [Fact]
    public void IncomeMetricsMarkMissingTrackedBuildAsUnavailable()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        var original = CreateFc(115, DateTimeOffset.MinValue, [], currentKnown: true);
        var fc = original with
        {
            Submarines = [original.Submarines[0] with { BuildParts = SubmarineBuildParts.Empty }],
        };

        var metric = IncomeMetricsCalculator.Calculate(fc, now, period: null, catalog: new StubCatalog());
        var submarine = Assert.Single(metric.Submarines);

        Assert.Equal("—", submarine.CurrentBuild.Code);
        Assert.NotNull(submarine.CurrentBuild.UnavailableReason);
    }

    [Fact]
    public void RoleFilterUsesEffectivePerFcTarget()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        var fc = CreateFc(100, now.AddHours(2), [1], currentKnown: true);
        var catalog = new StubCatalog { SupportedMaximumRank = 150 };
        var globalReady = FleetPresentationBuilder.Create(
            fc,
            CreateResult(fc, 90, now),
            EtaSettings.CreateDefault() with { TargetRank = 90 },
            catalog,
            now);
        var overriddenLeveling = FleetPresentationBuilder.Create(
            fc,
            CreateResult(fc, 110, now),
            EtaSettings.CreateDefault() with { TargetRank = 110 },
            catalog,
            now);

        Assert.Equal(FleetMode.Farming, globalReady.Mode);
        Assert.True(FleetPresentationFiltering.Includes(globalReady, FleetMode.Farming));
        Assert.Equal(FleetMode.Leveling, overriddenLeveling.Mode);
        Assert.True(FleetPresentationFiltering.Includes(overriddenLeveling, FleetMode.Leveling));
    }

    [Fact]
    public void IncomeSummaryUsesOnlyProvidedFilteredFcs()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        IncomeFcMetrics Metrics(string id, long gil, int voyages, int firstReturnDaysAgo) => new(
            id,
            id,
            gil,
            voyages,
            gil / (double)voyages,
            firstReturnDaysAgo,
            gil / (double)firstReturnDaysAgo,
            now.AddDays(-firstReturnDaysAgo),
            now,
            []);
        var farming = Metrics("farming", 10_000, 4, 10);
        var leveling = Metrics("leveling", 90_000, 6, 20);

        var farmingSummary = IncomeMetricsCalculator.Summarize([farming], now, TimeSpan.FromDays(30));
        var allSummary = IncomeMetricsCalculator.Summarize([farming, leveling], now, TimeSpan.FromDays(30));

        Assert.Equal(10_000, farmingSummary.GrossGil);
        Assert.Equal(4, farmingSummary.VoyageCount);
        Assert.Equal(1, farmingSummary.FcCount);
        Assert.Equal(1_000, farmingSummary.RecordedAverageGilPerDay);
        Assert.Equal(2_500, farmingSummary.GilPerVoyage);
        Assert.Equal(100_000, allSummary.GrossGil);
        Assert.Equal(2, allSummary.FcCount);
    }

    [Fact]
    public void IncomeSummaryHandlesEmptyFilter()
    {
        var summary = IncomeMetricsCalculator.Summarize([], DateTimeOffset.UnixEpoch, TimeSpan.FromDays(30));

        Assert.Equal(0, summary.GrossGil);
        Assert.Equal(0, summary.VoyageCount);
        Assert.Equal(0, summary.FcCount);
        Assert.Equal(0, summary.CoveredDays);
    }

    [Fact]
    public void IncomeOrderingKeepsFavoritesFirstWithinFilteredMetrics()
    {
        IncomeFcMetrics Metrics(string id, long gil) => new(
            id, id, gil, 1, gil, 1, gil, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, []);
        var favoriteLow = Metrics("Favorite", 1);
        var regularHigh = Metrics("Regular", 10_000);

        var ordered = IncomeMetricsOrdering.Order(
            [regularHigh, favoriteLow],
            IncomeSort.GrossGil,
            metric => metric.FcIdKey == "Favorite");

        Assert.Equal(["Favorite", "Regular"], ordered.Select(metric => metric.FcIdKey).ToArray());
    }

    [Fact]
    public void IncomeOneYearWindowIncludesExactBoundaryAndExcludesVoyagesWithoutTrackedSalvage()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(500);
        var fc = CreateFc(100, DateTimeOffset.MinValue, [], currentKnown: true);
        var submarine = fc.Submarines[0] with
        {
            Salvage = new SubmarineSalvageSummary(3, now.AddDays(-366), now.AddDays(-1), [])
            {
                Voyages =
                [
                    new(fc.FcIdKey, 1, now.AddDays(-366), [new SalvageItemTotal(1, "Outside", 100, 10)]),
                    new(fc.FcIdKey, 1, now.AddDays(-365), [new SalvageItemTotal(1, "Boundary", 100, 10)]),
                    new(fc.FcIdKey, 1, now.AddDays(-1), []),
                ],
            },
        };
        fc = fc with { Submarines = [submarine] };

        var metrics = IncomeMetricsCalculator.Calculate(fc, now, TimeSpan.FromDays(365));

        Assert.Equal(1_000, metrics.GrossGil);
        Assert.Equal(1, metrics.VoyageCount);
        Assert.Equal(now.AddDays(-365), metrics.FirstReturnAtUtc);
    }

    private static FcState CreateFc(int rank, DateTimeOffset returnAt, IReadOnlyList<uint> route, bool currentKnown)
    {
        byte[] id = [1];
        return new FcState(
            id,
            "TEST",
            "World",
            new HashSet<uint> { 1 },
            new HashSet<uint> { 1 },
            [new SubmarineState(id, 1, "Sub", rank, 0, 100, new SubmarineBuildParts(1, 1, 1, 1), returnAt, route, currentKnown, [])]);
    }

    private static EtaResult CreateResult(FcState fc, int target, DateTimeOffset now)
    {
        var submarine = fc.Submarines[0];
        var plan = new VoyagePlan(
            submarine.SubmarineId, submarine.Name, now, now.AddHours(1), "TEST", [1], 1_000,
            submarine.Rank, Math.Min(100, submarine.Rank + 10), 0, 0, [], [], TimeSpan.FromHours(1), 1_000,
            EtaModel.PracticalLeveling, false);
        var perSub = new PerSubEtaResult(
            submarine.SubmarineId, submarine.Name, submarine.Rank, Math.Max(target, submarine.Rank), now.AddHours(1),
            TimeSpan.FromHours(1), 1, "TEST", [1], [plan], [], [], CalculationStatus.Complete, null)
        {
            NextRouteOutcomes = [new RouteOutcome([1], 1, [])],
        };
        return new EtaResult(fc.FcId, fc.DisplayName, now, target, SimulationMode.Fleet, [perSub], now.AddHours(1), 1, [plan], [], [], CalculationStatus.Complete, null);
    }

    private sealed class StubCatalog : ISubmarineCatalog
    {
        public int SupportedMaximumRank { get; init; } = 100;
        public string BuildCode { get; init; } = "TEST";
        public int MaximumRank => SupportedMaximumRank;
        public IReadOnlyList<UnlockRule> UnlockRules => [];
        public SubmarineBuild ResolveBuild(string buildCode, int rank) => new(buildCode, rank, 0, 0, 0, 999, 100);
        public SubmarineBuild? ResolveBuild(SubmarineBuildParts buildParts, int rank) => buildParts == SubmarineBuildParts.Empty ? null : ResolveBuild(BuildCode, rank);
        public RouteSearchResult FindBestRoute(RouteSearchRequest request) => new(null, 0, false);
        public uint CalculateExp(IReadOnlyList<uint> route, SubmarineBuild build, ExpMode expMode) => 1_000;
        public TimeSpan CalculateDuration(IReadOnlyList<uint> route, SubmarineBuild build) => TimeSpan.FromHours(1);
        public (int Rank, uint CurrentExp, uint NextLevelExp) ApplyExp(int rank, uint currentExp, uint gainedExp, int targetRank)
            => (Math.Min(targetRank, rank + 10), 0, 100);
        public string PointName(uint point) => point.ToString();
        public int GetPointRequiredRank(uint point) => 1;
    }
}
