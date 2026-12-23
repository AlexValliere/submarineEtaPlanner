using System.Text.Json;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class ManualFuelCountTests
{
    private static readonly DateTimeOffset Counted = new(2026, 8, 9, 18, 0, 0, TimeSpan.Zero);
    private static readonly CompatSubmarineCatalog Catalog = new();
    // Sector 1 costs 5 tanks, sector 2 costs 8. Sector 9 is not known.
    private static readonly RouteOperationalCalculator Routes = new(new Dictionary<uint, int> { [1] = 5, [2] = 8 }, Catalog.CalculateDuration);
    private static readonly TimeSpan Voyage = Catalog.CalculateDuration([1], Catalog.ResolveBuild(new SubmarineBuildParts(1, 2, 3, 4), 90)!);

    [Fact]
    public void OnlyVoyagesThatLeftAfterTheCountAreTakenOff()
    {
        var away = Away(1, Counted.AddHours(5), 1);
        var inPort = Port(2, Collected(-3, 1, 2));
        var count = ManualFuelCount.Now(Fleet(away, inPort), Counted);

        Assert.Equal(100, Left(count, away, inPort));
        // It comes back and waits for you. Nothing was used for that.
        Assert.Equal(100, Left(count, Port(1, Collected(6, 1)), inPort));
        // Sent again, then once more: the first voyage was paid for before the count.
        var again = Away(1, Counted.AddHours(7) + Voyage, 1) with { VoyageHistory = [Collected(-30, 2), Collected(6, 1)] };
        Assert.Equal(95, Left(count, again, inPort));
        var twice = Away(1, Counted.AddHours(90) + Voyage, 1) with { VoyageHistory = [Collected(-30, 2), Collected(6, 1), Collected(80, 1, 2)] };
        Assert.Equal(100 - 13 - 5, Left(count, twice, inPort));
        // The one in port had nothing paid, so its first voyage counts.
        Assert.Equal(100 - 13, Left(count, away, Port(2, Collected(-3, 1, 2), Collected(40, 1, 2))));
        Assert.Equal(100 - 5, Left(count, away, Away(2, Counted.AddHours(1) + Voyage, 1) with { VoyageHistory = [Collected(-3, 1, 2)] }));
    }

    [Fact]
    public void WhatIsLeftMatchesEveryDepartureOfARandomFleet()
    {
        // The tracker keeps the voyage under way and when each earlier one was collected, never when one left.
        var random = new Random(5);
        for (var run = 0; run < 400; run++)
        {
            var asked = Counted.AddHours(random.Next(0, 200));
            var used = 0;
            var before = new List<SubmarineState>();
            var after = new List<SubmarineState>();
            for (var id = 1; id <= 4; id++)
            {
                var history = new List<VoyageObservation>();
                var sub = Port(id);
                var at = Counted.AddHours(-100 - random.Next(50));
                SubmarineState Seen(DateTimeOffset time, SubmarineState current)
                    => current with { VoyageHistory = history.Where(voyage => voyage.ReturnAtUtc <= time).ToArray() };
                SubmarineState? atCount = null;
                while (true)
                {
                    var departs = at.AddMinutes(random.Next(1, 3_000));
                    if (atCount is null && departs > Counted) before.Add(atCount = Seen(Counted, sub));
                    if (departs > asked) break;
                    uint[] route = random.Next(3) switch { 0 => [1], 1 => [2], _ => [1, 2] };
                    if (departs > Counted) used += Routes.CalculateFuel(route).CeruleumTanks!.Value;
                    var returns = departs + Catalog.CalculateDuration(route, Catalog.ResolveBuild(sub.BuildParts, 90)!);
                    sub = Away(id, returns, route);
                    var collected = returns.AddMinutes(random.Next(0, 3_000));
                    if (atCount is null && collected > Counted) before.Add(atCount = Seen(Counted, sub));
                    if (collected > asked) break;
                    history.Add(new("01", 1, id, collected, [.. route.Order()], 90, 0, 0, 0, []));
                    sub = Port(id);
                    at = collected;
                }
                after.Add(Seen(asked, sub));
            }
            var preferences = Preferences(ManualFuelCount.Now(Fleet([.. before]), Counted));
            preferences.ManualCeruleumTanks = 1_000;
            Assert.Equal(1_000 - used, Fuel(Fleet([.. after]), preferences).Stock.CeruleumTanks);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACountTakenJustAfterSendingDoesNotPayTwice(bool shownAway)
    {
        // The page still had it in port, or on the voyage before, when the tanks were counted.
        var count = ManualFuelCount.Now(Fleet(shownAway ? Away(1, Counted.AddHours(-2), 2) : Port(1)), Counted);
        VoyageObservation[] before = shownAway ? [Collected(-.1, 2)] : [];
        var sent = Away(1, Counted.AddMinutes(-1) + Voyage, 1) with { VoyageHistory = before };
        Assert.Equal(100, Left(count, sent));
        Assert.Equal(95, Left(count, Away(1, Counted.AddMinutes(1) + Voyage, 1) with { VoyageHistory = before }));

        // The next update shows it on its way, and it stays paid for once it is collected.
        var updated = count.CatchUp([sent], Catalog, Counted.AddMinutes(1));
        Assert.Equal(sent.ReturnAtUtc, updated.Voyages[1]);
        Assert.Equal(count.AtUtc, updated.AtUtc);
        Assert.Same(updated, updated.CatchUp([sent], Catalog, Counted.AddMinutes(1)));
        // A calculation that began before still shows the older state. That neither asks for a new count nor undoes the update.
        SubmarineState[] older = [Port(1), Port(1, Collected(-90, 1)), Away(1, Counted.AddHours(-2), 2)];
        foreach (var state in older)
        {
            Assert.Equal(100, Left(updated, state));
            Assert.Same(updated, updated.CatchUp([state], Catalog, Counted.AddMinutes(1)));
        }
        var home = (sent.ReturnAtUtc - Counted).TotalHours + 1;
        Assert.Equal(100, Left(updated, Port(1, [.. before, Collected(home, 1)])));
        Assert.Equal(92, Left(updated, Port(1, [.. before, Collected(home, 1), Collected(home + 60, 2)])));
        // What leaves later is not part of the count, and a count without a time stays without one.
        Assert.Same(updated, updated.CatchUp([Away(1, Counted.AddMinutes(1) + Voyage, 1), Port(2)], Catalog, Counted.AddMinutes(1)));
        Assert.Same(ManualFuelCount.Unknown, ManualFuelCount.Unknown.CatchUp([sent], Catalog, Counted));
    }

    [Fact]
    public void AVoyageCollectedBeforeTheCountIsNotTakenOff()
    {
        // Updates were stopped, so the page was three days behind.
        var count = ManualFuelCount.Now(Fleet(Away(1, Counted.AddDays(-3), 1)), Counted);
        Assert.Equal(100, Left(count, Port(1, Collected(-70, 1), Collected(-24, 1))));
        Assert.Equal(92, Left(count, Port(1, Collected(-70, 1), Collected(-24, 1), Collected(50, 2))));
    }

    [Theory]
    [InlineData((int)IncomeHistoryReadStatus.Unknown, "while this FC is hidden")]
    [InlineData((int)IncomeHistoryReadStatus.Unavailable, "cannot be read")]
    public void WithoutAHistoryTheCountSaysWhatItLeavesOut(int status, string note)
    {
        var fleet = Fleet(Port(1)) with { IncomeHistory = new((IncomeHistoryReadStatus)status) };
        var stock = Fuel(fleet, Preferences(ManualFuelCount.Now(fleet, Counted))).Stock;
        Assert.Equal((100, null), (stock.CeruleumTanks, stock.RecountReason));
        Assert.Contains(note, stock.CountNote);
        Assert.Contains(note, FuelStockPresentation.Describe(stock, Counted).DetailLine);
        Assert.Null(Fuel(Fleet(Port(1)), Preferences(ManualFuelCount.Now(fleet, Counted))).Stock.CountNote);
    }

    [Fact]
    public void EveryRoleUsesTheSameTanks()
    {
        var count = ManualFuelCount.Now(Fleet(Port(1), Port(2), Port(3)), Counted);
        var fleet = Fleet(Port(1, Collected(9, 1)), Port(2, Collected(9, 1)), Port(3, Collected(9, 1)));
        var preferences = Preferences(count);
        preferences.Submarines = new() { [1] = new() { Assignment = SubmarineAssignment.Farming }, [2] = new() { Assignment = SubmarineAssignment.Leveling }, [3] = new() { Assignment = SubmarineAssignment.Paused } };
        var fuel = Fuel(fleet, preferences);
        Assert.Equal(85, fuel.Stock.CeruleumTanks);
        Assert.Equal(85, fuel.Forecast.StockBasis);
        Assert.Equal("85 tanks left of the 100 you entered", FuelStockPresentation.Describe(fuel.Stock, Counted.AddDays(6)).ResultLine);
        Assert.Equal("Entered 6d ago", FuelStockPresentation.Describe(fuel.Stock, Counted.AddDays(6)).DetailLine);
    }

    [Theory]
    [InlineData("old", "Enter the tanks you have today")]
    [InlineData("route", "What Sub 1 used")]
    [InlineData("sector", "What Sub 1 used")]
    [InlineData("history", "What Sub 1 used")]
    [InlineData("gap", "What Sub 1 used")]
    [InlineData("spent", "used 104 tanks since you entered 100")]
    public void ACountThatCannotBeFollowedAsksForANewOne(string problem, string reason)
    {
        var before = problem == "gap" ? Away(1, Counted.AddHours(5), 1) : Port(1);
        var count = problem == "old" ? ManualFuelCount.Unknown : ManualFuelCount.Now(Fleet(before), Counted);
        var later = Away(1, Counted.AddHours(9) + Voyage, 1);
        var fleet = Fleet(problem switch
        {
            "route" => later with { CurrentRoute = [], CurrentVoyageKnown = false },
            "sector" => Port(1, Collected(9, 9)),
            "spent" => Port(1, Enumerable.Range(1, 8).Select(day => Collected(24 * day, 1, 2)).ToArray()),
            _ => later,
        });
        if (problem == "history") fleet = fleet with { IncomeHistory = new(IncomeHistoryReadStatus.Unavailable) };
        // A paused submarine used the tanks, so the farmer beside it has all it needs for a forecast.
        fleet = fleet with { Submarines = [.. fleet.Submarines, Port(2, Collected(-3, 1))] };
        var preferences = Preferences(count);
        preferences.Submarines[1] = new() { Assignment = SubmarineAssignment.Paused };
        var fuel = Fuel(fleet, preferences);
        Assert.True(fuel.NeedsStockCheck);
        Assert.False(fuel.NeedsSetup);
        Assert.Contains(reason, fuel.StockCheckMessage);
        Assert.Equal(FuelRunwayStatus.Unavailable, fuel.Forecast.Status);
        Assert.Null(FuelRunwayCalculator.CalculatePurchasePlan(fuel.Forecast, fuel.Cycles, Counted));
        // The number stays, so it can be confirmed or corrected.
        Assert.Equal(100, fuel.Stock.EnteredTanks);
    }

    [Fact]
    public void ANewVoyageInTheHistoryIsNoticedWithoutAnyOtherChange()
    {
        var cache = new FleetFuelCache(Catalog, Routes);
        var preferences = Preferences(ManualFuelCount.Now(Fleet(Port(1)), Counted));
        Assert.Equal(100, Fuel(Fleet(Port(1)), preferences, cache).Stock.CeruleumTanks);
        Assert.Equal(95, Fuel(Fleet(Port(1, Collected(9, 1))), preferences, cache).Stock.CeruleumTanks);
    }

    [Fact]
    public void TheMomentIsSavedWithTheCountAndDecidesWhatChanged()
    {
        var preferences = new FcPreferences();
        var count = ManualFuelCount.Now(Fleet(Away(1, Counted.AddHours(5), 1), Port(2)), Counted);
        var draft = FcSetupDraft.Capture(preferences, []);
        Assert.False(draft.CompareTo(preferences).Any);
        draft = draft with { FuelStockMode = FuelStockMode.Manual, ManualCeruleumTanks = 400, ManualCount = count };
        Assert.True(draft.ApplyTo(preferences).FuelSettingsChanged);
        Assert.False(draft.CompareTo(preferences).Any);

        var saved = JsonSerializer.Deserialize<FcPreferences>(JsonSerializer.Serialize(preferences))!;
        Assert.Equal(Counted, saved.ManualCountedAtUtc);
        Assert.Equal([new(1, Counted.AddHours(5))], saved.ManualCountVoyages);
        Assert.False(FcSetupDraft.Capture(saved, []).CompareTo(saved).Any);
        // The same number counted again later is a new count.
        Assert.True((draft with { ManualCount = count with { AtUtc = Counted.AddDays(1) } }).CompareTo(saved).FuelSettingsChanged);

        saved.ManualCountVoyages = null!;
        Assert.True(FcPreferencesMigration.Normalize(saved));
        Assert.Empty(saved.ManualCountVoyages!);
    }

    private static int? Left(ManualFuelCount count, params SubmarineState[] submarines)
    {
        var stock = Fuel(Fleet(submarines), Preferences(count)).Stock;
        Assert.Null(stock.RecountReason);
        return stock.CeruleumTanks;
    }

    private static FcPreferences Preferences(ManualFuelCount count)
    {
        var preferences = new FcPreferences { FuelStockMode = FuelStockMode.Manual, ManualCeruleumTanks = 100 };
        count.SaveTo(preferences);
        return preferences;
    }

    private static FleetFuelPresentation Fuel(FcState fleet, FcPreferences preferences, FleetFuelCache? cache = null)
        => (cache ?? new(Catalog, Routes)).Get(fleet, 90, preferences,
            FuelStockResolver.Resolve(null, preferences.FuelStockMode, null, preferences.ManualCeruleumTanks!.Value, []), EtaSettings.CreateDefault(), Counted);

    private static FcState Fleet(params SubmarineState[] submarines)
        => new([1], "FC", "World", new HashSet<uint> { 1, 2 }, new HashSet<uint>(), submarines) { IncomeHistory = IncomeHistoryReadState.Available };

    private static SubmarineState Port(long id, params VoyageObservation[] history)
        => new([1], id, $"Sub {id}", 90, 0, 1_000, new(1, 2, 3, 4), DateTimeOffset.MinValue, [], false, []) { VoyageHistory = history };

    private static SubmarineState Away(long id, DateTimeOffset returnAt, params uint[] route)
        => Port(id) with { ReturnAtUtc = returnAt, CurrentRoute = route, CurrentVoyageKnown = true };

    private static VoyageObservation Collected(double hours, params uint[] sectors)
        => new("01", 1, 1, Counted.AddHours(hours), sectors, 90, 0, 0, 0, []);
}
