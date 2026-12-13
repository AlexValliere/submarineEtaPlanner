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
        Assert.Equal(new uint[] { 1, 2, 3 }, new UnlockMapSelection(map).Path(3).Order());
        Assert.Single(UnlockMapSelection.Search(map, "  deep sector  "));
    }

    [Fact]
    public void RemainingFilterRetainsCompletedPrerequisitesAndExplicitSelection()
    {
        var map = Presentation();
        var selection = new UnlockMapSelection(map);
        Assert.Equal(new uint[] { 1, 2, 3 }, selection.Visible(true, null).Order());
        Assert.Equal(new uint[] { 1, 2, 3, 4 }, selection.Visible(true, 4).Order());
        Assert.Equal(4, selection.Visible(false, null).Count);
        Assert.Equal(4, new UnlockMapSelection(map with { UnlockDataKnown = false }).Visible(true, null).Count);
        Assert.Empty(selection.Path(99));
    }

    [Fact]
    public void RemainingTreeKeepsCrossMapDepartureAndSelectionWithoutExpandingCompletedAncestors()
    {
        var map = Presentation();
        var selection = new UnlockMapSelection(map);
        Assert.Equal(new uint[] { 2, 3 }, selection.TreeVisible(true, null).Order());
        Assert.Equal(new uint[] { 2, 3 }, selection.TreeVisible(true, 2).Order());
        Assert.Equal(new uint[] { 2, 3, 4 }, selection.TreeVisible(true, 4).Order());
        Assert.Equal(new uint[] { 2, 3 }, selection.TreeVisible(true, 99).Order());
        Assert.Equal(4, selection.TreeVisible(false, null).Count);
        Assert.Equal(4, new UnlockMapSelection(map with { UnlockDataKnown = false }).TreeVisible(true, null).Count);
        Assert.Empty(selection.TreePath(null));
        Assert.Empty(selection.TreePath(99));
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

        var before = new UnlockMapSelection(UnlockMapPresentationBuilder.Build(fc, destinations, rules, DateTimeOffset.UnixEpoch));
        Assert.Equal(new[] { L, N, Q }, before.TreePath(Q).Order());
        Assert.Equal(new[] { L, N, Q, T }, before.TreePath(T).Order());
        Assert.Equal(new[] { L, N, S }, before.TreePath(S).Order());

        var after = new UnlockMapSelection(UnlockMapPresentationBuilder.Build(
            fc with { UnlockedPoints = new HashSet<uint> { L, N } }, destinations, rules, DateTimeOffset.UnixEpoch));
        Assert.Equal(new[] { L, N, Q, S, T }, after.TreeVisible(true, Q).Order());
        Assert.Equal(new[] { L, Q }, after.TreePath(Q).Order());
        Assert.Equal(new[] { L, Q, T }, after.TreePath(T).Order());
        Assert.Equal(new[] { L, N, Q, T }, after.Path(T).Order());
    }

    [Fact]
    public void CyclicIncomingRulesCannotHangMapSelection()
    {
        var map = Presentation();
        var first = map.Maps[0];
        map = map with { Maps = [first with { Destinations = first.Destinations.Select(item => item.Destination.SectorId == 1
            ? item with { IncomingRule = new(2, 1, 1, 1) } : item).ToArray() }, map.Maps[1]] };
        var selection = new UnlockMapSelection(map);
        Assert.Equal(new uint[] { 1, 2, 3 }, selection.Path(3).Order());
        Assert.Equal(new uint[] { 1, 2, 3 }, selection.TreePath(3).Order());
        Assert.Equal(new uint[] { 1, 2, 3 }, selection.Visible(true, null).Order());
    }

    [Fact]
    public void RemainingMapUnitesSharedCrossMapPathsWithoutChangingTheSelectedPath()
    {
        var map = Presentation();
        var second = map.Maps[1];
        var existing = Assert.Single(second.Destinations);
        var sibling = existing with
        {
            Destination = existing.Destination with { SectorId = 5 },
            IncomingRule = new(2, 5, 1, 1),
            RemainingUnlockPath = [2, 3, 5],
        };
        var selection = new UnlockMapSelection(map with
        {
            Maps = [map.Maps[0], second with { Destinations = [existing, sibling] }],
        });

        Assert.Equal(new uint[] { 1, 2, 3, 4, 5 }, selection.Visible(true, 4).Order());
        Assert.Equal(new uint[] { 1, 2, 3, 5 }, selection.Visible(true, null).Order());
        Assert.Equal(new uint[] { 1, 2, 3 }, selection.Path(3).Order());
        Assert.Equal(new uint[] { 1, 2, 3, 5 }, selection.Path(5).Order());
        Assert.Equal(new uint[] { 2, 3, 5 }, selection.TreeVisible(true, null).Order());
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
