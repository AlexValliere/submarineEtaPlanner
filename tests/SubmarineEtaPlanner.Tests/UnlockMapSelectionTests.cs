using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class UnlockMapSelectionTests
{
    [Fact]
    public void SearchReturnsMapQualifiedMatchesAndSelectedCrossMapPath()
    {
        var map = Presentation();
        var results = UnlockMapSelection.Search(map, "a");
        Assert.Equal(2, results.Count);
        Assert.Equal(new uint[] { 1, 2 }, results.Select(item => item.Destination.MapId));
        Assert.Equal(new uint[] { 1, 2, 3 }, UnlockMapSelection.Path(map, 3).Order());
        Assert.Single(UnlockMapSelection.Search(map, "  deep sector  "));
    }

    [Fact]
    public void RemainingFilterRetainsCompletedPrerequisitesAndExplicitSelection()
    {
        var map = Presentation();
        Assert.Equal(new uint[] { 1, 2, 3 }, UnlockMapSelection.Visible(map, true, null).Order());
        Assert.Equal(new uint[] { 1, 2, 3, 4 }, UnlockMapSelection.Visible(map, true, 4).Order());
        Assert.Equal(4, UnlockMapSelection.Visible(map, false, null).Count);
        Assert.Equal(4, UnlockMapSelection.Visible(map with { UnlockDataKnown = false }, true, null).Count);
        Assert.Empty(UnlockMapSelection.Path(map, 99));
    }

    [Fact]
    public void RemainingTreeKeepsCrossMapDepartureAndSelectionWithoutExpandingCompletedAncestors()
    {
        var map = Presentation();
        Assert.Equal(new uint[] { 2, 3 }, UnlockMapSelection.TreeVisible(map, true, null).Order());
        Assert.Equal(new uint[] { 2, 3 }, UnlockMapSelection.TreeVisible(map, true, 2).Order());
        Assert.Equal(new uint[] { 2, 3, 4 }, UnlockMapSelection.TreeVisible(map, true, 4).Order());
        Assert.Equal(new uint[] { 2, 3 }, UnlockMapSelection.TreeVisible(map, true, 99).Order());
        Assert.Equal(4, UnlockMapSelection.TreeVisible(map, false, null).Count);
        Assert.Equal(4, UnlockMapSelection.TreeVisible(map with { UnlockDataKnown = false }, true, null).Count);
        Assert.Empty(UnlockMapSelection.TreePath(map, null));
        Assert.Empty(UnlockMapSelection.TreePath(map, 99));
    }

    [Fact]
    public void TreeHighlightsEarlierSiblingOnlyWhileItBlocksTheSelectedBranch()
    {
        // Map 5: L discovers N before Q. N leads to S and Q leads to T.
        const uint L = 106, N = 108, Q = 111, S = 113, T = 114;
        var destinations = new[] { L, N, Q, S, T }
            .Select(id => new RouteDestination(id, id.ToString(), "Sector", 5, "Map 5", 1)).ToArray();
        UnlockRule[] rules = [new(L, N, 1), new(L, Q, 1), new(N, S, 1), new(Q, T, 1)];
        var fc = new FcState([1], "FC", "World", new HashSet<uint> { L }, new HashSet<uint>(),
            [new([1], 1, "Sub", 10, 0, 0, SubmarineBuildParts.Empty, DateTimeOffset.UnixEpoch, [], true, [])]);

        var before = UnlockMapPresentationBuilder.Build(fc, destinations, rules, DateTimeOffset.UnixEpoch);
        Assert.Equal(new[] { L, N, Q }, UnlockMapSelection.TreePath(before, Q).Order());
        Assert.Equal(new[] { L, N, Q, T }, UnlockMapSelection.TreePath(before, T).Order());
        Assert.Equal(new[] { L, N, S }, UnlockMapSelection.TreePath(before, S).Order());

        var after = UnlockMapPresentationBuilder.Build(fc with { UnlockedPoints = new HashSet<uint> { L, N } },
            destinations, rules, DateTimeOffset.UnixEpoch);
        Assert.Equal(new[] { L, N, Q, S, T }, UnlockMapSelection.TreeVisible(after, true, Q).Order());
        Assert.Equal(new[] { L, Q }, UnlockMapSelection.TreePath(after, Q).Order());
        Assert.Equal(new[] { L, Q, T }, UnlockMapSelection.TreePath(after, T).Order());
    }

    [Fact]
    public void CyclicIncomingRulesCannotHangMapSelection()
    {
        var map = Presentation();
        var first = map.Maps[0];
        map = map with { Maps = [first with { Destinations = first.Destinations.Select(item => item.Destination.SectorId == 1
            ? item with { IncomingRule = new(2, 1, 1, 1) } : item).ToArray() }, map.Maps[1]] };
        Assert.Equal(new uint[] { 1, 2, 3 }, UnlockMapSelection.Path(map, 3).Order());
        Assert.Equal(new uint[] { 1, 2, 3 }, UnlockMapSelection.TreePath(map, 3).Order());
    }

    private static FcUnlockMapsPresentation Presentation()
    {
        UnlockMapDestinationPresentation Destination(uint id, uint map, string code, string name, UnlockDestinationState state,
            uint? source = null, uint[]? path = null) => new(new(id, code, name, map, $"Map {map}", 1), state,
                source is { } parent ? new UnlockRule(parent, id, 1, 1) : null, path ?? [], []);
        var first = new UnlockMapPresentation(1, "Map 1", [
            Destination(1, 1, "A", "Origin", UnlockDestinationState.Explored),
            Destination(2, 1, "B", "Source", UnlockDestinationState.Unlocked, 1),
            Destination(4, 1, "Z", "Completed", UnlockDestinationState.Explored)], [], 3, 3, 2, 0);
        var second = new UnlockMapPresentation(2, "Map 2", [
            Destination(3, 2, "A", "Deep sector", UnlockDestinationState.Locked, 2, [2, 3])], [], 1, 0, 0, 1);
        return new("fc", "FC", true, [first, second], 4, 3, 2, 1);
    }
}
