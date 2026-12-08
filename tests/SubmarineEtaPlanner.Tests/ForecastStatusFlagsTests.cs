using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using SubmarineEtaPlanner.TrackerData;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class ForecastStatusFlagsTests
{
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
    public void SimulatorFlagsResultCutShortByDeadline()
    {
        var simulator = CreateSimulator();
        var fc = CreateFc([1], "ALPHA", rank: 1);
        var settings = CreateSettings(targetRank: 5);

        var expired = simulator.Simulate(fc, settings, DateTimeOffset.UnixEpoch, DateTimeOffset.MinValue, CancellationToken.None);
        var unlimited = simulator.Simulate(fc, settings, DateTimeOffset.UnixEpoch, null, CancellationToken.None);

        Assert.False(expired.IsComplete);
        Assert.True(expired.TimedOut);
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
        Assert.Equal("Simulation stopped for Sub 1 after 1 voyages.", submarine.IncompleteReason);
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
            IReadOnlySet<string>? hiddenFreeCompanyIds = null)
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
