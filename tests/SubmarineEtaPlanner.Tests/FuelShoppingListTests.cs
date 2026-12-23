using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.IncomeProjectionTestData;

namespace SubmarineEtaPlanner.Tests;

public sealed class FuelShoppingListTests
{
    private readonly ProjectionCatalog catalog = new() { Duration = _ => TimeSpan.FromDays(1) };
    private readonly EtaSettings settings = Settings with { CollectionDelayMinutes = 0 };
    private readonly Dictionary<string, FleetFuelPresentation> fuel = [];
    private readonly FleetFuelCache cache;

    public FuelShoppingListTests() => cache = new(catalog, catalog);

    private static ResolvedFuelStock Manual(int tanks) =>
        new(tanks, FuelStockSourceKind.Manual, null, null, null, null, false, null);

    private FcOperationalProjection Fleet(byte id, ResolvedFuelStock stock, FcPreferences? preferences = null,
        DateTimeOffset? returnAt = null)
    {
        var state = Fc(id, Sub(1, 0) with { ReturnAtUtc = returnAt ?? Now.AddHours(12) });
        preferences ??= new();
        ManualFuelCount.Now(state, Now).SaveTo(preferences);
        fuel[state.FcIdKey] = cache.Get(state, 90, preferences, stock, settings, Now);
        return new(state, null, 90, FleetMode.Farming, [], null, null, null);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    public void ListUsesOnePeriodAndOnlyVisibleFleetsInDeadlineOrder(int months)
    {
        var surplus = Fleet(1, Manual(10_000));
        var later = Fleet(2, Manual(30));
        var first = Fleet(3, Manual(10));
        var paused = Fleet(4, Manual(1), Prefs((1, SubmarineAssignment.Paused)));
        _ = Fleet(5, Manual(0)); // Hidden by the caller despite a cached fuel entry.
        var list = FuelShoppingList.Create([surplus, later, first, paused], fuel, Now, months);
        Assert.Equal(["03", "02", "01"], list.Rows.Select(row => row.Fleet.FcIdKey));
        Assert.Empty(list.Omitted);
        Assert.Equal(0, list.Rows[^1].TanksToBuy);
        Assert.Equal("Manual count", list.Rows[0].Fuel.HolderLabel);
        foreach (var row in list.Rows)
        {
            var plan = FuelRunwayCalculator.CalculatePurchasePlan(row.Fuel.Forecast, row.Fuel.Cycles, Now)!;
            var expected = months switch { 1 => plan.OneMonth, 3 => plan.ThreeMonths, 6 => plan.SixMonths, _ => plan.TwelveMonths };
            Assert.Equal(expected, row.TanksToBuy);
        }
        // One send costs 10 tanks per day. Each fleet protects its own reserve of 10.
        var days = (Now.AddMonths(months) - Now).Days;
        Assert.Equal((Int128)(days * 20 - 20), list.Total);
        Assert.Equal((Int128)list.Rows.Sum(row => row.TanksToBuy), list.Total);
    }

    [Fact]
    public void StaleCountIsExcludedUntilAnObservationCoversThePaidDeparture()
    {
        var stock = new ResolvedFuelStock(10, FuelStockSourceKind.LastObservedCharacter, 22,
            "Holder", "World", Now.AddHours(-13), false, null);
        var stale = Fleet(1, stock);
        var valid = Fleet(2, Manual(10));
        var missing = Fleet(3, FuelStockResolver.Resolve(3, FuelStockMode.Automatic, null, 0, []));
        var invalid = Fleet(4, Manual(10), new() { Submarines = { [1] = new() { PinnedFarmingRoute = [99] } } });
        var list = FuelShoppingList.Create([stale, valid, missing, invalid], fuel, Now, 1);
        Assert.Equal((Int128)Assert.Single(list.Rows).TanksToBuy, list.Total);
        Assert.Equal(3, list.Omitted.Count);
        Assert.Contains("Holder@World", Assert.Single(list.Omitted, item => item.CheckStock).Reason);
        Assert.Contains(list.Omitted, item => item.Reason.Contains("Review pin"));
        Assert.Contains(list.Omitted, item => item.Reason.Contains("No character"));
        Assert.False(fuel["01"].LowFuel);
        Assert.True(fuel["01"].NeedsStockCheck);

        var refreshed = Fleet(1, stock with { ObservedAtUtc = Now.AddHours(-12) });
        Assert.False(fuel["01"].NeedsStockCheck);
        Assert.True(fuel["01"].LowFuel);
        var updated = FuelShoppingList.Create([refreshed, valid], fuel, Now, 1);
        Assert.Empty(updated.Omitted);
        Assert.Equal(2 * list.Total, updated.Total);
    }

    [Fact]
    public void RollingCutoffRemainsLiveWithAnUnchangedCachedForecast()
    {
        var fleet = Fleet(1, Manual(10), returnAt: Now.AddMonths(1));
        Assert.Equal((Int128)0, FuelShoppingList.Create([fleet], fuel, Now, 1).Total);
        Assert.Equal((Int128)10, FuelShoppingList.Create([fleet], fuel, Now.AddTicks(1), 1).Total);
        Assert.Throws<ArgumentOutOfRangeException>(() => FuelShoppingList.Create([fleet], fuel, Now, 2));
    }

    [Fact]
    public void SetupPreviewIsIsolatedAndRespondsToStockPinsDelaysAndTheReturn()
    {
        var fc = Fc(1, Sub(1, 0) with { ReturnAtUtc = Now.AddSeconds(15) });
        var prefs = Prefs((1, SubmarineAssignment.Farming));
        ManualFuelCount.Now(fc, Now).SaveTo(prefs);
        FleetFuelPresentation Get(bool draft, DateTimeOffset now, int stock = 100) =>
            cache.Get(fc, 90, prefs, Manual(stock), settings, now, draft);
        var saved = Get(false, Now);
        var preview = Get(true, Now);
        Assert.Same(preview, Get(true, Now.AddSeconds(1)));
        Assert.Equal(2, catalog.AnalysisCalls);
        prefs.Submarines[1].CollectionDelayMinutes = 45;
        var delayed = Get(true, Now.AddSeconds(2));
        Assert.Equal(TimeSpan.FromMinutes(45), Assert.Single(delayed.Cycles).CollectionDelay);
        Assert.NotSame(delayed, Get(true, Now.AddSeconds(3), 101));
        prefs.Submarines[1].PinnedFarmingRoute = [1];
        Assert.Equal(5, Get(true, Now.AddSeconds(4)).Forecast.TanksPerFullResend);
        prefs.Submarines[1].PinnedFarmingRoute!.Add(2);
        var before = Get(true, Now.AddSeconds(5));
        Assert.Equal(10, before.Forecast.TanksPerFullResend);
        Assert.Same(before, Get(true, Now.AddSeconds(14)));
        var due = Get(true, Now.AddSeconds(15));
        Assert.NotSame(before, due);
        Assert.Equal(Now.AddSeconds(15), Assert.Single(due.Cycles).NextDepartureAtUtc);
        prefs.Submarines[1].CollectionDelayMinutes = null;
        prefs.Submarines[1].PinnedFarmingRoute = null;
        Assert.Same(saved, Get(false, Now.AddSeconds(14)));
    }

    [Fact]
    public void FuelAttentionChangesExactlyAtSevenDaysRemaining()
    {
        catalog.Duration = _ => TimeSpan.FromHours(23);
        var fc = Fc(1, Sub(1, 0) with { ReturnAtUtc = Now.AddHours(7).AddSeconds(20) });
        var prefs = new FcPreferences();
        ManualFuelCount.Now(fc, Now).SaveTo(prefs);
        FleetFuelPresentation Get(DateTimeOffset now) => cache.Get(fc, 90, prefs, Manual(80), settings, now);
        var starting = Get(Now);
        Assert.Equal(FuelRunwayStatus.Healthy, starting.Forecast.Status);
        Assert.Same(starting, Get(Now.AddSeconds(19)));
        Assert.Equal(FuelRunwayStatus.Low, Get(Now.AddSeconds(20)).Forecast.Status);
    }
}
