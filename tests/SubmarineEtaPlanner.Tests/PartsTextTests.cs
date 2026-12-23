using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class PartsTextTests
{
    [Fact]
    public void CountsReadAsWords()
    {
        Assert.Equal("1 Whale bridge", PartsText.Parts(1, 10));
        Assert.Equal("3 Modified Shark hulls", PartsText.Parts(3, 23));
        Assert.Equal("Now", PartsText.When(0));
        Assert.Equal("Now", PartsText.When(-4));
        Assert.Equal("In 1 rank", PartsText.When(1));
        Assert.Equal("In 12 ranks", PartsText.When(12));
    }

    [Fact]
    public void LongListsOfFcsNameTheFirstOnes()
    {
        Assert.Equal("A", PartsText.Names(["A"]));
        Assert.Equal("A, B and C", PartsText.Names(["A", "B", "C"]));
        Assert.Equal("A, B and 2 more", PartsText.Names(["A", "B", "C", "D"]));
    }

    [Fact]
    public void ReadySubmarinesNameTheFcWithTheMostFirst()
    {
        Assert.Null(PartsText.Ready([Row("A", [Sub(1, 14)])]));
        Assert.Equal("1 submarine can be refitted with parts you already have: A.", PartsText.Ready([Row("A", [Sub(1, 15)], Bags(1))]));
        Assert.Equal("3 submarines can be refitted with parts you already have: B and A.",
            PartsText.Ready([Row("A", [Sub(1, 15)], Bags(1)), Row("B", [Sub(1, 15), Sub(2, 15)], Bags(2))]));
    }

    [Fact]
    public void OnlyFcsThatNeedAPartAreAskedAbout()
    {
        Assert.Null(PartsText.Unseen([Plan("A", [Sub(1, 14)], Bags(0)), Plan("B", [Sub(1, 90, "SSUS")])]));
        Assert.Equal("The storage of A was never seen, so this FC may need less.", PartsText.Unseen([Plan("A", [Sub(1, 14)])]));
        Assert.Equal("The storage of A and B was never seen, so these FCs may need less.",
            PartsText.Unseen([Plan("A", [Sub(1, 14)]), Plan("B", [Sub(1, 14)])]));
        // A plan by name cannot have any storage, so nothing can be done about it.
        Assert.Null(PartsText.Unseen([Plan("A", [Sub(1, 14)], gameId: null)]));
    }

    [Fact]
    public void AnFcThatCouldNotBeCountedIsNamed()
    {
        Assert.Null(PartsText.Unplanned([Plan("A", [Sub(1, 14)])]));
        Assert.Equal("A is not fully counted. Open the row to see why.", PartsText.Unplanned([Plan("A", [Sub(1, 0)])]));
        Assert.Equal("A and B are not fully counted. Open the row to see why.",
            PartsText.Unplanned([Plan("A", [Sub(1, 0)]), Plan("B", []) with { WaitingForTracker = true }]));
    }

    [Fact]
    public void AnOpenRowSaysWhatCanBeDoneAndWhatIsMissing()
    {
        Assert.Equal("1 submarine can be refitted with parts you already have. 1 part to craft.",
            PartsText.About(Row("A", [Sub(1, 15), Sub(2, 15)], Bags(1))));
        Assert.Equal("Every part for this is there already.", PartsText.About(Row("A", [Sub(1, 14)], Bags(1))));
        Assert.Equal("1 part to craft. Its storage was never seen, so it may need less.", PartsText.About(Row("A", [Sub(1, 14)])));
        Assert.Equal("1 part to craft. This is a plan by name, so it has no storage yet.",
            PartsText.About(PartNeedRow.Create(Plan("A", [Sub(1, 14)], gameId: null), null)));
        Assert.StartsWith("SubmarineTracker does not list this FC's submarines",
            PartsText.About(PartNeedRow.Create(Plan("A", []) with { WaitingForTracker = true }, null)));
    }

    [Fact]
    public void SourcesAreNamedByWhereAPlayerFindsThem()
    {
        Assert.Equal("FC chest, tab 3", PartsText.Source(Chest(3, 1)));
        Assert.Equal("Bags of Mira", PartsText.Source(Bags(1)));
        Assert.Equal("Barnacle, retainer of Mira", PartsText.Source(Retainer(1)));
        Assert.Equal("No submarine parts", PartsText.Contents(new Dictionary<int, int>()));
        Assert.Equal("2 Unkiu bows, 1 Whale bridge", PartsText.Contents(new Dictionary<int, int> { [10] = 1, [5] = 2 }));
    }

    [Fact]
    public void PartsThatNeedNoCraftingSayWhereTheyAre()
    {
        var plan = Plan("A", [Sub(1, 14), Sub(2, 14)], Bags(1), Chest(2, 3));
        Assert.Equal("3 in the FC chest, tab 2, 1 in the bags of Mira", PartsText.Where(plan, Bow(plan)));
        plan = Plan("A", [Sub(1, 14)], Bags(1), Chest(1, 5), Chest(2, 4), Retainer(2));
        Assert.Equal("5 in the FC chest, tab 1, 4 in the FC chest, tab 2, 2 more places", PartsText.Where(plan, Bow(plan)));
        plan = Plan("A", [Sub(1, 14)]);
        Assert.Null(PartsText.Where(plan, Bow(plan)));
        // The Unkiu bow of the first submarine is free when the second one asks for it.
        plan = new PartInventoryPlanner([new(1, 14, "SSUS"), new(15, 24, "SSSS"), new(25, 999, "SSUS")], 149, [])
            .Plan(Fleet("A", [Sub(1, 15, "SSUS"), Sub(2, 25)], 10), new(), false);
        Assert.Equal("1 coming off other submarines", PartsText.Where(plan, Bow(plan)));
    }

    [Fact]
    public void TheCopiedListCanNameTheFcs()
    {
        PartPlan[] plans = [Plan("A", [Sub(1, 14), Sub(2, 14)], Bags(1)), Plan("B", [Sub(1, 14)])];
        Assert.Equal(Lines("2 parts to craft for the next change", "2 × Unkiu bow", "* Storage never seen, so B may need less."),
            PartsText.Copy(plans, "for the next change", withFcs: false));
        Assert.Equal(Lines("2 parts to craft for the next change", "2 × Unkiu bow (A 1, B 1*)", "* Storage never seen, so B may need less."),
            PartsText.Copy(plans, "for the next change", withFcs: true));
        Assert.Equal(Lines("0 parts to craft for the next change", "Not fully counted: A."),
            PartsText.Copy([Plan("A", [Sub(1, 0)], Bags(1))], "for the next change", withFcs: true));
    }

    [Fact]
    public void FcsWithTheSameTagStayApart()
    {
        FcState[] fleets =
        [
            Fleet("SEA", [], 1), Fleet("SEA", [], 2) with { World = "Odin" },
            Fleet("DUO", [], 3), Fleet("DUO", [], 4), Fleet("ONE", [], 5), Fleet("", [], null),
        ];
        // Distinct ids, as two FCs never share one.
        fleets = fleets.Select((fleet, index) => fleet with { FcId = [(byte)index] }).ToArray();
        Assert.Equal(["SEA - Shiva", "SEA - Odin", "DUO - Shiva (3)", "DUO - Shiva (4)", "ONE", " - Shiva"],
            PartsText.Labels(fleets).OrderBy(pair => pair.Key).Select(pair => pair.Value));
    }

    private static string Lines(params string[] lines) => string.Join(Environment.NewLine, lines);
    private static PartBalance Bow(PartPlan plan) => plan.Parts.Single(part => part.PartId == 5);
    private static PartNeedRow Row(string tag, SubmarineState[] subs, params PartObservation[] sources) => PartNeedRow.Create(Plan(tag, subs, sources), null);
    private static PartPlan Plan(string tag, SubmarineState[] subs, params PartObservation[] sources) => Plan(tag, subs, 10, sources);
    private static PartPlan Plan(string tag, SubmarineState[] subs, ulong? gameId, params PartObservation[] sources)
        => new PartInventoryPlanner([new(1, 14, "SSSS"), new(15, 999, "SSUS")], 149, sources).Plan(Fleet(tag, subs, gameId), new(), false);

    private static FcState Fleet(string tag, SubmarineState[] subs, ulong? gameId)
        => new(System.Text.Encoding.UTF8.GetBytes(tag), tag, "Shiva", new HashSet<uint>(), new HashSet<uint>(), subs) { GameFreeCompanyId = gameId };

    private static SubmarineState Sub(int id, int rank, string build = "SSSS") => PartBoardTests.Sub(id, rank, build);
    private static PartObservation Bags(int bows) => PartBoardTests.Bags() with { Counts = Bows(bows) };
    private static PartObservation Chest(int tab, int bows) => PartBoardTests.Chest(tab) with { Counts = Bows(bows) };
    private static PartObservation Retainer(int bows) => PartBoardTests.Retainer(5) with { Counts = Bows(bows) };
    private static Dictionary<int, int> Bows(int count) => count == 0 ? [] : new() { [5] = count };
}
