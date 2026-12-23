using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class FcBalanceListTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    private static readonly FcBalanceRow[] Rows =
    [
        Row(1, "BRNE", wallet: 300, chest: 100, walletAge: 1, chestAge: 9),
        Row(2, "ANCR", wallet: 50, chest: 900, walletAge: 5, chestAge: 2),
        Row(3, "CORL", wallet: 700, chest: null, walletAge: 3),
        Row(4, "DRFT", wallet: null, chest: null),
    ];

    [Theory]
    [InlineData(BalanceSort.Total, "ANCR CORL BRNE DRFT")]
    [InlineData(BalanceSort.Company, "ANCR BRNE CORL DRFT")]
    [InlineData(BalanceSort.Characters, "CORL BRNE ANCR DRFT")]
    [InlineData(BalanceSort.Chest, "ANCR BRNE CORL DRFT")]
    [InlineData(BalanceSort.Seen, "DRFT BRNE ANCR CORL")]
    internal void EveryHeadingSortsAndUnseenGilComesLast(BalanceSort sort, string expected)
        => Assert.Equal(expected, string.Join(' ', FcBalanceRow.Order(Rows, sort, _ => false).Select(row => row.State.FreeCompanyTag)));

    [Fact]
    public void FavoritesStayOnTop()
        => Assert.Equal("DRFT", FcBalanceRow.Order(Rows, BalanceSort.Total, id => id == "04")[0].State.FreeCompanyTag);

    [Fact]
    public void AHeldOrderSurvivesNewTotalsAndLetsFavoritesMove()
    {
        string[] held = ["01", "03", "02"];
        string Tags(Func<string, bool> favorite) => string.Join(' ', FcBalanceRow.Order(Rows, BalanceSort.Total, favorite, held).Select(row => row.State.FreeCompanyTag));
        Assert.Equal("BRNE CORL ANCR DRFT", Tags(_ => false));
        Assert.Equal("ANCR BRNE CORL DRFT", Tags(id => id == "02"));
    }

    [Fact]
    public void TheOldestCountDecidesTheAge()
    {
        Assert.Equal(Now.AddDays(-9), Rows[0].OldestAtUtc);
        Assert.Equal(Now.AddDays(-5), Rows[1].OldestAtUtc);
        Assert.Equal(Now.AddDays(-3), Rows[2].OldestAtUtc);
        Assert.Null(Rows[3].OldestAtUtc);
    }

    [Fact]
    public void MissingGilComesWithTheWayToCountIt()
    {
        Assert.Equal("There may be more: open the FC chest of 2 FCs and log in on a character of 1 FC to count that gil too.", FcBalanceRow.Missing(Rows));
        Assert.Equal("There may be more: open the FC chest of 1 FC to count that gil too.", FcBalanceRow.Missing(Rows[..3]));
        Assert.Null(FcBalanceRow.Missing(Rows[..2]));
        // A character that was left out on purpose is not missing.
        var left = Rows[0] with { Balance = Rows[0].Balance with { Characters = [Rows[0].Balance.Characters[0] with { IncludeInTotals = false }] } };
        Assert.Null(FcBalanceRow.Missing([left]));
    }

    private static FcBalanceRow Row(byte id, string tag, long? wallet, long? chest, int walletAge = 0, int chestAge = 0)
        => new(new FcState([id], tag, "World", new HashSet<uint>(), new HashSet<uint>(), []),
            new FcGilBalance(id,
                wallet is { } gil ? [new(id, id, "Ada", "World", gil, Now.AddDays(-walletAge), false)] : [],
                chest is { } stored ? new(id, stored, Now.AddDays(-chestAge)) : null));
}
