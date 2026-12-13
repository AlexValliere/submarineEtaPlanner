using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.IncomeProjectionTestData;

namespace SubmarineEtaPlanner.Tests;

public sealed class IncomeDetailSummaryTests
{
    [Fact]
    public void HistoryLiftsRankAndBuildIndependentlyAndKeepsMissingBuildReasons()
    {
        var first = new IncomeSubmarineMetrics(1, "One", 0, 0, 0, 0, 0, null, null)
            { Rank = 100, CurrentBuild = new("WSCC", null) };
        var second = first with { SubmarineId = 2, Name = "Two" };
        Assert.Equal(new IncomeDetailSummary(true, true), IncomeDetailSummary.ForHistory([first, second]));
        Assert.Equal(new IncomeDetailSummary(true, false),
            IncomeDetailSummary.ForHistory([first, second with { Rank = 101 }]));
        Assert.Equal(new IncomeDetailSummary(false, true),
            IncomeDetailSummary.ForHistory([first, second with { CurrentBuild = new("SSUW", null) }]));
        Assert.False(IncomeDetailSummary.ForHistory([first with { CurrentBuild = CurrentBuildPresentation.Unavailable }]).SharedBuild);
    }

    [Fact]
    public void ProjectionComparesOrderedRoutesAndCycleComponentsBeforeLiftingTooltips()
    {
        var subs = Calculate([Fc(1, Sub(1, 10), Sub(2, 10))]).FreeCompanies.Single().Submarines;
        var first = subs[0];
        var second = subs[1];
        var shared = IncomeDetailSummary.ForProjection(subs);
        Assert.True(shared.SharedBuild && shared.SharedRoute && shared.SharedCycle && shared.AllExact);
        Assert.False(IncomeDetailSummary.ForProjection([first, second with { Route = [2, 1] }]).SharedRoute);
        Assert.False(IncomeDetailSummary.ForProjection([first, second with { RouteSource = FarmingRouteSource.Pinned }]).SharedRoute);
        var differentDelay = second with { VoyageDuration = TimeSpan.FromHours(47), CollectionDelay = TimeSpan.FromHours(1) };
        Assert.False(IncomeDetailSummary.ForProjection([first, differentDelay]).SharedCycle);
    }

    [Fact]
    public void ApproximateAndUnavailableProjectionsKeepIndividualBasisCells()
    {
        var exact = Calculate([Fc(1, Sub(1, 10))]).FreeCompanies.Single().Submarines.Single();
        var approximate = exact with { Sample = exact.Sample with { MatchKind = IncomeProjectionMatchKind.PreviousRank } };
        var missing = exact with { GilPerDay = null };
        Assert.False(IncomeDetailSummary.ForProjection([exact, approximate]).AllExact);
        Assert.False(IncomeDetailSummary.ForProjection([approximate]).AllExact);
        Assert.False(IncomeDetailSummary.ForProjection([exact, missing]).AllExact);
    }
}
