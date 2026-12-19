using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class PartCraftSummaryTests
{
    [Fact]
    public void AddsOnlyShortagesAfterLocalReuseAndStockAndNeverSharesAnotherFcsSurplus()
    {
        var planner = new PartInventoryPlanner(
            [new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 89, "SSUW"), new(90, 999, "WSCC")],
            149, [Chest(1, 1), Chest(2, 8)]);
        var first = planner.Plan(Fleet(1, "Zulu", Sub(1), Sub(2), Sub(3), Sub(4, 89, "SSUW")), new(), false);
        var surplus = planner.Plan(Fleet(2, "Delta", Sub(1)), new(), false);
        var unseen = planner.Plan(Fleet(3, "Alpha", Sub(1), Sub(2)), new(), false);
        var summary = PartCraftSummary.Create([first, surplus, unseen]);

        Assert.Equal(2, summary.FcCount);
        Assert.Equal(6, summary.Total);
        Assert.Equal([5, 11, 13, 14], summary.Rows.Select(row => row.PartId));
        var bows = summary.Rows[0];
        Assert.Equal(3, bows.Total); // One of Zulu's three bows comes off its rank 89 sub, another is stored.
        Assert.Equal([unseen.Fleet, first.Fleet], bows.FreeCompanies.Select(need => need.Fleet));
        Assert.Equal([2L, 1L], bows.FreeCompanies.Select(need => need.Missing));
        Assert.True(bows.IsEstimate);
        Assert.True(bows.FreeCompanies[0].IsEstimate);
        Assert.False(bows.FreeCompanies[1].IsEstimate);
        Assert.All(summary.Rows.Skip(1), row => Assert.False(row.IsEstimate));
        Assert.Same(unseen.Fleet, Assert.Single(summary.Unobserved));
        Assert.Empty(summary.Incomplete);
        Assert.Equal(4, PartCraftSummary.Create([first, surplus]).Total);
    }

    [Fact]
    public void IdenticalLabelsKeepDistinctFcIdentitiesAndModifiedPartsStaySeparate()
    {
        var regular = new PartBalance(5, 1, 0, 0, null, null);
        var modified = new PartBalance(25, 2, 0, 0, null, null);
        var a = new PartPlan(Fleet(1, "Same"), [Chest(1, 0)], [modified, regular], []);
        var b = new PartPlan(Fleet(2, "Same"), [Chest(2, 0)], [regular], []);
        var summary = PartCraftSummary.Create([b, a]);

        Assert.Equal(4, summary.Total);
        Assert.Equal(2, summary.FcCount);
        Assert.Equal([5, 25], summary.Rows.Select(row => row.PartId));
        Assert.Equal([a.Fleet, b.Fleet], summary.Rows[0].FreeCompanies.Select(need => need.Fleet));
        Assert.Same(a.Fleet, Assert.Single(summary.Rows[1].FreeCompanies).Fleet);
        Assert.False(summary.IsEstimate);
        Assert.Empty(summary.Unobserved);
    }

    [Fact]
    public void IncompleteFleetsKeepKnownNeedsAndWarningsEvenWithoutRows()
    {
        var planner = new PartInventoryPlanner([new(1, 999, "SSUS")], 149, []);
        var partial = planner.Plan(Fleet(1, "Beta", Sub(1), Sub(2) with { BuildParts = SubmarineBuildParts.Empty }), new(), false);
        var waiting = planner.Plan(Fleet(2, "Alpha"), new(), false) with { WaitingForTracker = true };
        var summary = PartCraftSummary.Create([partial, waiting]);

        Assert.Equal([waiting.Fleet, partial.Fleet], summary.Incomplete);
        Assert.Same(partial.Fleet, Assert.Single(summary.Unobserved));
        Assert.True(summary.IsEstimate);
        Assert.Equal(1, summary.FcCount);
        Assert.Equal(1, summary.Total);
        var onlyWaiting = PartCraftSummary.Create([waiting]);
        Assert.Empty(onlyWaiting.Rows);
        Assert.Same(waiting.Fleet, Assert.Single(onlyWaiting.Incomplete));
        Assert.Empty(onlyWaiting.Unobserved);
    }

    [Fact]
    public void EmptySelectionAndCoveredPlansProduceNoCrafts()
    {
        var planner = new PartInventoryPlanner([new(1, 999, "SSUS")], 149, [Chest(1, 1)]);
        var covered = planner.Plan(Fleet(1, "Covered", Sub(1)), new(), false);
        foreach (var summary in new[] { PartCraftSummary.Create([]), PartCraftSummary.Create([covered]) })
        {
            Assert.Empty(summary.Rows);
            Assert.Equal(0, summary.Total);
            Assert.Equal(0, summary.FcCount);
            Assert.Empty(summary.Incomplete);
            Assert.Empty(summary.Unobserved);
        }
    }

    private static FcState Fleet(byte id, string label, params SubmarineState[] submarines)
        => new([id], label, "World", new HashSet<uint>(), new HashSet<uint>(), submarines) { GameFreeCompanyId = id };

    private static SubmarineState Sub(int id, int rank = 14, string build = "SSSS")
        => new([1], id, $"Sub {id}", rank, 0, 100, SubmarineParts.FromCode(build), DateTimeOffset.MinValue, [], true, []);

    private static PartObservation Chest(ulong fc, int bows)
        => new(fc, 1, 0, "", "", 0, "", bows == 0 ? new Dictionary<int, int>() : new Dictionary<int, int> { [5] = bows },
            DateTimeOffset.UtcNow);
}
