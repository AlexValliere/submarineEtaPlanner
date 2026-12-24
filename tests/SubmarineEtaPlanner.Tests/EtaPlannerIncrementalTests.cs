using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.TrackerData;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class EtaPlannerIncrementalTests
{
    [Fact]
    public void SavingAnOverrideImmediatelyHidesOnlyIncompatibleEstimatesEvenIfRefreshIsCancelled()
    {
        var now = DateTimeOffset.UnixEpoch;
        var reader = new MutableStateReader([CreateFc(1, 80, now.AddDays(1)), CreateFc(2, 80, now.AddDays(1))]);
        var service = new EtaPlannerService(reader, new RecordingSimulator());
        var settings = Settings() with { TargetRank = 90 };
        var initial = service.Calculate(settings, now);
        var updated = new PlannerCalculationRequest(settings,
            new Dictionary<string, FcSimulationOverride> { ["01"] = new(TargetRank: 100) });

        var filtered = ForecastSnapshotPolicy.ForSettings(initial, updated, 149);

        Assert.False(filtered.IsComplete);
        Assert.Equal("02", Convert.ToHexString(Assert.Single(filtered.Results).FcId));
        Assert.Equal(FcCalculationStatus.Partial, Progress(filtered, "01").Status);
        Assert.Equal(FcCalculationStatus.Complete, Progress(filtered, "02").Status);
        Assert.Equal(2, filtered.FreeCompanies.Count);
        Assert.Same(initial, ForecastSnapshotPolicy.ForSettings(initial,
            PlannerCalculationRequest.FromGlobalSettings(settings), 149));
    }

    [Theory]
    [InlineData("target")]
    [InlineData("data")]
    [InlineData("role")]
    [InlineData("strategy")]
    [InlineData("hidden")]
    public void OldEstimatesNeverCrossChangedInputsDuringProgressOrPartialResults(string change)
    {
        var now = DateTimeOffset.UnixEpoch;
        var reader = new MutableStateReader([CreateFc(1, 80, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings() with { TargetRank = 90 };
        var initial = service.Calculate(settings, now);
        var request = PlannerCalculationRequest.FromGlobalSettings(settings);
        if (change == "target") settings.TargetRank = 100;
        if (change == "data") reader.FreeCompanies = [CreateFc(1, 81, now.AddDays(1))];
        if (change == "hidden") request = request with { HiddenFreeCompanyIds = new HashSet<string> { "01" } };
        if (change is "role" or "strategy")
            request = new PlannerCalculationRequest(settings, new Dictionary<string, FcSimulationOverride>
            {
                ["01"] = change == "role"
                    ? new() { SubmarineAssignments = new Dictionary<long, SubmarineAssignment> { [1] = SubmarineAssignment.Paused } }
                    : new(Strategy: FcStrategyPreset.ImmediateExpOnly),
            });
        simulator.ReturnPartial = true;
        var updates = new List<EtaPlannerSnapshot>();
        service.Calculate(request, now.AddHours(1), CancellationToken.None, updates.Add);

        Assert.All(updates, update =>
        {
            var merged = ForecastSnapshotPolicy.Merge(update, initial, TimeoutResultBehavior.KeepLastComplete);
            Assert.Equal(update.Results, merged.Results);
        });
    }

    [Fact]
    public void CompatibleCompleteEstimateCanBeKeptWithoutReplacingProgressOrNewerSuccess()
    {
        var now = DateTimeOffset.UnixEpoch;
        var reader = new MutableStateReader([CreateFc(1, 80, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var initial = service.Calculate(Settings(), now);
        simulator.ReturnPartial = true;
        var updates = new List<EtaPlannerSnapshot>();
        var partial = service.Calculate(Settings(), now.AddMinutes(1), CancellationToken.None, updates.Add);
        var kept = ForecastSnapshotPolicy.Merge(partial, initial, TimeoutResultBehavior.KeepLastComplete);
        Assert.Same(initial.Results[0], Assert.Single(kept.Results));
        Assert.Same(initial.Results[0], Assert.Single(ForecastSnapshotPolicy.Merge(
            updates[0], initial, TimeoutResultBehavior.KeepLastComplete).Results));
        Assert.Equal(FcCalculationStatus.Partial, Assert.Single(kept.FcProgress).Status);
        Assert.False(kept.IsComplete);
        Assert.Same(partial.Results[0], Assert.Single(ForecastSnapshotPolicy.Merge(
            partial, initial, TimeoutResultBehavior.ShowPartial).Results));
        simulator.ReturnPartial = false;
        var newer = service.Calculate(Settings(), now.AddMinutes(2));
        Assert.Same(newer.Results[0], Assert.Single(ForecastSnapshotPolicy.Merge(
            newer, initial, TimeoutResultBehavior.KeepLastComplete).Results));
    }

    [Fact]
    public void TimedOutRefreshLabelsTheOriginalForecastAndKeepsItsTimestamp()
    {
        var now = DateTimeOffset.UnixEpoch;
        var reader = new MutableStateReader([CreateFc(1, 80, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var initial = service.Calculate(Settings(), now);
        simulator.ReturnPartial = true;
        simulator.TimedOut = true;
        var timeout = service.Calculate(Settings(), now.AddHours(1));
        var kept = ForecastSnapshotPolicy.Merge(timeout, initial, TimeoutResultBehavior.KeepLastComplete);
        var progress = Assert.Single(kept.FcProgress);
        var result = Assert.Single(kept.Results);
        var notice = ForecastNotice.Create(progress, result, readFailed: false);

        Assert.Equal(FcCalculationStatus.TimedOut, progress.Status);
        Assert.Same(initial.Results[0], result);
        Assert.NotNull(notice);
        Assert.Equal("Timed out", notice.Label);
        Assert.Contains("last complete forecast", notice.Detail);
        Assert.Contains(PlannerTime.Stamp(now), notice.Detail);
        var partial = ForecastSnapshotPolicy.Merge(timeout, initial, TimeoutResultBehavior.ShowPartial);
        var partialNotice = ForecastNotice.Create(progress, partial.Results[0], readFailed: false);
        Assert.NotNull(partialNotice);
        Assert.DoesNotContain("last complete forecast", partialNotice.Detail);
        Assert.Null(ForecastNotice.Create(initial.FcProgress[0], result, readFailed: false));
        Assert.Equal("Previous", ForecastNotice.Create(initial.FcProgress[0], result, readFailed: true)?.Label);
    }

    [Fact]
    public void IncrementalRefreshOnlyCalculatesChangedFc()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([
            CreateFc(1, 50, now.AddDays(1)),
            CreateFc(2, 60, now.AddDays(1)),
        ]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var first = service.Calculate(settings, now);
        simulator.Calls.Clear();
        reader.FreeCompanies = [
            CreateFc(1, 50, now.AddDays(1)),
            CreateFc(2, 61, now.AddDays(1)),
        ];

        var refreshed = service.Calculate(
            settings,
            now.AddMinutes(5),
            CancellationToken.None,
            null,
            first,
            ForecastRefreshMode.Incremental);

        Assert.Equal(["02"], simulator.Calls);
        Assert.Equal(1, refreshed.Metrics!.CalculatedFreeCompanies);
        Assert.Equal(1, refreshed.Metrics.ReusedFreeCompanies);
        Assert.Equal(FcCalculationStatus.Reused, Progress(refreshed, "01").Status);
        Assert.Equal(FcCalculationStatus.Complete, Progress(refreshed, "02").Status);
        Assert.Equal(first.Results.Single(result => Convert.ToHexString(result.FcId) == "01").GeneratedAtUtc,
            refreshed.Results.Single(result => Convert.ToHexString(result.FcId) == "01").GeneratedAtUtc);
    }

    [Fact]
    public void FullRefreshAlwaysCalculatesEveryFc()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1)), CreateFc(0xab, 60, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var first = service.Calculate(settings, now);
        simulator.Calls.Clear();

        var refreshed = service.Calculate(
            settings,
            now.AddMinutes(5),
            CancellationToken.None,
            null,
            first,
            ForecastRefreshMode.Full);

        Assert.Equal(2, simulator.Calls.Count);
        Assert.Equal(0, refreshed.Metrics!.ReusedFreeCompanies);
    }

    [Theory]
    [InlineData(SubmarineAssignment.Farming, null, FcCalculationStatus.Reused)]
    [InlineData(SubmarineAssignment.Paused, null, FcCalculationStatus.Reused)]
    [InlineData(SubmarineAssignment.Paused, -1, FcCalculationStatus.Complete)]
    [InlineData(SubmarineAssignment.Paused, 1, FcCalculationStatus.AwaitingTrackerUpdate)]
    public void MixedFleetIgnoresIdleNonLevelersButTracksUncollectedVoyages(
        SubmarineAssignment assignment, int? returnMinutes, FcCalculationStatus expected)
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var fc = CreateFc(1, 50, now.AddDays(1));
        var leveler = fc.Submarines[0];
        var passive = leveler with
        {
            SubmarineId = 2,
            Name = "Passive",
            ReturnAtUtc = returnMinutes is { } minutes ? now.AddMinutes(minutes) : DateTimeOffset.MinValue,
            CurrentRoute = returnMinutes.HasValue ? [1] : [],
            CurrentVoyageKnown = returnMinutes.HasValue,
        };
        var mixed = fc with { Submarines = [leveler, passive], DataFingerprint = default };
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(new MutableStateReader([mixed]), simulator);
        var request = new PlannerCalculationRequest(Settings(), new Dictionary<string, FcSimulationOverride>
        {
            [fc.FcIdKey] = new() { SubmarineAssignments = new Dictionary<long, SubmarineAssignment> { [2] = assignment } },
        });
        var first = service.Calculate(request, now, CancellationToken.None);
        Assert.Equal(1L, Assert.Single(Assert.Single(simulator.Scopes)));
        simulator.Calls.Clear();

        var next = service.Calculate(request, now.AddMinutes(5), CancellationToken.None,
            null, first, ForecastRefreshMode.Incremental);

        Assert.Equal(expected, Assert.Single(next.FcProgress).Status);
        if (expected == FcCalculationStatus.Complete)
        {
            Assert.Equal(fc.FcIdKey, Assert.Single(simulator.Calls));
        }
        else
        {
            Assert.Empty(simulator.Calls);
            Assert.Same(Assert.Single(first.Results), Assert.Single(next.Results));
        }
    }

    [Fact]
    public void UnchangedIdleLevelingFcIsRecalculated()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddHours(-1), [])]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var first = service.Calculate(settings, now);
        simulator.Calls.Clear();

        var refreshed = service.Calculate(
            settings,
            now.AddMinutes(5),
            CancellationToken.None,
            null,
            first,
            ForecastRefreshMode.Incremental);

        Assert.Equal(["01"], simulator.Calls);
        Assert.Equal(FcCalculationStatus.Complete, Assert.Single(refreshed.FcProgress).Status);
    }

    [Fact]
    public void ReturnedVoyageWithUnchangedTrackerDataKeepsPriorForecastAndWaits()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddHours(1), [1])]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var first = service.Calculate(settings, now);
        simulator.Calls.Clear();

        var refreshed = service.Calculate(
            settings,
            now.AddHours(2),
            CancellationToken.None,
            null,
            first,
            ForecastRefreshMode.Incremental);

        Assert.Empty(simulator.Calls);
        var progress = Assert.Single(refreshed.FcProgress);
        Assert.Equal(FcCalculationStatus.AwaitingTrackerUpdate, progress.Status);
        Assert.Contains("Collect returned submarines", progress.Message);
        Assert.Equal(1, refreshed.Metrics!.AwaitingTrackerFreeCompanies);
        Assert.False(refreshed.IsComplete);
        Assert.Equal(first.Results[0], refreshed.Results[0]);

        var repeated = service.Calculate(
            settings,
            now.AddHours(3),
            CancellationToken.None,
            null,
            refreshed,
            ForecastRefreshMode.Incremental);
        Assert.Empty(simulator.Calls);
        Assert.Equal(FcCalculationStatus.AwaitingTrackerUpdate, Assert.Single(repeated.FcProgress).Status);
    }

    [Fact]
    public void MissingRouteCrossingReturnBoundaryWaitsForTrackerUntilCollection()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var fc = CreateFc(1, 50, now, []);
        var missing = fc with { Submarines = [fc.Submarines[0] with { CurrentVoyageKnown = false }] };
        var reader = new MutableStateReader([missing with { DataFingerprint = FcDataFingerprint.Create(missing) }]);
        var service = new EtaPlannerService(reader, new RecordingSimulator());
        var settings = Settings();
        var first = service.Calculate(settings, now.AddTicks(-1));
        var due = service.Calculate(settings, now, CancellationToken.None, null, first, ForecastRefreshMode.Incremental);
        var waiting = Assert.Single(due.FcProgress);
        Assert.Equal(FcCalculationStatus.AwaitingTrackerUpdate, waiting.Status);
        Assert.Contains("Check the workshop", waiting.Message);
        Assert.Same(first.Results[0], due.Results[0]);

        reader.FreeCompanies = [CreateFc(1, 50, DateTimeOffset.MinValue, [])];
        var updated = service.Calculate(settings, now.AddSeconds(1), CancellationToken.None, null, due, ForecastRefreshMode.Incremental);
        Assert.Equal(FcCalculationStatus.Complete, Assert.Single(updated.FcProgress).Status);
    }

    [Fact]
    public void SettingsFingerprintMismatchDisablesReuse()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var first = service.Calculate(settings, now);
        simulator.Calls.Clear();
        settings.UnlockSuccessProbability = 0.5;

        var refreshed = service.Calculate(
            settings,
            now.AddMinutes(5),
            CancellationToken.None,
            null,
            first,
            ForecastRefreshMode.Incremental);

        Assert.Equal(["01"], simulator.Calls);
        Assert.Equal(0, refreshed.Metrics!.ReusedFreeCompanies);
    }

    [Fact]
    public void ChangingOneFcOverrideOnlyRecalculatesThatFc()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1)), CreateFc(2, 60, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator, maximumRank: 120);
        var settings = Settings();
        var initialRequest = PlannerCalculationRequest.FromGlobalSettings(settings);
        var first = service.Calculate(initialRequest, now, CancellationToken.None);
        simulator.Calls.Clear();

        var changedRequest = new PlannerCalculationRequest(
            settings,
            new Dictionary<string, FcSimulationOverride>
            {
                ["02"] = new(TargetRank: 110),
            });
        var refreshed = service.Calculate(
            changedRequest,
            now.AddMinutes(5),
            CancellationToken.None,
            previousSnapshot: first,
            refreshMode: ForecastRefreshMode.Incremental);

        Assert.Equal(["02"], simulator.Calls);
        Assert.Equal(100, refreshed.Results.Single(result => Convert.ToHexString(result.FcId) == "01").TargetRank);
        Assert.Equal(110, refreshed.Results.Single(result => Convert.ToHexString(result.FcId) == "02").TargetRank);
        Assert.Equal(1, refreshed.Metrics!.ReusedFreeCompanies);
    }

    [Fact]
    public void ChangingThePlannedNumberOnlyRecalculatesFcsThatMissSubmarines()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1)), CreateFc(2, 60, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        PlannerCalculationRequest Planned(int first, int second) => PlannerCalculationRequest.FromGlobalSettings(Settings()) with
        {
            PlannedFleetSizes = new Dictionary<string, int> { ["01"] = first, ["02"] = second },
        };
        var before = service.Calculate(Planned(1, 1), now, CancellationToken.None);
        Assert.Equal([0, 0], simulator.NewSubmarines);
        // Fewer than it has is the same as none missing.
        Assert.True(ForecastSnapshotPolicy.Matches(before, Planned(0, 1), 149));
        Assert.False(ForecastSnapshotPolicy.Matches(before, Planned(1, 4), 149));
        // An FC that is not calculated does not ask for it over and over.
        Assert.True(ForecastSnapshotPolicy.Matches(before, Planned(1, 4) with { HiddenFreeCompanyIds = new HashSet<string> { "02" } }, 149));
        Assert.Equal("01", Convert.ToHexString(Assert.Single(ForecastSnapshotPolicy.ForSettings(before, Planned(1, 4), 149).Results).FcId));

        // Changed back before the calculation got to it: the forecast that was hidden still has to come back.
        var hidden = ForecastSnapshotPolicy.ForSettings(before, Planned(1, 4), 149);
        Assert.False(ForecastSnapshotPolicy.Matches(hidden, Planned(1, 1), 149));
        Assert.False(ForecastSnapshotPolicy.Matches(ForecastSnapshotPolicy.ForSettings(hidden, Planned(1, 4), 149), Planned(1, 1), 149));

        simulator.Calls.Clear();
        simulator.NewSubmarines.Clear();
        var after = service.Calculate(Planned(1, 4), now.AddMinutes(5), CancellationToken.None, previousSnapshot: hidden, refreshMode: ForecastRefreshMode.Incremental);
        Assert.Equal(["02"], simulator.Calls);
        Assert.Equal([3], simulator.NewSubmarines);
        Assert.True(ForecastSnapshotPolicy.Matches(after, Planned(1, 4), 149));
    }

    [Fact]
    public void AssignmentChangeInvalidatesPerFcCalculationFingerprint()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var first = service.Calculate(
            PlannerCalculationRequest.FromGlobalSettings(settings),
            now,
            CancellationToken.None);
        simulator.Calls.Clear();
        var changedRequest = new PlannerCalculationRequest(
            settings,
            new Dictionary<string, FcSimulationOverride>
            {
                ["01"] = new()
                {
                    SubmarineAssignments = new Dictionary<long, SubmarineAssignment>
                    {
                        [1] = SubmarineAssignment.Farming,
                    },
                },
            });

        var refreshed = service.Calculate(
            changedRequest,
            now.AddMinutes(5),
            CancellationToken.None,
            previousSnapshot: first,
            refreshMode: ForecastRefreshMode.Incremental);

        Assert.Equal(["01"], simulator.Calls);
        Assert.Equal(0, refreshed.Metrics!.ReusedFreeCompanies);
        Assert.NotEqual(
            first.FcCalculationSettingsFingerprints["01"],
            refreshed.FcCalculationSettingsFingerprints["01"]);
    }

    [Fact]
    public void SimulatorReceivesRoleAwareTargetScope()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var fc = CreateFc(1, 50, now.AddDays(1));
        var prototype = fc.Submarines[0];
        fc = fc with
        {
            Submarines =
            [
                prototype with { SubmarineId = 1, Rank = 50 },
                prototype with { SubmarineId = 2, Rank = 50 },
                prototype with { SubmarineId = 3, Rank = 50 },
                prototype with { SubmarineId = 4, Rank = 50 },
                prototype with { SubmarineId = 5, Rank = 100 },
            ],
        };
        fc = fc with { DataFingerprint = FcDataFingerprint.Create(fc) };
        var reader = new MutableStateReader([fc]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var request = new PlannerCalculationRequest(
            Settings(),
            new Dictionary<string, FcSimulationOverride>
            {
                ["01"] = new()
                {
                    SubmarineAssignments = new Dictionary<long, SubmarineAssignment>
                    {
                        [2] = SubmarineAssignment.Farming,
                        [3] = SubmarineAssignment.Paused,
                        [4] = SubmarineAssignment.Leveling,
                        [5] = SubmarineAssignment.Leveling,
                    },
                },
            });

        service.Calculate(request, now, CancellationToken.None);

        var scope = Assert.Single(simulator.Scopes);
        Assert.Equal([1L, 4L], scope.Order().ToArray());
    }

    [Fact]
    public void PartialResultIsRetriedEvenWhenFcDataIsUnchanged()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1))]);
        var simulator = new RecordingSimulator { ReturnPartial = true };
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var first = service.Calculate(settings, now);
        simulator.Calls.Clear();
        simulator.ReturnPartial = false;

        var refreshed = service.Calculate(
            settings,
            now.AddMinutes(5),
            CancellationToken.None,
            null,
            first,
            ForecastRefreshMode.Incremental);

        Assert.Equal(["01"], simulator.Calls);
        Assert.True(Assert.Single(refreshed.Results).IsComplete);
    }

    [Fact]
    public void IncrementalRefreshAddsAndRemovesFcs()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1)), CreateFc(2, 60, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var first = service.Calculate(settings, now);
        simulator.Calls.Clear();
        reader.FreeCompanies = [CreateFc(2, 60, now.AddDays(1)), CreateFc(3, 70, now.AddDays(1))];

        var refreshed = service.Calculate(
            settings,
            now.AddMinutes(5),
            CancellationToken.None,
            null,
            first,
            ForecastRefreshMode.Incremental);

        Assert.Equal(["03"], simulator.Calls);
        Assert.Equal(["02", "03"], refreshed.FreeCompanies.Select(fc => fc.FcIdKey).Order().ToArray());
        Assert.Equal(["02", "03"], refreshed.Results.Select(result => Convert.ToHexString(result.FcId)).Order().ToArray());
    }

    [Fact]
    public void HiddenFcRemainsTrackedButIsExcludedFromForecastWork()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1)), CreateFc(0xab, 60, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var request = PlannerCalculationRequest.FromGlobalSettings(Settings()) with
        {
            HiddenFreeCompanyIds = new HashSet<string> { "ab" },
        };

        var snapshot = service.Calculate(request, now, CancellationToken.None);

        Assert.Equal(["01"], simulator.Calls);
        Assert.Equal(["01", "AB"], snapshot.FreeCompanies.Select(fc => fc.FcIdKey).Order().ToArray());
        Assert.Equal("01", Convert.ToHexString(Assert.Single(snapshot.Results).FcId));
        Assert.Equal("01", Assert.Single(snapshot.FcProgress).FcIdKey);
        Assert.Equal(["01"], snapshot.FcCalculationSettingsFingerprints.Keys);
        Assert.Equal(1, snapshot.Metrics!.CalculatedFreeCompanies);
        Assert.True(reader.LastHiddenFreeCompanyIds.Contains("AB"));
    }

    [Fact]
    public void HidingAndUnhidingFcUpdatesIncrementalCalculationScope()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1)), CreateFc(2, 60, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var settings = Settings();
        var initial = service.Calculate(settings, now);
        simulator.Calls.Clear();

        var hiddenRequest = PlannerCalculationRequest.FromGlobalSettings(settings) with
        {
            HiddenFreeCompanyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "02" },
        };
        var hidden = service.Calculate(
            hiddenRequest,
            now.AddMinutes(5),
            CancellationToken.None,
            previousSnapshot: initial,
            refreshMode: ForecastRefreshMode.Incremental);

        Assert.Empty(simulator.Calls);
        Assert.Equal("01", Convert.ToHexString(Assert.Single(hidden.Results).FcId));
        Assert.Equal("01", Assert.Single(hidden.FcProgress).FcIdKey);
        Assert.Equal(1, hidden.Metrics!.ReusedFreeCompanies);

        simulator.Calls.Clear();
        var restored = service.Calculate(
            PlannerCalculationRequest.FromGlobalSettings(settings),
            now.AddMinutes(10),
            CancellationToken.None,
            previousSnapshot: hidden,
            refreshMode: ForecastRefreshMode.Incremental);

        Assert.Equal(["02"], simulator.Calls);
        Assert.Equal(["01", "02"], restored.Results.Select(result => Convert.ToHexString(result.FcId)).Order().ToArray());
        Assert.Equal(1, restored.Metrics!.ReusedFreeCompanies);
        Assert.Equal(1, restored.Metrics.CalculatedFreeCompanies);
    }

    [Fact]
    public void AllHiddenFcsProduceACompleteEmptyForecast()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(100);
        var reader = new MutableStateReader([CreateFc(1, 50, now.AddDays(1)), CreateFc(2, 60, now.AddDays(1))]);
        var simulator = new RecordingSimulator();
        var service = new EtaPlannerService(reader, simulator);
        var request = PlannerCalculationRequest.FromGlobalSettings(Settings()) with
        {
            HiddenFreeCompanyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "01", "02" },
        };

        var snapshot = service.Calculate(request, now, CancellationToken.None);

        Assert.True(snapshot.IsComplete);
        Assert.Equal(2, snapshot.FreeCompanies.Count);
        Assert.Empty(snapshot.Results);
        Assert.Empty(snapshot.FcProgress);
        Assert.Empty(snapshot.FcCalculationSettingsFingerprints);
        Assert.Empty(simulator.Calls);
        Assert.Equal(0, snapshot.Metrics!.CalculatedFreeCompanies);
    }

    private static FcCalculationProgress Progress(EtaPlannerSnapshot snapshot, string key)
        => snapshot.FcProgress.Single(progress => progress.FcIdKey == key);

    private static EtaSettings Settings()
        => EtaSettings.CreateDefault() with { TargetRank = 100, CalculationTimeLimitSeconds = 0 };

    private static FcState CreateFc(byte id, int rank, DateTimeOffset returnAt, IReadOnlyList<uint>? route = null)
    {
        var fcId = new[] { id };
        var submarine = new SubmarineState(
            fcId,
            id,
            $"Sub {id}",
            rank,
            0,
            100,
            SubmarineBuildParts.Empty,
            returnAt,
            route ?? [1],
            true,
            []);
        var state = new FcState(fcId, $"FC{id}", "World", new HashSet<uint> { 1 }, new HashSet<uint> { 1 }, [submarine]);
        return state with { DataFingerprint = FcDataFingerprint.Create(state) };
    }

    private sealed class MutableStateReader(IReadOnlyList<FcState> freeCompanies) : ISubmarineTrackerStateReader
    {
        public IReadOnlyList<FcState> FreeCompanies { get; set; } = freeCompanies;

        public IReadOnlySet<string> LastHiddenFreeCompanyIds { get; private set; }
            = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public SubmarineTrackerDataFingerprint GetDataFingerprint(EtaSettings settings)
            => SubmarineTrackerDataFingerprint.Capture("test.db");

        public IReadOnlyList<FcState> Read(
            EtaSettings settings,
            ICollection<string> warnings,
            IReadOnlySet<string>? hiddenFreeCompanyIds = null,
            CancellationToken cancellationToken = default)
        {
            LastHiddenFreeCompanyIds = hiddenFreeCompanyIds ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return FreeCompanies;
        }
    }

    private sealed class RecordingSimulator : IEtaSimulator
    {
        public List<string> Calls { get; } = [];

        public List<IReadOnlySet<long>> Scopes { get; } = [];

        public List<int> NewSubmarines { get; } = [];

        public bool ReturnPartial { get; set; }
        public bool TimedOut { get; set; }

        public EtaResult Simulate(
            FcState fc,
            EtaSettings settings,
            DateTimeOffset now,
            DateTimeOffset? deadlineUtc,
            CancellationToken cancellationToken)
        {
            Calls.Add(fc.FcIdKey);
            var subResults = fc.Submarines.Select(submarine => new PerSubEtaResult(
                submarine.SubmarineId,
                submarine.Name,
                submarine.Rank,
                settings.TargetRank,
                now.AddDays(1),
                TimeSpan.FromDays(1),
                1,
                "SSUW",
                [1],
                [],
                [],
                [],
                CalculationStatus.Complete,
                null)).ToArray();
            return new EtaResult(
                fc.FcId,
                fc.DisplayName,
                now,
                settings.TargetRank,
                settings.SimulationMode,
                subResults,
                now.AddDays(1),
                1,
                [],
                [],
                [],
                ReturnPartial ? CalculationStatus.Partial : CalculationStatus.Complete,
                ReturnPartial ? "Fixture partial result." : null)
            {
                TimedOut = TimedOut,
            };
        }

        public EtaResult Simulate(
            FcState fc,
            EtaSettings settings,
            EtaSimulationScope scope,
            DateTimeOffset now,
            DateTimeOffset? deadlineUtc,
            CancellationToken cancellationToken)
        {
            Scopes.Add(scope.TargetSubmarineIds);
            NewSubmarines.Add(scope.NewSubmarines);
            return Simulate(fc, settings, now, deadlineUtc, cancellationToken);
        }
    }
}
