using MessagePack;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using SubmarineEtaPlanner.TrackerData;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class ForecastStatusFlagsTests
{
    [Fact]
    public void ReturnCheckExcludesTheSnapshotTimeAndIncludesReturnsDueNowEvenWithoutARoute()
    {
        var start = DateTimeOffset.UnixEpoch;
        var now = start.AddHours(1);
        var fc = CreateFc([1], "ALPHA", rank: 50);
        var settings = CreateSettings(targetRank: 90);
        var preferences = new Dictionary<string, FcPreferences>();
        bool Crossed(DateTimeOffset returned, bool routeKnown, params uint[] route)
        {
            var sub = fc.Submarines[0] with { ReturnAtUtc = returned, CurrentVoyageKnown = routeKnown, CurrentRoute = route };
            var snapshot = new EtaPlannerSnapshot(start, [fc with { Submarines = [sub] }], [], [], CalculationStatus.Complete, null);
            return ForecastSnapshotPolicy.HasCrossedVoyageReturnBoundary(snapshot, settings, preferences, 120, now);
        }

        Assert.False(Crossed(start, true, 1));
        Assert.False(Crossed(now.AddTicks(1), true, 1));
        Assert.True(Crossed(now, true, 1));
        Assert.True(Crossed(now, false));
        Assert.False(Crossed(now, true));
        Assert.Empty(preferences);
    }

    [Fact]
    public void ReturnCheckRespectsClampedFleetTargetsVisibilityAndPendingTrackerUpdates()
    {
        var start = DateTimeOffset.UnixEpoch;
        var now = start.AddHours(1);
        var fc = CreateFc([1], "ALPHA", rank: 120);
        var first = fc.Submarines[0] with { CurrentRoute = [1], ReturnAtUtc = now };
        fc = fc with { Submarines = [first, first with { SubmarineId = 2, Rank = 100 }] };
        var snapshot = new EtaPlannerSnapshot(start, [fc], [], [], CalculationStatus.Complete, null);
        var settings = CreateSettings(targetRank: 90);
        var preferences = new Dictionary<string, FcPreferences> { [fc.FcIdKey] = new() };
        bool Crossed(int maximumRank = 120)
            => ForecastSnapshotPolicy.HasCrossedVoyageReturnBoundary(snapshot, settings, preferences, maximumRank, now);

        Assert.False(Crossed());
        preferences[fc.FcIdKey].TargetRankOverride = 999;
        Assert.False(Crossed(maximumRank: 100));
        Assert.True(Crossed());
        preferences[fc.FcIdKey].Hidden = true;
        Assert.False(Crossed());
        preferences[fc.FcIdKey].Hidden = false;
        snapshot = snapshot with { FcProgress = [new(fc.FcIdKey, fc.DisplayName, FcCalculationStatus.AwaitingTrackerUpdate)] };
        Assert.False(Crossed());
    }

    [Fact]
    public void WarningWordingAloneDoesNotMakeSnapshotPartial()
    {
        var service = new EtaPlannerService(
            new StubStateReader([CreateFc([1], "ALPHA", rank: 1)], ["Tracker notice: history is partial and incomplete; sync stopped."]),
            CreateSimulator(),
            dataDiagnostics: new StubDataDiagnostics(["Route data notice mentions incomplete coverage."], complete: true));

        var snapshot = service.Calculate(CreateSettings(targetRank: 1), DateTimeOffset.UnixEpoch);

        Assert.True(snapshot.IsComplete);
        Assert.Null(snapshot.IncompleteReason);
        Assert.Contains("Tracker notice: history is partial and incomplete; sync stopped.", snapshot.Warnings);
    }

    [Fact]
    public void IncompletePlannerDataMakesSnapshotPartialWithItsWarning()
    {
        const string warning = "Bundled submarine route data could not be loaded. Route forecasts are incomplete.";
        var service = new EtaPlannerService(
            new StubStateReader([CreateFc([1], "ALPHA", rank: 1)]),
            CreateSimulator(),
            dataDiagnostics: new StubDataDiagnostics([warning], complete: false));

        var snapshot = service.Calculate(CreateSettings(targetRank: 1), DateTimeOffset.UnixEpoch);

        Assert.False(snapshot.IsComplete);
        Assert.Equal(warning, snapshot.IncompleteReason);
    }

    [Fact]
    public void MissingUnlockDataOnVisibleFcMakesSnapshotPartial()
    {
        var fc = CreateFc([1], "ALPHA", rank: 1) with { UnlockDataKnown = false };
        var service = new EtaPlannerService(new StubStateReader([fc]), CreateSimulator());

        var snapshot = service.Calculate(CreateSettings(targetRank: 1), DateTimeOffset.UnixEpoch);

        Assert.False(snapshot.IsComplete);
        Assert.Equal(SubmarineTrackerStateReader.FormatMissingUnlockDataWarning("ALPHA"), snapshot.IncompleteReason);
    }

    [Fact]
    public void MissingUnlockDataOnHiddenFcDoesNotAffectSnapshot()
    {
        var hidden = CreateFc([2], "HIDDEN", rank: 1) with { UnlockDataKnown = false };
        var service = new EtaPlannerService(
            new StubStateReader([CreateFc([1], "ALPHA", rank: 1), hidden]),
            CreateSimulator());
        var request = new PlannerCalculationRequest(CreateSettings(targetRank: 1), new Dictionary<string, FcSimulationOverride>())
        {
            HiddenFreeCompanyIds = new HashSet<string>([hidden.FcIdKey], StringComparer.OrdinalIgnoreCase),
        };

        var snapshot = service.Calculate(request, DateTimeOffset.UnixEpoch, CancellationToken.None);

        Assert.True(snapshot.IsComplete);
    }

    [Fact]
    public void TimedOutResultFlagMarksFcTimedOutWithoutWarningText()
    {
        var service = new EtaPlannerService(
            new StubStateReader([CreateFc([1], "ALPHA", rank: 1)]),
            new FixedResultSimulator(timedOut: true, warning: "Stopped early."));

        var snapshot = service.Calculate(CreateSettings(targetRank: 2, timeLimitSeconds: 0), DateTimeOffset.UnixEpoch);

        Assert.Equal(FcCalculationStatus.TimedOut, Assert.Single(snapshot.FcProgress).Status);
    }

    [Fact]
    public void TimeLimitWordingWithoutFlagIsReportedAsPartial()
    {
        var service = new EtaPlannerService(
            new StubStateReader([CreateFc([1], "ALPHA", rank: 1)]),
            new FixedResultSimulator(timedOut: false, warning: "Calculation time limit reached; results are partial."));

        var snapshot = service.Calculate(CreateSettings(targetRank: 2, timeLimitSeconds: 0), DateTimeOffset.UnixEpoch);

        Assert.Equal(FcCalculationStatus.Partial, Assert.Single(snapshot.FcProgress).Status);
    }

    [Fact]
    public void MixedTrialsShowConditionalCoverageWithoutOrdinaryReadinessOrRange()
    {
        var (fc, settings, now) = CreateCoverageCase(cap: 1);
        var service = new EtaPlannerService(new StubStateReader([fc]), CreateSimulator());

        var snapshot = service.Calculate(settings, now);
        var result = Assert.Single(snapshot.Results);
        var progress = Assert.Single(snapshot.FcProgress);
        var projection = FleetPresentationBuilder.Create(fc, result, settings, new CompatSubmarineCatalog(), now);

        Assert.False(snapshot.IsComplete);
        Assert.False(result.IsComplete);
        Assert.False(result.TimedOut);
        Assert.Equal(FcCalculationStatus.Partial, progress.Status);
        Assert.Equal(192, result.Coverage?.Attempted);
        Assert.Equal(64, result.ProbabilitySampleCount);
        var stop = Assert.Single(result.Coverage!.Stops);
        Assert.Equal(128, stop.Count);
        Assert.Contains("Forecast Fixture", stop.Reason);
        Assert.Contains("64 of 192", snapshot.IncompleteReason);
        var notice = ForecastNotice.Create(progress, result, readFailed: false);
        Assert.Contains("64 of 192", notice?.Detail);
        Assert.Contains("Conditional", notice?.Detail);
        Assert.Contains("completed simulations only", notice?.Detail);
        Assert.NotNull(result.Coverage.ConditionalRange);
        Assert.Null(result.CompletionForecast);
        Assert.Null(projection.CompletionP50AtUtc);
        Assert.DoesNotContain("Likely", OperationsCompletionPresentation.Create(projection).Label);
        var sub = Assert.Single(result.PerSubResults);
        Assert.Equal(192, sub.Coverage?.Attempted);
        Assert.Equal(64, sub.Coverage?.Completed);
        Assert.False(sub.IsComplete);
        Assert.Null(sub.EtaForecast);
        Assert.Null(Assert.Single(projection.Submarines).TargetEtaAtUtc);
        Assert.NotEmpty(sub.VoyagePreview);
        Assert.True(sub.NextRouteOutcomes.Count >= 2);
    }

    [Fact]
    public void ConvergenceCountsOnlyAttemptedTrialsAndKeepsOrdinaryForecast()
    {
        var (fc, settings, now) = CreateCoverageCase(cap: 2);
        var snapshot = new EtaPlannerService(new StubStateReader([fc]), CreateSimulator()).Calculate(settings, now);
        var result = Assert.Single(snapshot.Results);
        var projection = FleetPresentationBuilder.Create(fc, result, settings, new CompatSubmarineCatalog(), now);

        Assert.True(snapshot.IsComplete);
        Assert.True(result.IsComplete);
        Assert.Equal(64, result.Coverage?.Attempted);
        Assert.Equal(64, result.ProbabilitySampleCount);
        Assert.Empty(result.Coverage!.Stops);
        Assert.Null(result.Coverage.ConditionalRange);
        Assert.NotNull(result.CompletionForecast);
        Assert.NotNull(Assert.Single(result.PerSubResults).EtaForecast);
        Assert.Contains("64 of 64", OperationsCompletionPresentation.Create(projection).Tooltip);
        Assert.Null(snapshot.IncompleteReason);
    }

    [Fact]
    public void NoSuccessesReportTheActualAttemptCountAndGroupTheStopReason()
    {
        var (fc, settings, now) = CreateCoverageCase(cap: 1);
        settings.TargetRank = 50;
        var snapshot = new EtaPlannerService(new StubStateReader([fc]), CreateSimulator()).Calculate(settings, now);
        var result = Assert.Single(snapshot.Results);

        Assert.False(result.IsComplete);
        Assert.False(result.TimedOut);
        Assert.Equal(256, result.Coverage?.Attempted);
        Assert.Equal(0, result.ProbabilitySampleCount);
        Assert.Equal(256, Assert.Single(result.Coverage!.Stops).Count);
        Assert.Contains("0 of 256", snapshot.IncompleteReason);
        Assert.Null(result.Coverage.ConditionalRange);
        Assert.Null(result.CompletionForecast);
    }

    private static (FcState Fc, EtaSettings Settings, DateTimeOffset Now) CreateCoverageCase(int cap)
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var id = MessagePackSerializer.Serialize(9_876_543_210UL);
        var sub = new SubmarineState(id, 42, "Forecast Fixture", 10, 1_600, 5_800,
            new SubmarineBuildParts(1, 2, 3, 4), now.AddHours(1), [5], true, []);
        var fc = new FcState(id, "TEST", "Cerberus", new HashSet<uint> { 5 }, new HashSet<uint> { 5 }, [sub]);
        var settings = EtaSettings.CreateDefault() with { TargetRank = 11, SimulationSafetyVoyageCapPerSubmarine = cap };
        return (fc, settings, now);
    }

    [Fact]
    public void TimeoutAfterMinimumSuccessesCannotSilentlyReplaceAReliableEstimate()
    {
        var (fc, settings, now) = CreateCoverageCase(cap: 2);
        var simulator = CreateSimulator();
        var reader = new StubStateReader([fc]);
        var previous = new EtaPlannerService(reader, simulator).Calculate(settings, now);
        var complete = Assert.Single(previous.Results);
        var retryAt = now.AddMinutes(1);
        var interrupted = simulator.Simulate(fc, settings, retryAt, DateTimeOffset.MinValue);
        // Force a deterministic mid-trial timeout after the success threshold, without sleeping.
        var result = simulator.AggregateProbabilityTrials(fc, settings, retryAt,
            [.. Enumerable.Repeat(complete, 64), interrupted], stoppedByDeadline: true);
        var retry = new EtaPlannerService(reader, new RecordedSimulator(result)).Calculate(settings, retryAt);

        Assert.False(result.IsComplete);
        Assert.True(result.TimedOut);
        Assert.Equal(65, result.Coverage?.Attempted);
        Assert.Equal(64, result.ProbabilitySampleCount);
        Assert.Equal(1, Assert.Single(result.Coverage!.Stops).Count);
        Assert.Null(result.CompletionForecast);
        Assert.Null(Assert.Single(result.PerSubResults).EtaForecast);
        var retained = ForecastSnapshotPolicy.Merge(retry, previous, TimeoutResultBehavior.KeepLastComplete);
        Assert.Same(complete, Assert.Single(retained.Results));
        var notice = ForecastNotice.Create(Assert.Single(retained.FcProgress), complete, readFailed: false);
        Assert.Equal("Timed out", notice?.Label);
        Assert.Contains("64 of 65", notice?.Detail);
        Assert.Contains("last complete forecast", notice?.Detail);
        var partial = ForecastSnapshotPolicy.Merge(retry, previous, TimeoutResultBehavior.ShowPartial);
        Assert.Same(result, Assert.Single(partial.Results));
        Assert.Null(FleetPresentationBuilder.Create(fc, result, settings, new CompatSubmarineCatalog(), retryAt)
            .CompletionP50AtUtc);
    }

    [Fact]
    public void UnsortedCompletedTrialsProduceDistinctFleetAndSubmarinePercentiles()
    {
        var (fc, settings, now) = CreateCoverageCase(cap: 2);
        var simulator = CreateSimulator();
        var complete = simulator.Simulate(fc, settings, now);
        Assert.True(complete.IsComplete);
        var sub = Assert.Single(complete.PerSubResults);
        var trials = Enumerable.Range(1, 64).Reverse().Select(hour => complete with
        {
            FcCompletionAtUtc = now.AddHours(hour),
            PerSubResults = [sub with { EtaAtUtc = now.AddHours(hour) }],
        }).ToArray();

        var result = simulator.AggregateProbabilityTrials(fc, settings, now, trials, stoppedByDeadline: false);

        // For hours 1..64, nearest sample indices are 6, 32 (31.5 rounds up), and 57.
        var expected = new EtaPercentiles(now.AddHours(7), now.AddHours(33), now.AddHours(58), 64);
        Assert.Equal(expected, result.CompletionForecast);
        Assert.Equal(expected, Assert.Single(result.PerSubResults).EtaForecast);
    }

    [Fact]
    public void DeadlineBetweenTrialsStopsSamplingWithoutCountingAnExtraAttempt()
    {
        var (fc, settings, now) = CreateCoverageCase(cap: 2);
        var simulator = CreateSimulator();
        var complete = simulator.Simulate(fc, settings, now);
        var result = simulator.AggregateProbabilityTrials(fc, settings, now,
            Enumerable.Repeat(complete, 63).ToArray(), stoppedByDeadline: true);

        Assert.True(result.TimedOut);
        Assert.False(result.IsComplete);
        Assert.Equal(63, result.Coverage?.Attempted);
        Assert.Equal(63, result.ProbabilitySampleCount);
        Assert.Empty(result.Coverage!.Stops);
        Assert.Null(result.Coverage.ConditionalRange);
        Assert.Null(result.CompletionForecast);
        var sub = Assert.Single(result.PerSubResults);
        Assert.False(sub.IsComplete);
        Assert.Null(sub.EtaForecast);
        Assert.NotEmpty(sub.VoyagePreview);
    }

    [Fact]
    public void SimulatorFlagsResultCutShortByDeadline()
    {
        var simulator = CreateSimulator();
        var fc = CreateFc([1], "ALPHA", rank: 1);
        var settings = CreateSettings(targetRank: 5);

        var expired = simulator.Simulate(fc, settings, DateTimeOffset.UnixEpoch, DateTimeOffset.MinValue, CancellationToken.None);
        var unlimited = simulator.Simulate(fc, settings, DateTimeOffset.UnixEpoch, null, CancellationToken.None);

        Assert.False(expired.IsComplete);
        Assert.True(expired.TimedOut);
        Assert.Equal(1, expired.Coverage?.Attempted);
        Assert.Equal(0, expired.ProbabilitySampleCount);
        Assert.Contains("time limit", Assert.Single(expired.Coverage!.Stops).Reason);
        Assert.True(unlimited.IsComplete);
        Assert.False(unlimited.TimedOut);
    }

    [Fact]
    public void VoyageSafetyCapIsTheSubmarineIncompleteReason()
    {
        var simulator = CreateSimulator();
        var settings = CreateSettings(targetRank: 30);
        settings.SimulationSafetyVoyageCapPerSubmarine = 1;

        var result = simulator.Simulate(CreateFc([1], "ALPHA", rank: 1), settings, DateTimeOffset.UnixEpoch);

        var submarine = Assert.Single(result.PerSubResults);
        Assert.False(submarine.IsComplete);
        Assert.Equal("Simulation stopped for Sub 1 at the 1-voyage cap.", submarine.IncompleteReason);
        Assert.False(result.TimedOut);
    }

    private static EtaSimulator CreateSimulator()
    {
        var catalog = new CompatSubmarineCatalog();
        var unlockGraph = new RouteUnlockGraph(catalog);
        return new EtaSimulator(new BuildResolver(catalog), unlockGraph, new RouteSelector(catalog, unlockGraph), catalog);
    }

    private static EtaSettings CreateSettings(int targetRank, int timeLimitSeconds = 20) => EtaSettings.CreateDefault() with
    {
        TargetRank = targetRank,
        UnlockSuccessProbability = 1.0,
        CalculationTimeLimitSeconds = timeLimitSeconds,
    };

    private static FcState CreateFc(byte[] fcId, string tag, int rank)
    {
        var submarine = new SubmarineState(
            fcId,
            1,
            "Sub 1",
            rank,
            0,
            100,
            SubmarineBuildParts.Empty,
            DateTimeOffset.UnixEpoch,
            [],
            true,
            []);
        return new FcState(fcId, tag, "World", new HashSet<uint> { 1 }, new HashSet<uint> { 1 }, [submarine]);
    }

    private sealed class StubStateReader(IReadOnlyList<FcState> freeCompanies, IReadOnlyList<string>? warnings = null)
        : ISubmarineTrackerStateReader
    {
        public SubmarineTrackerDataFingerprint GetDataFingerprint(EtaSettings settings)
            => SubmarineTrackerDataFingerprint.Capture("test.db");

        public IReadOnlyList<FcState> Read(
            EtaSettings settings,
            ICollection<string> readWarnings,
            IReadOnlySet<string>? hiddenFreeCompanyIds = null,
            CancellationToken cancellationToken = default)
        {
            foreach (var warning in warnings ?? [])
                readWarnings.Add(warning);
            return freeCompanies;
        }
    }

    private sealed class StubDataDiagnostics(IReadOnlyList<string> warnings, bool complete) : IPlannerDataDiagnostics
    {
        public IReadOnlyList<string> GetPlannerDataWarnings() => warnings;

        public bool IsPlannerDataComplete => complete;
    }

    private sealed class RecordedSimulator(EtaResult result) : IEtaSimulator
    {
        public EtaResult Simulate(FcState fc, EtaSettings settings, DateTimeOffset now,
            DateTimeOffset? deadlineUtc, CancellationToken cancellationToken) => result;
    }

    private sealed class FixedResultSimulator(bool timedOut, string warning) : IEtaSimulator
    {
        public EtaResult Simulate(
            FcState fc,
            EtaSettings settings,
            DateTimeOffset now,
            DateTimeOffset? deadlineUtc,
            CancellationToken cancellationToken)
            => new(
                fc.FcId,
                fc.DisplayName,
                now,
                settings.TargetRank,
                settings.SimulationMode,
                [],
                now,
                0,
                [],
                [],
                [warning],
                CalculationStatus.Partial,
                warning)
            {
                TimedOut = timedOut,
            };
    }
}
