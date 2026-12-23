using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.CompactInterfaceTests;

namespace SubmarineEtaPlanner.Tests;

public sealed class ReturnTimelineTests
{
    private static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");

    // Zero or less is a submarine that is ready, anything else the hours until it is back.
    private static FleetVisit Of(string tag, params double[] hours)
    {
        var fleet = Fleet(hours.Select((hour, index) => Sub(index + 1, hour <= 0 ? OperationalState.ReadyToCollect : OperationalState.Underway)).ToArray(),
            hours.Select(hour => Now.AddHours(hour)).ToArray());
        return Visit(fleet with { State = fleet.State with { FreeCompanyTag = tag } });
    }

    private static FleetVisit Paused(string tag)
    {
        var fleet = Fleet([Sub(1, OperationalState.Idle, EffectiveSubmarineRole.Paused)], [DateTimeOffset.MinValue]);
        return Visit(fleet with { State = fleet.State with { FreeCompanyTag = tag } });
    }

    private static string Tag(FleetVisit visit) => visit.Fleet.State.FreeCompanyTag;

    [Fact]
    public void AnyChosenTimeSplitsTheRowsIntoFinishedAboveAndWaitingBelow()
    {
        var rows = ReturnTimeline.Order([Paused("IDLE"), Of("LONG", -1, 30), Of("SOON", 2, 3), Of("ONE", -1), Of("MID", 1, 9), Of("TWO", -1, -2)]);
        Assert.Equal(["TWO", "ONE", "SOON", "MID", "LONG", "IDLE"], rows.Select(Tag));
        foreach (var hours in new double[] { 0, 2.5, 3, 9, 29, 30, 60 })
        {
            var at = Now.AddHours(hours);
            var finished = rows.TakeWhile(visit => ReturnTimeline.CompleteAt(visit, at)).Count();
            Assert.Equal(rows.Count(visit => ReturnTimeline.CompleteAt(visit, at)), finished);
            Assert.Equal(finished, ReturnTimeline.At(rows, at).Complete);
        }
    }

    [Fact]
    public void ARoundCountsWhatIsReadyAndWhatIsBackByThen()
    {
        FleetVisit[] visits = [Of("A", -1, 2, 8), Of("B", 3, 3.1), Of("C", 20), Paused("D")];
        var now = ReturnTimeline.At(visits, Now);
        Assert.Equal((1, 1, 0), (now.Submarines, now.Companies, now.Complete));
        // A return counts at the exact moment it is due.
        Assert.Equal(2, ReturnTimeline.At(visits, Now.AddHours(2)).Submarines);
        Assert.Equal(1, ReturnTimeline.At(visits, Now.AddHours(2).AddTicks(-1)).Submarines);
        var later = ReturnTimeline.At(visits, Now.AddHours(8));
        Assert.Equal((5, 2, 2), (later.Submarines, later.Companies, later.Complete));
        // A paused FC has nothing to collect, so it never counts as finished.
        var end = ReturnTimeline.At(visits, Now.AddDays(3));
        Assert.Equal((6, 3, 3, null, 0), (end.Submarines, end.Companies, end.Complete, end.NextAt, end.NextCount));
    }

    [Fact]
    public void SteppingVisitsEveryReturnBothWaysAndAddsWhatItPromised()
    {
        FleetVisit[] visits = [Of("A", -1, .9, 1, 8), Of("B", .8, 8.01), Of("C", 20.4)];
        var stops = new List<DateTimeOffset>();
        var round = ReturnTimeline.At(visits, Now);
        Assert.Null(round.PreviousAt);
        while (round.NextAt is { } next)
        {
            var after = ReturnTimeline.At(visits, next);
            Assert.Equal(round.Submarines + round.NextCount, after.Submarines);
            Assert.Equal(stops.Count == 0 ? null : stops[^1], after.PreviousAt);
            stops.Add(next);
            round = after;
        }
        // 48 minutes, 54 minutes and an hour all count by the hour. Eight hours and 36 seconds needs the next quarter.
        Assert.Equal([1, 8, 8.25, 20.5], stops.Select(stop => (stop - Now).TotalHours));
        Assert.Equal(7, round.Submarines);
    }

