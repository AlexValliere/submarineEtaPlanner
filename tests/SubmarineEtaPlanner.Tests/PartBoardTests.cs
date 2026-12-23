using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class PartBoardTests
{
    private static readonly DateTimeOffset Seen = new(2026, 7, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly BuildProfileStep[] Profile = [new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 89, "SSUW"), new(90, 999, "WSCC")];

    [Fact]
    public void EveryPartHasItsOwnPlaceInTheOrderOfABuildCode()
    {
        var board = PartBoard.Create(Enumerable.Range(1, 40).Select(id => ("fc", id, (long)id)));
        Assert.Equal(["S", "S+", "U", "U+", "W", "W+", "C", "C+", "Y", "Y+"], board.Rows.Select(row => row.Letter));
        var slots = new[] { "hull", "stern", "bow", "bridge" };
        foreach (var row in board.Rows)
            for (var slot = 0; slot < 4; slot++)
                Assert.Equal($"{row.Name} {slots[slot]}", SubmarineParts.Name(row.Cells[slot]!.PartId));
        Assert.Equal(820, board.Total);
        Assert.Equal(40, board.Highest);
        Assert.Equal(40, board.Rows.SelectMany(row => row.Cells).Select(cell => cell!.PartId).Distinct().Count());
    }

    [Fact]
    public void HullTypesNobodyNeedsTakeNoRoomAndSharesStayWithTheirFc()
    {
        var board = PartBoard.Create([("a", 10, 3), ("b", 10, 1), ("a", 10, 2), ("b", 5, 0)]);
        var row = Assert.Single(board.Rows);
        Assert.Equal("Whale", row.Name);
        Assert.Equal([null, null, null, 10], row.Cells.Select(cell => cell?.PartId));
        Assert.Equal(6, board.Find(10)!.Total);
        Assert.Equal(5, board.Find(10)!.ByFc["a"]);
        Assert.Equal(1, board.Find(10)!.ByFc["b"]);
        Assert.Null(board.Find(5));
    }

    [Fact]
    public void AnEmptyBoardHasNoRowsAndNoHighestPart()
    {
        var board = PartBoard.Create([]);
        Assert.Empty(board.Rows);
        Assert.Equal((0L, 0L), (board.Total, board.Highest));
    }

    [Fact]
    public void EveryPartKnowsItsHullType()
    {
        foreach (var id in Enumerable.Range(1, 40))
        {
            var (type, modified) = SubmarineParts.TypeOf(id);
            Assert.Contains(id, SubmarineParts.Slots(SubmarineParts.Set(type, modified)));
            Assert.StartsWith(SubmarineParts.TypeName(type, modified) + " ", SubmarineParts.Name(id));
        }
    }

    [Fact]
    public void ASubmarineIsReadyOnlyWhenItsChangeIsDueAndEveryPartIsThere()
    {
        Assert.Equal(0, Plan("A", [Sub(1, 14, "SSSS")], [Bags(5)]).CountReady()); // Due at rank 15.
        Assert.Equal(1, Plan("A", [Sub(1, 15, "SSSS")], [Bags(5)]).CountReady());
        Assert.Equal(1, Plan("A", [Sub(1, 15, "SSSS"), Sub(2, 15, "SSSS")], [Bags(5)]).CountReady());
        Assert.Equal(0, Plan("A", [Sub(1, 90, "SSUW")], [Bags(11, 14)]).CountReady()); // The Coelacanth bow is not there.
        Assert.Equal(0, Plan("A", [Sub(1, 15, "SSSS")]).CountReady());
    }

    [Fact]
    public void ARefitCanFreeThePartOfAnotherAndTheSmallestChangesGoFirst()
    {
        // The submarine at rank 90 gives its Unkiu bow and Whale bridge to the one at rank 25.
        var parts = new[] { 11, 13, 14 };
        Assert.Equal("Whale hull, Coelacanth bow, Coelacanth bridge", string.Join(", ", parts.Select(SubmarineParts.Name)));
        Assert.Equal(2, Plan("A", [Sub(1, 25, "SSSS"), Sub(2, 90, "SSUW")], [Bags(parts)]).CountReady());
        // One bow and one bridge serve two small changes, or a single larger one.
        SubmarineState[] fleet = [Sub(1, 25, "SSSS"), Sub(2, 25, "SSSW"), Sub(3, 25, "SSUS")];
        Assert.Equal([2, 1, 1], Plan("A", fleet).Refits.Select(sub => sub.Changes[0].Added.Length));
        Assert.Equal(2, Plan("A", fleet, [Bags(5, 10)]).CountReady());
    }

    [Fact]
    public void RanksAwayLooksForTheFirstChangeThatStillNeedsAPart()
    {
        Assert.Equal(5, Plan("A", [Sub(1, 10, "SSSS")]).RanksAway());
        Assert.Equal(0, Plan("A", [Sub(1, 10, "SSSS"), Sub(2, 40, "SSUS")]).RanksAway());
        // Its bow is there, so what is missing is the bridge at rank 25.
        Assert.Equal(15, Plan("A", [Sub(1, 10, "SSSS")], [Bags(5)], full: true, profile: Profile[..3]).RanksAway());
        Assert.Equal(5, Plan("A", [Sub(1, 10, "SSSS")], [Bags(5)]).RanksAway()); // Nothing is missing, so the change itself.
        Assert.Null(Plan("A", [Sub(1, 95, "WSCC")]).RanksAway());
    }

    [Fact]
    public void ARowCountsEveryPartOrOnlyThePickedOne()
    {
        var plan = Plan("A", [Sub(1, 90, "SSUW"), Sub(2, 90, "SSUW")], [Bags(11)]);
        var all = PartNeedRow.Create(plan, null);
        Assert.Equal((5L, 6L, 1L), (all.ToCraft, all.Needed, all.Have));
        var hull = PartNeedRow.Create(plan, 11);
        Assert.Equal((1L, 2L, 1L), (hull.ToCraft, hull.Needed, hull.Have));
        Assert.Equal(0, PartNeedRow.Create(plan, 1).Needed);
    }

    [Theory]
    [InlineData((int)PartNeedSort.ToCraft, "D C B A")]
    [InlineData((int)PartNeedSort.Company, "D A B C")]
    [InlineData((int)PartNeedSort.Needed, "D C B A")]
    [InlineData((int)PartNeedSort.Have, "D A C B")]
    [InlineData((int)PartNeedSort.NextChange, "D A C B")]
    public void NeedsSortWithFavoritesFirst(int sort, string expected)
    {
        PartNeedRow[] rows =
        [
            Row("A", [Sub(1, 15, "SSSS")], [Bags(5)]), // Ready.
            Row("B", [Sub(1, 13, "SSSS"), Sub(2, 13, "SSSS")]),
            Row("C", [Sub(1, 14, "SSSS"), Sub(2, 14, "SSSS"), Sub(3, 14, "SSSS")], [Bags()]),
            Row("D", [Sub(1, 10, "SSSS")]),
        ];
        Assert.Equal(expected, string.Join(" ", PartNeedRow.Order(rows, (PartNeedSort)sort, id => id == Convert.ToHexString("D"u8)).Select(row => row.Plan.Fleet.FreeCompanyTag)));
    }

    [Fact]
    public void AStoreNobodyLookedIntoIsNotZero()
    {
        var plan = Plan("A", [], [Bags(5, 10), Retainer(3), Chest(1)]);
        Assert.Equal((0L, 2L, 1L, 3L), (Stock(plan).Chest, Stock(plan).Bags, Stock(plan).Retainers, Stock(plan).Total));
        Assert.Equal((0L, 1L, 0L), (Stock(plan, 10).Chest, Stock(plan, 10).Bags, Stock(plan, 10).Retainers));
        var bags = Stock(Plan("A", [], [Bags(5)]));
        Assert.Null(bags.Chest);
        Assert.Null(bags.Retainers);
        Assert.Null(Stock(Plan("A", [])).OldestAtUtc);
        Assert.Equal(Seen.AddDays(-3), Stock(plan).OldestAtUtc);
    }

    [Theory]
    [InlineData((int)PartStockSort.Total, "B A C")]
    [InlineData((int)PartStockSort.Company, "A B C")]
    [InlineData((int)PartStockSort.Bags, "B A C")]
    [InlineData((int)PartStockSort.Retainers, "A B C")]
    [InlineData((int)PartStockSort.Chest, "C A B")]
    [InlineData((int)PartStockSort.Seen, "A B C")]
    public void StoresSortByEachColumn(int sort, string expected)
    {
        PartStockRow[] rows =
        [
            Stock(Plan("C", [], [Chest(1)])),
            Stock(Plan("B", [], [Bags(5, 10, 11)])),
            Stock(Plan("A", [], [Bags(5), Retainer(3)])),
        ];
        Assert.Equal(expected, string.Join(" ", PartStockRow.Order(rows, (PartStockSort)sort, _ => false).Select(row => row.Plan.Fleet.FreeCompanyTag)));
    }

    private static PartNeedRow Row(string tag, SubmarineState[] subs, PartObservation[]? sources = null) => PartNeedRow.Create(Plan(tag, subs, sources), null);
    private static PartStockRow Stock(PartPlan plan, int? part = null) => PartStockRow.Create(plan, part);

    internal static PartPlan Plan(string tag, SubmarineState[] subs, PartObservation[]? sources = null, bool full = false, BuildProfileStep[]? profile = null)
        => new PartInventoryPlanner(profile ?? Profile, 149, sources ?? []).Plan(
            new FcState(System.Text.Encoding.UTF8.GetBytes(tag), tag, "Shiva", new HashSet<uint>(), new HashSet<uint>(), subs) { GameFreeCompanyId = 10 }, new(), full);

    internal static SubmarineState Sub(int id, int rank, string build)
        => new([1], id, $"Sub {id}", rank, 0, 100, SubmarineParts.FromCode(build), DateTimeOffset.MinValue, [], false, []);

    internal static PartObservation Bags(params int[] ids)
        => new(10, 0, 100, "Mira", "Shiva", 0, "", ids.ToDictionary(id => id, _ => 1), Seen);
    internal static PartObservation Retainer(int id)
        => new(10, 0, 100, "Mira", "Shiva", 200, "Barnacle", new Dictionary<int, int> { [id] = 1 }, Seen.AddDays(-3));
    internal static PartObservation Chest(int tab, params int[] ids)
        => new(10, tab, 0, "", "", 0, "", ids.ToDictionary(id => id, _ => 1), Seen);
}
