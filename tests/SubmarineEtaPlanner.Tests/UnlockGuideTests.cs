using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class UnlockGuideTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 11, 12, 0, 0, TimeSpan.Zero);

    // Map 1: 1 → 2 → 3 (slot), 1 → 4 → 5 → 9 on Map 2, 2 → 6, 6 → 7, 6 → 8.
    private static readonly UnlockRule[] Rules =
    [
        new(1, 2, 1, 1), new(2, 3, 5, 5, UnlocksSubSlot: true), new(1, 4, 1, 1), new(4, 5, 20, 20, UnlocksMap: true),
        new(5, 9, 30, 30), new(2, 6, 5, 5), new(6, 7, 5, 5), new(6, 8, 5, 5),
    ];

    [Fact]
    public void ASubmarineSlotComesFirstThenANewMapThenWhatOpensTheMost()
    {
        var guide = Guide([1, 2, 4], [1], Sub(1, "One", 40));

        Assert.Equal([3u, 5u], guide.Next.Select(row => row.Id));
        Assert.Equal(["Submarine slot", "Map 2 after 1 more"], guide.Next.Select(row => row.LeadsTo));
        // 6 waits for 3, since both are found from 2 and the game reveals them in order.
        Assert.Equal((UnlockRowKind.Locked, "2 more sectors", "C first"), (guide.Rows[6].Kind, guide.Rows[6].LeadsTo, guide.Status(guide.Rows[6], Now)));
        Assert.Equal("Visits to B reveal C first, then this one.", guide.Explain(guide.Rows[6], Now));
        Assert.Equal("", guide.Rows[8].LeadsTo);
    }

    [Fact]
    public void AnEarlierSectorCountsEverythingThatWaitsForIt()
    {
        var guide = Guide([1], [1], Sub(1, "One", 40));

        var first = Assert.Single(guide.Next);
        Assert.Equal((2u, "Submarine slot after 1 more"), (first.Id, first.LeadsTo));
        Assert.Equal("Found from Map 1 E. 3 other sectors have to be discovered first, starting with Map 1 B.", guide.Explain(guide.Rows[9], Now));
        Assert.Equal("3 others first", guide.Status(guide.Rows[9], Now));
        Assert.Equal("Found from B, which is not open yet itself.", guide.Explain(guide.Rows[3], Now));
    }

    [Fact]
    public void AnOpenSlotSectorIsStillWorthItsFirstVisit()
    {
        var guide = Guide([1, 2, 3, 4], [1, 2], Sub(1, "One", 10));

        var slot = guide.Next[0];
        Assert.Equal((3u, UnlockRowKind.Visit, "Submarine slot", true), (slot.Id, slot.Kind, slot.LeadsTo, slot.CanAct));
        Assert.Equal("Open. The first visit adds a submarine slot.", guide.Explain(slot, Now));

        var going = Guide([1, 2, 3, 4], [1, 2], Sub(1, "One", 10, Now.AddHours(2), 3)).Next[0];
        Assert.False(going.CanAct);
        Assert.Equal("One is visiting it, back 14:00. The first visit adds a submarine slot.", guide.Explain(going, Now, TimeZoneInfo.Utc));
        Assert.DoesNotContain(Guide([1, 2, 3, 4], [1, 2, 3], Sub(1, "One", 10)).Next, row => row.Id == 3);
    }

    [Fact]
    public void ARankThatIsMissingIsNamedAndComesAfterWhatCanBeDoneNow()
    {
        var guide = Guide([1, 2, 3, 4, 6], [1, 2, 3], Sub(1, "One", 12), Sub(2, "Two", 9));

        Assert.Equal([(7u, UnlockRowKind.Discover), (5u, UnlockRowKind.NeedsRank)], guide.Next.Select(row => (row.Id, row.Kind)));
        var blocked = guide.Next[1];
        Assert.False(blocked.CanAct);
        Assert.Equal("Needs rank 20, now 12", guide.Status(blocked, Now));
        Assert.Equal("Visit D to discover it. That takes rank 20, and the highest submarine here is rank 12.", guide.Explain(blocked, Now));
    }

    [Fact]
    public void OneChanceIsGivenForEveryoneWhoIsTrying()
    {
        var alone = Guide([1], [1], Sub(1, "One", 10, Now.AddHours(2), 1));
        Assert.False(alone.Next[0].CanAct);
        Assert.Equal("One, back 14:00", alone.Status(alone.Next[0], Now, TimeZoneInfo.Utc));
        Assert.Equal("One is visiting A, back 14:00. The chance is about 33%.", alone.Explain(alone.Next[0], Now, TimeZoneInfo.Utc));

        var both = Guide([1], [1], Sub(1, "One", 10, Now.AddHours(3), 1), Sub(2, "Two", 10, Now.AddHours(2), 1));
        Assert.Equal("2 submarines, first 14:00", both.Status(both.Next[0], Now, TimeZoneInfo.Utc));
        Assert.Equal("Two and One are visiting A, the first is back 14:00. Together they have about a 55% chance.", both.Explain(both.Next[0], Now, TimeZoneInfo.Utc));

        var nobody = Guide([1], [1], Sub(1, "One", 10));
        Assert.Equal(("No submarine yet", true), (nobody.Status(nobody.Next[0], Now), nobody.Next[0].CanAct));
        Assert.Equal("Visit A to discover it. Each visit has about a 33% chance.", nobody.Explain(nobody.Next[0], Now));
    }

    [Fact]
    public void ARouteThroughTheSourceDoesNotCountForASectorThatIsStillClosed()
    {
        // 2 reveals 3 before 6, so the visit can only find 3.
        var guide = Guide([1, 2, 4], [1], Sub(1, "One", 10, Now.AddHours(2), 2));

        Assert.Single(guide.Rows[3].Attempts);
        Assert.Empty(guide.Rows[6].Attempts);
        Assert.Equal("C first", guide.Status(guide.Rows[6], Now));
    }

    [Fact]
    public void AReturnedSubmarineIsSomethingToDo()
    {
        var guide = Guide([1], [1], [1], Sub(1, "One", 10, Now.AddMinutes(-3), 1), Sub(2, "Two", 10, Now.AddHours(2), 1));

        Assert.True(guide.Next[0].CanAct);
        Assert.Equal("Collect One", guide.Status(guide.Next[0], Now));
        Assert.StartsWith("One and Two went to A. Collect One to find out.", guide.Explain(guide.Next[0], Now));
    }

    [Fact]
    public void AnOpenSectorListsWhatIsStillHiddenBehindIt()
    {
        var guide = Guide([1, 2, 3, 6], [1, 2, 3], Sub(1, "One", 10));

        Assert.Equal([7u, 8u], guide.StillHiddenFrom(6).Select(row => row.Id));
        Assert.Empty(guide.StillHiddenFrom(2));
        Assert.True(guide.RevealsAnything(2));
        Assert.False(guide.RevealsAnything(3));
        Assert.Equal("Map 2 A", guide.Label(9, guide.Rows[1].Target));
        Assert.Equal("A", guide.Label(9, guide.Rows[9].Target));
    }

    [Fact]
    public void AnFcWithoutProgressMakesNoClaims()
    {
        var state = Fc([1], [1], Sub(1, "One", 10)) with { UnlockDataKnown = false };
        var guide = new UnlockGuide(state, UnlockMapPresentationBuilder.Build(state, Sectors, Rules, Now), .33);

        Assert.Empty(guide.Next);
        Assert.All(guide.Rows.Values, row => Assert.Equal((UnlockRowKind.Unknown, "", false), (row.Kind, row.LeadsTo, row.CanAct)));
        Assert.Equal("Sectors", Assert.Single(UnlockGuide.Group(guide.Rows.Values)).Title);
    }

    [Fact]
    public void GroupsRunFromWhatCanBeDoneToWhatIsDone()
    {
        var guide = Guide([1, 2, 3, 4, 6], [1, 2], Sub(1, "One", 12));

        Assert.Equal(["Can be discovered now", "Needs a higher rank", "Locked", "Open, not visited yet", "Visited"], UnlockGuide.Group(guide.Rows.Values).Select(group => group.Title));
        Assert.Equal([3u, 7u], UnlockGuide.Group(guide.Rows.Values)[0].Rows.Select(row => row.Id));
    }

    [Theory]
    [InlineData("the Ivory Shoals (A)", "A", "The Ivory Shoals")]
    [InlineData("Deep-sea Site 1 (B)", "B", "Deep-sea Site 1")]
    [InlineData("Purgatory", "T", "Purgatory")]
    [InlineData("AB", "AB", "Sector AB")]
    [InlineData("(C)", "C", "Sector C")]
    public void NamesLeaveTheLetterToTheMark(string name, string code, string expected)
        => Assert.Equal(expected, UnlockGuide.Name(new RouteDestination(1, code, name, 1, "Map 1", 1)));

    private static readonly RouteDestination[] Sectors =
        [.. Enumerable.Range(1, 8).Select(id => new RouteDestination((uint)id, ((char)('A' + id - 1)).ToString(), $"Sector {id}", 1, "Map 1", 1)), new(9, "A", "Sector 9", 2, "Map 2", 30)];

    private static UnlockGuide Guide(uint[] unlocked, uint[] explored, params SubmarineState[] submarines) => Guide(unlocked, explored, [], submarines);

    private static UnlockGuide Guide(uint[] unlocked, uint[] explored, long[] toCollect, params SubmarineState[] submarines)
    {
        var state = Fc(unlocked, explored, submarines);
        return new UnlockGuide(state, UnlockMapPresentationBuilder.Build(state, Sectors, Rules, Now, toCollect.ToHashSet()), .33);
    }

    private static FcState Fc(uint[] unlocked, uint[] explored, params SubmarineState[] submarines)
        => new([1], "FC", "World", unlocked.ToHashSet(), explored.ToHashSet(), submarines);

    private static SubmarineState Sub(long id, string name, int rank, DateTimeOffset? returns = null, params uint[] route)
        => new([1], id, name, rank, 0, 100, SubmarineBuildParts.Empty, returns ?? DateTimeOffset.UnixEpoch, route, true, []);
}
