using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.CompactInterfaceTests;

namespace SubmarineEtaPlanner.Tests;

public sealed class LevelingFleetTests
{
    private static SubmarineOperationalProjection Leveler(long id, int rank, int? days, int voyages = 5,
        OperationalState state = OperationalState.Underway)
        => Sub(id, state, EffectiveSubmarineRole.Leveling) with
        {
            Rank = rank, VoyagesRemaining = voyages, TargetEtaAtUtc = days is { } count ? Now.AddDays(count) : null,
        };

    private static FcOperationalProjection Forecast(byte id, string tag, int? days, params SubmarineOperationalProjection[] subs)
    {
        var fleet = Fleet(subs, subs.Select(sub => sub.State == OperationalState.Underway ? Now.AddHours(sub.SubmarineId) : Now.AddHours(-1)).ToArray(), id);
        return fleet with
        {
            State = fleet.State with { FreeCompanyTag = tag },
            RoleSummary = new(subs.Count(sub => sub.IsLeveling), subs.Count(sub => sub.EffectiveRole == EffectiveSubmarineRole.Farming),
                subs.Count(sub => sub.EffectiveRole == EffectiveSubmarineRole.Paused)),
            Result = new EtaResult([id], tag, Now, 90, SimulationMode.Fleet,
                subs.Select(sub => new PerSubEtaResult(sub.SubmarineId, sub.Name, sub.Rank, 90, Now, TimeSpan.Zero, sub.VoyagesRemaining, "SSSS", [], [], [], [],
                    CalculationStatus.Complete, null) { IncludedInLevelingTarget = sub.IsLeveling }).ToArray(),
                Now, 0, [], [], [], CalculationStatus.Complete, null),
            CompletionP50AtUtc = days is { } count ? Now.AddDays(count) : null,
        };
    }

    private static LevelingFleet Level(FcOperationalProjection fleet) => LevelingFleet.Create(Visit(fleet))!;

    [Fact]
    public void TheSlowestSubmarineComesFirstAndTheOthersStayApart()
    {
        var fleet = Level(Forecast(1, "MIST", 9, Leveler(1, 71, 6), Sub(2, OperationalState.Underway), Leveler(3, 66, 9), Leveler(4, 66, 8)));
        Assert.Equal([3L, 4L, 1L], fleet.Leveling.Select(slot => slot.Submarine.SubmarineId));
        Assert.Equal(2, Assert.Single(fleet.Others).Submarine.SubmarineId);
        Assert.Equal(15, fleet.VoyagesLeft);
        Assert.Equal("15 voyages left, and Sub 3 gets there last.", fleet.Summary());
    }

    [Fact]
    public void SubmarinesStillToBeBuiltCountAndCanBeTheLast()
    {
        var fleet = Forecast(1, "FOAM", 20, Leveler(1, 71, 6), Leveler(2, 66, 9)) with
        {
            NewSubmarines = [new(3, Now, Now.AddDays(18), 30), new(4, Now.AddDays(2), Now.AddDays(20), 31)],
        };
        var level = Level(fleet);
        Assert.Equal([3, 4], level.ToBuild.Select(item => item.Number));
        Assert.Equal([2L, 1L], level.Leveling.Select(slot => slot.Submarine.SubmarineId));
        Assert.Equal(71, level.VoyagesLeft);
        Assert.Equal("71 voyages left, and Submarine 4 (not built yet) gets there last.", level.Summary());
        // Without a date for everybody nobody can be called the last.
        Assert.Equal("71 voyages left.",
            Level(fleet with { NewSubmarines = [.. fleet.NewSubmarines.Select(item => item with { ReadyAtUtc = null })] }).Summary());
    }

    [Fact]
    public void AnFcWithoutLevelingSubmarinesIsNotListed()
    {
        Assert.Null(LevelingFleet.Create(Visit(Forecast(1, "TIDE", null, Sub(1, OperationalState.Underway), Sub(2, OperationalState.Idle, EffectiveSubmarineRole.Paused)))));
    }

