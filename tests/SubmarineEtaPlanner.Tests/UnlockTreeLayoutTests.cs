using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class UnlockTreeLayoutTests
{
    [Fact]
    public void MapFiveOrdersLeavesAndCentersParentsWithoutCrossingBranches()
    {
        var destinations = Sectors("ABCDEFGHIJKLMNOPQRST");
        var layout = UnlockTreeLayout.Calculate(destinations, MapFive);

        Assert.Equal(7, layout.ColumnCount);
        Assert.Equal(6, layout.RowCount);
        Assert.Equal(destinations.Length, layout.Positions.Count);
        Assert.Equal(new UnlockTreePoint(0, 2.25f), layout.Positions['A']);
        Assert.Equal(new UnlockTreePoint(4, 1.5f), layout.Positions['L']);
        Assert.Equal(new UnlockTreePoint(5, 1f), layout.Positions['N']);
        Assert.Equal(new UnlockTreePoint(5, 2f), layout.Positions['Q']);
        Assert.Equal(new UnlockTreePoint(6, 2f), layout.Positions['T']);
        Assert.Equal(new float[] { 0, 1, 2, 3, 4, 5 }, "PSTEHR".Select(code => layout.Positions[code].Row));
        foreach (var edge in MapFive)
            Assert.Equal(layout.Positions[edge.SourcePoint].Column + 1, layout.Positions[edge.TargetPoint].Column);

        var reversed = UnlockTreeLayout.Calculate(destinations.Reverse().ToArray(), MapFive.Reverse().ToArray());
        Assert.Equal(layout.Positions.OrderBy(pair => pair.Key), reversed.Positions.OrderBy(pair => pair.Key));
    }

    [Fact]
    public void RemainingBranchesStartAtVisibleSourcesAndUseOnlyTheirOwnRows()
    {
        var layout = UnlockTreeLayout.Calculate(Sectors("ILMNOPQRST"), MapFive);

        Assert.Equal(3, layout.ColumnCount);
        Assert.Equal(4, layout.RowCount);
        Assert.Equal(10, layout.Positions.Count);
        Assert.Equal(new UnlockTreePoint(0, 0), layout.Positions['I']);
        Assert.Equal(new UnlockTreePoint(0, 1.5f), layout.Positions['L']);
        Assert.Equal(new UnlockTreePoint(0, 3), layout.Positions['M']);
        Assert.Equal(new UnlockTreePoint(2, 3), layout.Positions['R']);
    }

    [Fact]
    public void EmptyAndIsolatedSectorsDoNotReservePhantomBranches()
    {
        var empty = UnlockTreeLayout.Calculate([], MapFive);
        Assert.Equal(0, empty.ColumnCount);
        Assert.Equal(0, empty.RowCount);
        Assert.Empty(empty.Positions);

        var layout = UnlockTreeLayout.Calculate(Sectors("BA"),
            [new('A', 'B', 5, 6), new('B', 'A', 1, 1), Edge('A', 'C'), Edge('D', 'B')]);
        Assert.Equal(1, layout.ColumnCount);
        Assert.Equal(2, layout.RowCount);
        Assert.Equal(new UnlockTreePoint(0, 0), layout.Positions['A']);
        Assert.Equal(new UnlockTreePoint(0, 1), layout.Positions['B']);
    }

    [Fact]
    public void CyclesAndDuplicateEdgesStillPlaceEverySectorOnce()
    {
        var layout = UnlockTreeLayout.Calculate(Sectors("ABCD"),
            [Edge('A', 'B'), Edge('B', 'A'), Edge('B', 'C'), Edge('B', 'C'), Edge('D', 'D')]);

        Assert.Equal(3, layout.ColumnCount);
        Assert.Equal(2, layout.RowCount);
        Assert.Equal(4, layout.Positions.Count);
        Assert.Equal(new UnlockTreePoint(0, 0), layout.Positions['D']);
        Assert.Equal(new UnlockTreePoint(0, 1), layout.Positions['A']);
        Assert.Equal(new UnlockTreePoint(1, 1), layout.Positions['B']);
        Assert.Equal(new UnlockTreePoint(2, 1), layout.Positions['C']);
    }

    // Single-letter IDs preserve Map 5's sector ordering and make each branch easy to follow.
    private static RouteDestination[] Sectors(string codes)
        => codes.Select(code => new RouteDestination(code, code.ToString(), code.ToString(), 5, "Map 5", 1)).ToArray();

    private static UnlockMapConnection Edge(char source, char target) => new(source, target, 5, 5);

    private static readonly UnlockMapConnection[] MapFive =
    [
        Edge('A', 'B'), Edge('A', 'C'), Edge('B', 'D'), Edge('C', 'E'), Edge('B', 'F'),
        Edge('C', 'G'), Edge('G', 'H'), Edge('D', 'I'), Edge('F', 'J'), Edge('G', 'K'),
        Edge('J', 'L'), Edge('K', 'M'), Edge('L', 'N'), Edge('M', 'O'), Edge('I', 'P'),
        Edge('L', 'Q'), Edge('O', 'R'), Edge('N', 'S'), Edge('Q', 'T'),
    ];
}