    [Fact]
    public void ChosenTimesAreQuarterHoursInTheFuture()
    {
        var now = Now.AddMinutes(4);
        Assert.Null(ReturnTimeline.Snap(now, now));
        Assert.Null(ReturnTimeline.Snap(now.AddMinutes(3), now));
        Assert.Equal(Now.AddMinutes(15), ReturnTimeline.Snap(now.AddMinutes(4), now));
        Assert.Equal(Now.AddMinutes(30), ReturnTimeline.Snap(Now.AddMinutes(37), now));
        Assert.Equal(Now, ReturnTimeline.RoundUp(Now));
        Assert.Equal(Now.AddMinutes(15), ReturnTimeline.RoundUp(Now.AddTicks(1)));
        // Nepal is 45 minutes off the hour, which is still a whole number of quarters.
        Assert.Equal(0, ReturnTimeline.RoundUp(now).ToOffset(new(5, 45, 0)).Minute % 15);
    }

    [Theory]
    [InlineData(3, 12)]
    [InlineData(11.7, 12)]
    [InlineData(11.9, 24)]
    [InlineData(24, 36)]
    [InlineData(34, 36)]
    [InlineData(50, 72)]
    [InlineData(200, 72)]
    public void TheAxisIsTheShortestThatHoldsTheLastReturn(double last, double expected)
        => Assert.Equal(expected, ReturnTimeline.Span([Of("A", -1), Of("B", 1, last)], Now).TotalHours);

    [Fact]
    public void TheAxisStillHasALengthWithNothingUnderWay()
        => Assert.Equal(12, ReturnTimeline.Span([Of("A", -1), Paused("B")], Now).TotalHours);

    [Fact]
    public void MarksAreRoundLocalHoursWithTheWeekdayAtMidnight()
    {
        var now = new DateTimeOffset(2026, 12, 22, 21, 50, 0, TimeSpan.Zero); // Tuesday, 22:50 in Paris.
        var ticks = ReturnTimeline.Ticks(now, TimeSpan.FromHours(36), 9, Paris);
        Assert.Equal(["Wed", "06:00", "12:00", "18:00", "Thu", "06:00"], ticks.Select(tick => tick.Label));
        Assert.Equal(["Wed", "Thu"], ticks.Where(tick => tick.Midnight).Select(tick => tick.Label));
        Assert.All(ticks, tick => Assert.True(tick.At > now && tick.At <= now.AddHours(36)));
        Assert.Equal(12, ReturnTimeline.Ticks(now, TimeSpan.FromHours(12), 12, Paris).Count);
        Assert.Equal(["Wed", "12:00", "Thu"], ReturnTimeline.Ticks(now, TimeSpan.FromHours(36), 3, Paris).Select(tick => tick.Label));
    }

    [Theory]
    [InlineData(10, 25, 25)] // Clocks go back on Sunday 25 October: the day lasts 25 hours.
    [InlineData(3, 29, 23)]
    public void MarksFollowTheClockThroughAChange(int month, int day, int hours)
    {
        var now = new DateTimeOffset(2026, month, day - 1, 20, 0, 0, TimeSpan.Zero);
        var ticks = ReturnTimeline.Ticks(now, TimeSpan.FromHours(36), 9, Paris);
        var midnights = ticks.Where(tick => tick.Midnight).ToArray();
        Assert.Equal(["Sun", "Mon"], midnights.Select(tick => tick.Label));
        Assert.Equal(hours, (midnights[1].At - midnights[0].At).TotalHours);
        Assert.All(ticks, tick => Assert.Equal(tick.Midnight ? "00:00" : tick.Label, TimeZoneInfo.ConvertTime(tick.At, Paris).ToString("HH:mm")));
        Assert.Equal(ticks.OrderBy(tick => tick.At), ticks);
    }

    [Fact]
    public void ReturnsAtTheSameClockTimeTwiceKeepTheirRealOrder()
    {
        var now = new DateTimeOffset(2026, 10, 25, 0, 0, 0, TimeSpan.Zero);
        var visit = Visit(Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Underway)], [now.AddMinutes(90), now.AddMinutes(30)]), now: now);
        Assert.Equal([2L, 1L], visit.Slots.Select(slot => slot.Submarine.SubmarineId));
        Assert.Equal(["02:30", "02:30"], visit.Slots.Select(slot => PlannerTime.When(slot.Return.ReturnAtUtc!.Value, now, Paris)));
        Assert.Equal(1, ReturnTimeline.At([visit], now.AddMinutes(30)).Submarines);
    }

    [Fact]
    public void MarkersThatWouldOverlapAreJoined()
    {
        Assert.Empty(ReturnTimeline.Cluster([], 14));
        Assert.Equal([(0, 1)], ReturnTimeline.Cluster([5], 14));
        // Neighbours join, whatever the distance to the first of them. A gap of exactly the limit does not overlap.
        Assert.Equal([(0, 3), (3, 1), (4, 1)], ReturnTimeline.Cluster([0, 10, 23, 37, 60], 14));
    }
}