    [Fact]
    public void FcsAreOrderedByFavoriteThenByWhenTheyCanFarm()
    {
        FcOperationalProjection[] fleets =
        [
            Forecast(1, "Late", 40, Leveler(1, 30, 40)),
            Forecast(2, "Unknown", null, Leveler(1, 80, null)),
            Forecast(3, "Soon", 4, Leveler(1, 85, 4)),
            Forecast(4, "There", null, Leveler(1, 95, null)),
            Forecast(5, "Star", 60, Leveler(1, 10, 60)),
            Forecast(6, "Farming", null, Sub(1, OperationalState.Underway)),
        ];
        Assert.Equal(["Star", "There", "Soon", "Late", "Unknown"],
            LevelingFleet.Order(fleets.Select(fleet => Visit(fleet)), visit => visit.Fleet.State.FreeCompanyTag == "Star").Select(fleet => fleet.Fleet.State.FreeCompanyTag));
    }

    [Fact]
    public void OnlyLevelingSubmarinesCountAsReady()
    {
        var fleet = Level(Forecast(1, "FOAM", 9, Leveler(1, 40, 9, state: OperationalState.ReadyToCollect), Leveler(2, 41, 8, state: OperationalState.ReturnDue),
            Leveler(3, 42, 7), Sub(4, OperationalState.ReadyToCollect)));
        Assert.Equal((1, 1), (fleet.ReadyCount, fleet.CheckCount));
    }

    [Fact]
    public void SummarySaysWhatIsLeftAndForWhom()
    {
        Assert.Equal("1 voyage left.", Level(Forecast(1, "A", 3, Leveler(1, 89, 3, voyages: 1))).Summary());
        // Nobody is last when both arrive together.
        Assert.Equal("10 voyages left.", Level(Forecast(1, "A", 3, Leveler(1, 80, 3), Leveler(2, 81, 3))).Summary());
        Assert.Equal("5 voyages left. 1 of 2 reached rank 90.", Level(Forecast(1, "A", 3, Leveler(1, 80, 3), Leveler(2, 90, null, 0))).Summary());
        Assert.Equal("10 voyages left, and Sub 2 gets there last. 1 of 3 reached rank 90.",
            Level(Forecast(1, "A", 9, Leveler(1, 90, null, 0), Leveler(2, 70, 9), Leveler(3, 71, 8))).Summary());
        // The date of one that is there already does not stand in for a missing one.
        Assert.Equal("5 voyages left. 1 of 2 reached rank 90.", Level(Forecast(1, "A", 9, Leveler(1, 90, 1, 0), Leveler(2, 70, 9))).Summary());
        Assert.Equal("10 voyages left. 1 of 3 reached rank 90.",
            Level(Forecast(1, "A", 9, Leveler(1, 90, 1, 0), Leveler(2, 70, 9), Leveler(3, 71, null))).Summary());
        Assert.Equal("Rank 90 reached. This submarine can start farming.", Level(Forecast(1, "A", null, Leveler(1, 90, null, 0))).Summary());
        var undated = Forecast(1, "A", null, Leveler(1, 80, null));
        Assert.Equal("No date for rank 90 yet.", Level(undated with { Result = null }).Summary());
    }

    [Fact]
    public void VoyagesLeftIsUnknownWhileAnyVoyageOrForecastIs()
    {
        var known = Forecast(1, "A", 9, Leveler(1, 70, 9), Leveler(2, 71, 8));
        Assert.Equal(10, Level(known).VoyagesLeft);
        var result = known.Result!;
        Assert.Null(Level(known with { Result = result with { Status = CalculationStatus.Partial } }).VoyagesLeft);
        var syncing = known with { Result = result with { PerSubResults = [result.PerSubResults[0] with { CurrentVoyageUnknown = true }, result.PerSubResults[1]] } };
        Assert.Null(Level(syncing).VoyagesLeft);
        Assert.Equal("Sub 1 gets there last.", Level(syncing).Summary());
    }

    [Theory]
    [InlineData(90, 400, "1 25 50 75 90")]
    [InlineData(90, 150, "1 25 50 90")]
    [InlineData(90, 60, "1 90")]
    [InlineData(110, 400, "1 25 50 75 110")]
    [InlineData(20, 400, "1 20")]
    [InlineData(1, 400, "1")]
    public void RankMarksKeepBothEndsAndLeaveRoomForLabels(int target, float width, string expected)
        => Assert.Equal(expected, string.Join(" ", LevelingFleet.RankMarks(target, width, 40)));
}
