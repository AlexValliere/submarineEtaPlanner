using System.Globalization;
using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class PlannerTimeTests
{
    private static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");

    [Theory]
    [InlineData(0, 0, 1, "<1m")]
    [InlineData(0, 0, 59, "<1m")]
    [InlineData(0, 1, 0, "1m")]
    [InlineData(0, 59, 59, "59m")]
    [InlineData(1, 0, 0, "1h 00m")]
    [InlineData(23, 23, 0, "23h 23m")]
    [InlineData(24, 5, 0, "24h 05m")]
    [InlineData(47, 59, 59, "47h 59m")]
    [InlineData(48, 0, 0, "2d 0h")]
    [InlineData(100, 30, 0, "4d 4h")]
    [InlineData(0, 0, 0, "now")]
    [InlineData(-3, 0, 0, "now")]
    public void CountdownRoundsDownAndSwitchesToDaysAfterTwo(int hours, int minutes, int seconds, string expected)
        => Assert.Equal(expected, PlannerTime.Left(new TimeSpan(hours, minutes, seconds)));

    [Theory]
    [InlineData(13, 23, "13d 23h")]
    [InlineData(14, 0, "14 days")]
    [InlineData(44, 23, "44 days")]
    public void AWaitOfWeeksIsRoundedToDays(int days, int hours, string expected)
        => Assert.Equal(expected, PlannerTime.LeftAbout(new TimeSpan(days, hours, 0, 0)));

    [Fact]
    public void AStampAlwaysSaysWhichDay()
        => Assert.Equal("23 Dec 2026 00:18", PlannerTime.Stamp(new DateTimeOffset(2026, 12, 22, 23, 18, 0, TimeSpan.Zero), Paris));

    [Fact]
    public void WhenUsesTheLocalCalendarDay()
    {
        var now = new DateTimeOffset(2026, 9, 5, 16, 0, 0, TimeSpan.Zero); // Saturday, 18:00 in Paris.
        Assert.Equal("18:20", PlannerTime.When(now.AddMinutes(20), now, Paris));
        Assert.Equal("Sun 00:44", PlannerTime.When(now.AddHours(6).AddMinutes(44), now, Paris));
        Assert.Equal("Fri 17:59", PlannerTime.When(now.AddDays(6).AddMinutes(-1), now, Paris));
        // The same weekday a week later would be ambiguous.
        Assert.Equal("12 Sep", PlannerTime.When(now.AddDays(7), now, Paris));
        Assert.Equal("4 Sep", PlannerTime.When(now.AddDays(-1), now, Paris));
    }

    [Fact]
    public void AnotherYearIsAlwaysSpelledOut()
    {
        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("29 Dec", PlannerTime.When(now.AddDays(7), now, TimeZoneInfo.Utc));
        Assert.Equal("1 Jan 2027", PlannerTime.When(now.AddDays(10), now, TimeZoneInfo.Utc));
        // Midnight has passed in Paris, but not in UTC.
        var turn = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);
        Assert.Equal("10 Jan", PlannerTime.Day(turn.AddDays(9), turn, Paris));
    }

    [Fact]
    public void RangeDropsWhatWouldBeRepeated()
    {
        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        string? Range(int from, int to) => PlannerTime.Range(now.AddDays(from), now.AddDays(to), now, TimeZoneInfo.Utc);
        Assert.Null(Range(20, 20));
        Assert.Null(PlannerTime.Range(now.AddDays(20), now.AddDays(20).AddHours(3), now, TimeZoneInfo.Utc));
        Assert.Equal("1 Jan to 6 Jan 2027", Range(10, 15));
        Assert.Equal("29 Dec to 1 Jan 2027", Range(7, 10));
        Assert.Equal("Wed 12:00 to 29 Dec", Range(1, 7));
        Assert.Equal("30 Dec 2027 to 1 Jan 2028", Range(373, 375));
    }

    [Fact]
    public void ClockChangesMoveTheClockButNotTheCountdown()
    {
        var spring = new DateTimeOffset(2026, 3, 29, 0, 30, 0, TimeSpan.Zero);
        Assert.Equal("03:15", PlannerTime.When(spring.AddMinutes(45), spring, Paris));
        Assert.Equal("45m", PlannerTime.Left(spring.AddMinutes(45) - spring));
        var autumn = new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero);
        Assert.Equal("Sun 25 Oct 2026 02:30 +02:00", PlannerTime.Exact(autumn, Paris));
        Assert.Equal("Sun 25 Oct 2026 02:30 +01:00", PlannerTime.Exact(autumn.AddHours(1), Paris));
    }

    [Fact]
    public void DatesDoNotFollowTheSystemLanguage()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            // The interface is in English. A French weekday or a Thai year in the middle of it would only confuse.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
            var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
            Assert.Equal("Wed 12:00", PlannerTime.When(now.AddDays(1), now, TimeZoneInfo.Utc));
            Assert.Equal("22 Jan 2027", PlannerTime.Day(now.AddMonths(1), now, TimeZoneInfo.Utc));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(-5, "just now")]
    [InlineData(59, "just now")]
    [InlineData(60, "1m ago")]
    [InlineData(3_600, "1h ago")]
    [InlineData(90_000, "1d ago")]
    public void AgeUsesOneUnit(int seconds, string expected) => Assert.Equal(expected, PlannerTime.Ago(TimeSpan.FromSeconds(seconds)));
}
