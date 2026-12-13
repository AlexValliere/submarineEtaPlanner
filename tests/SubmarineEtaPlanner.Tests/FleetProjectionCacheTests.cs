using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using Xunit;
using static SubmarineEtaPlanner.Tests.IncomeProjectionTestData;

namespace SubmarineEtaPlanner.Tests;

public sealed class FleetProjectionCacheTests
{
    private readonly FleetProjectionCache cache = new();
    private readonly CompatSubmarineCatalog catalog = new();
    private readonly FcPreferences prefs = new();
    private readonly EtaSettings settings = Settings;

    private FcOperationalProjection Get(EtaPlannerSnapshot source, DateTimeOffset now)
        => cache.Get(source, source.FreeCompanies.Single(), prefs, settings, catalog, now);

    private static EtaPlannerSnapshot Snapshot(params SubmarineState[] subs)
        => new(Now, [Fc(1, subs)], [], [], CalculationStatus.Complete, null);

    [Fact]
    public void ClockMatchesFreshProjectionBeforeAtAndAfterReturnIncludingUnknownRoute()
    {
        var due = Now.AddMinutes(5);
        var source = Snapshot(
            Sub(1, 0) with { ReturnAtUtc = due },
            Sub(2, 0) with { ReturnAtUtc = due, CurrentRoute = [], CurrentVoyageKnown = false },
            Sub(3, 0) with { ReturnAtUtc = DateTimeOffset.MinValue, CurrentRoute = [], CurrentVoyageKnown = false },
            Sub(4, 0) with { ReturnAtUtc = Now.AddHours(2) });
        var original = Get(source, Now);
        foreach (var time in new[] { Now.AddSeconds(1), due.AddTicks(-1), due, due.AddSeconds(3) })
        {
            var projection = Get(source, time);
            var expected = FleetPresentationBuilder.Create(source.FreeCompanies[0], null, settings, catalog, time);
            Assert.Equal(expected.Submarines.ToArray(), projection.Submarines.ToArray());
            Assert.Equal(expected.EarliestFutureReturnAtUtc, projection.EarliestFutureReturnAtUtc);
            Assert.Equal(time < due ? 1 : 2, cache.BuildCount);
            var summary = CurrentVoyageProgressFormatter.CreateForFc(projection.Submarines);
            Assert.Equal(time < due ? 0 : 2, summary.ReadyCount);
            Assert.Equal(time < due ? 0 : 1, summary.CheckWorkshopCount);
        }
        Assert.DoesNotContain(original.Submarines, sub => sub.IsReturnDue);
        Assert.DoesNotContain(Get(source, Now).Submarines, sub => sub.IsReturnDue);
        Assert.Equal(3, cache.BuildCount);
    }

    [Fact]
    public void AReturnEnteringTheWindowDoesNotRequireRebuildingTheProjection()
    {
        var source = Snapshot(Sub(1, 0) with { ReturnAtUtc = Now.AddHours(2) });
        var window = TimeSpan.FromHours(1);
        Assert.Empty(OperationsReturn.Agenda([Get(source, Now)], Now, window).Upcoming);
        var later = Now.AddHours(1);
        var slot = Assert.Single(OperationsReturn.Agenda([Get(source, later)], later, window).Upcoming);
        Assert.Equal("1h 0m", slot.TimeLeftLabel(later));
        Assert.Equal(1, cache.BuildCount);
    }

    [Fact]
    public void StrategyAndExpModeIndependentlyRefreshTheCurrentVoyageEstimate()
    {
        var sub = Sub(1, 0) with { Rank = 73 };
        var source = Snapshot(sub);
        var build = catalog.ResolveBuild(sub.BuildParts, sub.Rank);
        Assert.NotNull(build);
        var average = catalog.CalculateExp(sub.CurrentRoute, build, ExpMode.Average);
        var guaranteed = catalog.CalculateExp(sub.CurrentRoute, build, ExpMode.Guaranteed);
        Assert.NotEqual(average, guaranteed);

        uint? ExpectedExp() => Assert.Single(Get(source, Now).Submarines).ExpectedExp;

        settings.ExpMode = ExpMode.Guaranteed;
        Assert.Equal(average, ExpectedExp());
        prefs.StrategyOverride = FcStrategyPreset.ImmediateExpOnly;
        Assert.Equal(guaranteed, ExpectedExp());
        settings.ExpMode = ExpMode.Average;
        Assert.Equal(average, ExpectedExp());
    }

    [Fact]
    public void ChangesToAssignmentsSettingsSnapshotAndProgressInvalidateTheRightData()
    {
        var source = Snapshot(Sub(1, 0) with { Rank = 73 });
        Assert.Equal(FleetMode.Leveling, Get(source, Now).Mode);
        prefs.Favorite = true;
        prefs.CeruleumReserve = 50;
        Get(source, Now.AddSeconds(1));
        Assert.Equal(1, cache.BuildCount);
        prefs.Submarines[1] = new() { Assignment = SubmarineAssignment.Farming };
        Assert.Equal(FleetMode.Farming, Get(source, Now).Mode);
        prefs.Submarines[1].Assignment = SubmarineAssignment.Paused;
        Assert.Equal(FleetMode.Paused, Get(source, Now).Mode);
        prefs.Submarines.Clear();
        prefs.TargetRankOverride = 70;
        Assert.Equal(FleetMode.Farming, Get(source, Now).Mode);
        prefs.TargetRankOverride = null;
        settings.TargetRank = 80;
        Assert.Equal(80, Get(source, Now).EffectiveTargetRank);
        Assert.Equal(5, cache.BuildCount);
        var newSnapshot = source with { FcProgress = [new("01", "FC 1", FcCalculationStatus.Calculating)] };
        Assert.Equal("Calculating", Get(newSnapshot, Now).Notice?.Label);
        Assert.Equal(6, cache.BuildCount);
        var newFleet = Snapshot(Sub(1, 0) with { Rank = 77 });
        Assert.Equal(77, Assert.Single(Get(newFleet, Now).Submarines).Rank);
        Assert.Equal(7, cache.BuildCount);
    }
}
