using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.IncomeProjectionTestData;

namespace SubmarineEtaPlanner.Tests;

public sealed class IncomeTextTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(7.4, "7")]
    [InlineData(999, "999")]
    [InlineData(1_000, "1.00k")]
    [InlineData(9_996, "10.0k")]
    [InlineData(99_960, "100k")]
    [InlineData(276_400, "276k")]
    [InlineData(999_400, "999k")]
    [InlineData(999_600, "1.00m")]
    [InlineData(2_510_000, "2.51m")]
    [InlineData(918_000_000, "918m")]
    [InlineData(999_999_999, "1.00b")]
    [InlineData(4_000_000_000_000, "4,000b")]
    public void AmountsKeepThreeDigits(double gil, string expected)
        => Assert.Equal(expected, Text(() => IncomeText.About((decimal)gil)));

    [Fact]
    public void ManyFcsBecomeACount()
    {
        Assert.Equal("", IncomeText.Names([]));
        Assert.Equal("LEVI", IncomeText.Names(["LEVI"]));
        Assert.Equal("LEVI and REEF", IncomeText.Names(["LEVI", "REEF"]));
        Assert.Equal("3 FCs", IncomeText.Names(["LEVI", "REEF", "TIDE"]));
        Assert.Equal("LEVI, REEF and TIDE", IncomeText.Names(["LEVI", "REEF", "TIDE"], 3));
    }

    [Fact]
    public void ALateFirstReturnIsNamedBecauseTheAverageStartsThere()
    {
        var summary = new IncomeSummaryMetrics(1_000_000, 10, 100_000, 10, 100_000, 1);
        var year = TimeSpan.FromDays(365);
        Assert.EndsWith("The first return in that time was on 11 Sep.", Text(() => IncomeText.Earned(summary, Now, year, Now.AddDays(-10), TimeZoneInfo.Utc)));
        Assert.EndsWith("before fuel and repairs.", Text(() => IncomeText.Earned(summary, Now, year, Now.AddDays(-364), TimeZoneInfo.Utc)));
        Assert.EndsWith("before fuel and repairs.", Text(() => IncomeText.Earned(summary, Now, null, Now.AddDays(-10), TimeZoneInfo.Utc)));
    }

    [Fact]
    public void ReturnsWithoutSalvageAreSaidSo()
    {
        var summary = new IncomeSummaryMetrics(0, 0, 0, 0, 0, 1) { RecordedReturnCount = 3 };
        Assert.Equal("3 returns, none with salvage.", IncomeText.Earned(summary, Now, null, Now));
    }

    [Fact]
    public void TheForecastAddsUpTheDailyRateAndNamesWhatIsMissing()
    {
        var full = new IncomeProjectionTotals(200_000, 4, 4);
        Assert.Equal("That makes 6.00m in 30 days and 73.0m in a year, before fuel and repairs. The same submarines earned 190k a day over the last 90 days.",
            Text(() => IncomeText.Expected(full, 190_000)));
        Assert.DoesNotContain("earned", IncomeText.Expected(full, null));
        Assert.Null(IncomeText.NotEstimated(full));
        Assert.Equal("1 of 4 farming submarines has no estimate yet and is not counted.", IncomeText.NotEstimated(new(200_000, 3, 4)));
        Assert.Equal("2 of 4 farming submarines have no estimate yet and are not counted.", IncomeText.NotEstimated(new(200_000, 2, 4)));

        var none = new IncomeProjectionTotals(null, 0, 4);
        Assert.Equal("An estimate needs 10 returns on the same route with the same stats, within 90 days.", IncomeText.Expected(none, null));
        Assert.Null(IncomeText.NotEstimated(none));
    }

    [Fact]
    public void PastAndForecastDescribeTheSameSubmarines()
    {
        SubmarineState Recorded(SubmarineState sub) => sub with
        {
            Salvage = SubmarineSalvageSummary.Empty with { Voyages = sub.VoyageHistory.Select(v => new SalvageVoyageRecord("01", sub.SubmarineId, v.ReturnAtUtc, v.Items)).ToArray() },
        };
        FcState[] fleet = [Fc(1, Recorded(Sub(1, 10)), Recorded(Sub(2, 3)) with { CurrentRoute = [3] })];
        var forecast = Assert.Single(Calculate(fleet).FreeCompanies);
        Assert.Equal((1, 2), (forecast.Totals.EstimatedSubmarines, forecast.Totals.FarmingSubmarines));
        var recorded = IncomeMetricsCalculator.Calculate(fleet[0], Now, TimeSpan.FromDays(90));
        var counted = recorded.Submarines.Single(sub => sub.SubmarineId == 1);
        Assert.Equal(100_000, counted.RecordedAverageGilPerDay);
        Assert.Equal(100_000m, IncomeText.RecentPerDay(forecast.Submarines, recorded));
        Assert.Null(IncomeText.RecentPerDay([], recorded));
        Assert.Null(IncomeText.RecentPerDay(forecast.Submarines, null));
        Assert.StartsWith("1 of 2 farming submarines have an estimate. It earned ", IncomeText.ExpectedOf(forecast, 100));
    }

    [Fact]
    public void EveryEstimateSaysWhichReturnsItComesFrom()
    {
        var own = Calculate([Fc(1, Sub(1, 10))]).FreeCompanies[0].Submarines[0];
        Assert.Equal("From its own 10 returns on A → B, sent again every 2d 0h", IncomeText.Evidence(own, "A → B"));
        var pooled = Calculate([Fc(1, Sub(1, 5)), Fc(2, Sub(1, 5))]).FreeCompanies[0].Submarines[0];
        Assert.Equal("From 10 returns on A → B by submarines with the same stats, sent again every 2d 0h", IncomeText.Evidence(pooled, "A → B"));
        var few = Calculate([Fc(1, Sub(1, 4))]).FreeCompanies[0].Submarines[0];
        Assert.Equal("No estimate yet: 4 of the 10 returns it needs on A → B", IncomeText.Evidence(few, "A → B"));
        var routeless = Calculate([Fc(1, Sub(1, 0) with { CurrentRoute = [] })]).FreeCompanies[0].Submarines[0];
        Assert.Equal(routeless.UnavailableReason, IncomeText.Evidence(routeless, ""));
    }

    [Theory]
    [InlineData(0, new double[0])]
    [InlineData(4_019_000, new double[] { 2_000_000, 4_000_000 })]
    [InlineData(3_480_000, new double[] { 1_000_000, 2_000_000, 3_000_000 })]
    [InlineData(19_000_000, new double[] { 5_000_000, 10_000_000, 15_000_000 })]
    [InlineData(1_000, new double[] { 250, 500, 750, 1_000 })]
    public void ChartLinesSitOnRoundValues(double highest, double[] expected)
        => Assert.Equal(expected, IncomeAxis.Lines(highest));

    [Fact]
    public void EveryChartHasBetweenTwoAndFourLines()
    {
        for (var highest = 1d; highest < 1e12; highest *= 1.07) Assert.InRange(IncomeAxis.Lines(highest).Count, 2, 4);
    }

    [Fact]
    public void DateLabelsCountBackFromTheNewestBarAndDoNotOverlap()
    {
        Assert.Equal([7, 5, 3, 1], IncomeAxis.Labels(8, 30, 50));
        Assert.Equal([2, 1, 0], IncomeAxis.Labels(3, 80, 50));
        Assert.Empty(IncomeAxis.Labels(0, 80, 50));
    }

    // Numbers follow the computer's language, the expected texts are English.
    private static string Text(Func<string> read)
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try { return read(); }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }
}
