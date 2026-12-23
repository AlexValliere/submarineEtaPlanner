using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.IncomeProjectionTestData;

namespace SubmarineEtaPlanner.Tests;

/// <summary>Every sector costs 5 tanks here, every voyage takes a day and nobody waits between two of them.</summary>
public sealed class LevelingFuelTests
{
    private const int Target = 90;
    private readonly ProjectionCatalog catalog = new() { Duration = _ => TimeSpan.FromDays(1) };
    private readonly EtaSettings settings = Settings with { CollectionDelayMinutes = 0 };
    private readonly SubmarineState farmer = Submarine(1, 90, 1);
    private readonly FcPreferences preferences = new() { CeruleumReserve = 0 };

    [Fact]
    public void ALevelingSubmarineUsesTanksAsItsForecastPlansAndThenFarms()
    {
        // Three short voyages, then a long one that reaches the target. After that it repeats the long one.
        var forecast = Forecast(2, true, Plan(2, 0, 3, 1), Plan(2, 3, 1, 1, 2, 3));
        var fuel = Fuel(forecast, 1_000, farmer, Submarine(2, 60, 4));
        var leveling = Assert.Single(fuel.Cycles, cycle => cycle.IsLeveling);
        Assert.Equal(FarmingRouteSource.Forecast, leveling.RouteSource);
        Assert.Equal([5, 5, 5, 15], leveling.SendsBefore.Select(send => send.Tanks));
        Assert.Equal(Now.AddDays(4), leveling.RepeatsFromUtc);

        // The next send of each of them.
        Assert.Equal(10, fuel.Forecast.TanksPerFullResend);
        Assert.Equal(5 + (3 * 5 + 27 * 15) / 30d, fuel.Forecast.TanksPerDay, 6);
        var days = (Now.AddMonths(1) - Now).Days;
        var plan = FuelRunwayCalculator.CalculatePurchasePlan(fuel.Forecast with { StockBasis = 0 }, fuel.Cycles, Now)!;
        Assert.Equal(days * 5 + 3 * 5 + (days - 3) * 15, plan.OneMonth);
        Assert.Equal("This includes 1 leveling submarine.", fuel.LevelingNote);
        Assert.Null(fuel.UncountedNote);

        // Both sail on days 0 to 2 for 30 tanks, and day 3 needs 20.
        Assert.Equal(Now.AddDays(3), Fuel(forecast, 49, farmer, Submarine(2, 60, 4)).Forecast.RefillBeforeUtc);
        Assert.Equal(Now.AddDays(4), Fuel(forecast, 50, farmer, Submarine(2, 60, 4)).Forecast.RefillBeforeUtc);
    }

    [Fact]
    public void OneSetToLevelingStopsAtTheTarget()
    {
        this.preferences.Submarines[2] = new() { Assignment = SubmarineAssignment.Leveling };
        var plans = new[] { Plan(2, 0, 2, 1, 2) };
        int Tanks(EtaResult forecast, int rank = 60)
        {
            var fuel = Fuel(forecast, 1_000, farmer, Submarine(2, rank, 4));
            return (int)FuelRunwayCalculator.CalculatePurchasePlan(fuel.Forecast with { StockBasis = 0 }, fuel.Cycles, Now)!.OneMonth - (Now.AddMonths(1) - Now).Days * 5;
        }
        Assert.Equal(20, Tanks(Forecast(2, true, plans)));
        // Its voyage under way is the last one, or it is there already.
        Assert.Equal(0, Tanks(Forecast(2, true)));
        Assert.Equal(0, Tanks(Forecast(2, true, plans), rank: 90));
        // A forecast that stops short of the target says nothing about an end.
        var days = (Now.AddMonths(1) - Now).Days;
        Assert.Equal(days * 10, Tanks(Forecast(2, false, plans)));
        // One that ran out of time can still have a plan that gets there.
        Assert.Equal(20, Tanks(OutOfTime(Forecast(2, true, plans))));
        Assert.Equal(0, Tanks(OutOfTime(Forecast(2, true))));

        static EtaResult OutOfTime(EtaResult forecast) => forecast with
        {
            PerSubResults = [forecast.PerSubResults[0] with { Status = CalculationStatus.Partial }],
        };
    }

    [Fact]
    public void RolesAndATargetThatAreNotSavedYetAreCounted()
    {
        // The forecast knows this one as a farmer or as paused, so it has no plan for it.
        var passive = Forecast(2, true) with { };
        passive = passive with { PerSubResults = [passive.PerSubResults[0] with { IncludedInLevelingTarget = false }] };
        foreach (var assignment in new[] { SubmarineAssignment.Auto, SubmarineAssignment.Leveling })
        {
            this.preferences.Submarines[2] = new() { Assignment = assignment };
            var fuel = Fuel(passive, 1_000, farmer, Submarine(2, 60, 1, 2));
            Assert.Equal(15, fuel.Forecast.TanksPerFullResend);
            Assert.Equal("This includes 1 leveling submarine.", fuel.LevelingNote);
        }

        // A plan to rank 90, asked with other targets.
        var forecast = Forecast(2, true, Plan(2, 0, 3, 1), Plan(2, 3, 1, 1, 2, 3) with { RankBefore = 80 });
        var sub = Submarine(2, 60, 4);
        var lowered = new FleetFuelCache(catalog, catalog).Get(Fc(1, farmer, sub), 75, preferences, Live(1_000), settings, Now, forecast: forecast);
        Assert.Equal((3, DateTimeOffset.MaxValue), Leveling(lowered));
        var raised = new FleetFuelCache(catalog, catalog).Get(Fc(1, farmer with { Rank = 120 }, sub), 110, preferences, Live(1_000), settings, Now, forecast: forecast);
        Assert.Equal((4, Now.AddDays(4)), Leveling(raised));

        static (int, DateTimeOffset?) Leveling(FleetFuelPresentation fuel)
            => fuel.Cycles.Single(cycle => cycle.IsLeveling) is var cycle ? (cycle.SendsBefore.Count, cycle.RepeatsFromUtc) : default;
    }

    [Fact]
    public void APinAndItsOwnDelayWaitForTheFarming()
    {
        this.preferences.Submarines[2] = new() { PinnedFarmingRoute = [1, 2, 3], CollectionDelayMinutes = 1_440 };
        var sub = Submarine(2, 60, 4);
        FarmingCyclePlan Leveling(EtaResult? forecast, SubmarineState submarine)
            => Fuel(forecast, 1_000, farmer, submarine).Cycles.Single(cycle => cycle.IsLeveling);
        var cycle = Leveling(Forecast(2, true, Plan(2, 0, 2, 1, 2)), sub);
        Assert.Equal([10, 10], cycle.SendsBefore.Select(send => send.Tanks));
        Assert.Equal((15, TimeSpan.FromDays(2), Now.AddDays(3)), (cycle.TanksPerVoyage, cycle.FullCycleDuration, cycle.RepeatsFromUtc!.Value));
        // The voyage under way is the last one before the target.
        cycle = Leveling(Forecast(2, true), sub with { ReturnAtUtc = Now.AddHours(5) });
        Assert.Equal((15, Now.AddHours(29)), (cycle.TanksPerVoyage, cycle.NextDepartureAtUtc));
        // Not at the target as far as anybody knows, so it goes on leveling.
        foreach (var forecast in new[] { null, Forecast(2, false, Plan(2, 0, 2, 4)) })
            Assert.Equal((5, TimeSpan.FromDays(1)), (Leveling(forecast, sub).TanksPerVoyage, Leveling(forecast, sub).FullCycleDuration));
    }

    [Fact]
    public void TheTimeLeftAgreesWithTheRefillDate()
    {
        this.preferences.Submarines[2] = new() { Assignment = SubmarineAssignment.Leveling };
        var fuel = Fuel(Forecast(2, true, Plan(2, 0, 20, 1, 2, 3)), 400, farmer, Submarine(2, 60, 4));
        // 20 days with 20 tanks use up everything. An average of the month would have said 26.
        Assert.Equal(Now.AddDays(20), fuel.Forecast.RefillBeforeUtc);
        Assert.Equal(TimeSpan.FromDays(20), fuel.Forecast.ApproximateRunway);
    }

    [Fact]
    public void AForecastFromEarlierMovesWithTheSubmarineThatStillWaits()
    {
        var forecast = Forecast(2, true, Plan(2, -2, 2, 1));
        Assert.Equal([Now, Now.AddDays(1)], Sends(Submarine(2, 60, 4)));
        // Back in five hours. The plan was made before it left, so nothing of it is taken off.
        Assert.Equal([Now.AddHours(5), Now.AddHours(29)], Sends(Submarine(2, 60, 4) with { ReturnAtUtc = Now.AddHours(5) }));

        IEnumerable<DateTimeOffset> Sends(SubmarineState sub)
            => Fuel(forecast, 100, farmer, sub).Cycles.Single(cycle => cycle.IsLeveling).SendsBefore.Select(send => send.AtUtc);
    }

    [Fact]
    public void WithoutAForecastItRepeatsItsRouteAndWithoutARouteItIsNamed()
    {
        var fuel = Fuel(null, 100, farmer, Submarine(2, 60, 1, 2));
        Assert.Equal(15, fuel.Forecast.TanksPerFullResend);
        Assert.Equal(15, fuel.Forecast.TanksPerDay, 6);

        fuel = Fuel(null, 100, farmer, Submarine(2, 60), Submarine(3, 60, 1));
        Assert.Equal(["Sub 2"], fuel.UncountedLeveling);
        Assert.Equal("The next route of Sub 2 is not known, so its tanks are not counted.", fuel.UncountedNote);
        // The farmer's forecast does not wait for it.
        Assert.False(fuel.NeedsSetup);
        Assert.Equal(10, fuel.Forecast.TanksPerFullResend);
        Assert.NotEqual(FuelRunwayStatus.Unavailable, fuel.Forecast.Status);
    }

    [Fact]
    public void AnFcWithoutFarmersStaysWithoutAForecast()
    {
        var fuel = Fuel(Forecast(2, true, Plan(2, 0, 3, 1)), 100, Submarine(2, 60, 4));
        Assert.False(fuel.HasFarming);
        Assert.False(fuel.NeedsSetup);
        Assert.Empty(fuel.Cycles);
    }

    [Theory]
    [InlineData(SubmarineAssignment.Auto)]
    [InlineData(SubmarineAssignment.Paused)]
    public void ACountFromACharacterIsOldOnceAnySubmarineLeftAfterIt(SubmarineAssignment assignment)
    {
        this.preferences.Submarines[2] = new() { Assignment = assignment };
        // It left a day before it is back, two hours ago.
        var sub = Submarine(2, 60, 1) with { ReturnAtUtc = Now.AddHours(22) };
        Assert.True(Observed(-3, sub).NeedsStockCheck);
        Assert.False(Observed(-1, sub).NeedsStockCheck);
        // When it left is not known. That was never a reason to stop the farmer's forecast.
        Assert.False(Observed(-3, sub with { CurrentRoute = [], CurrentVoyageKnown = false }).NeedsStockCheck);

        FleetFuelPresentation Observed(int hours, SubmarineState other) => Get(null,
            new(100, FuelStockSourceKind.LastObservedCharacter, 22, "Holder", "World", Now.AddHours(hours), false, null), farmer, other);
    }

    [Fact]
    public void ANewForecastIsNoticedByTheCache()
    {
        var cache = new FleetFuelCache(catalog, catalog);
        var fleet = Fc(1, farmer, Submarine(2, 60, 4));
        FleetFuelPresentation Read(EtaResult forecast) => cache.Get(fleet, Target, preferences, Live(100), settings, Now, forecast: forecast);
        var first = Read(Forecast(2, true, Plan(2, 0, 3, 1)));
        Assert.Same(first, Read(Forecast(2, true, Plan(2, 0, 3, 1))));
        Assert.NotSame(first, Read(Forecast(2, true, Plan(2, 0, 3, 1, 2))));
    }

    private FleetFuelPresentation Fuel(EtaResult? forecast, int tanks, params SubmarineState[] submarines) => Get(forecast, Live(tanks), submarines);

    private FleetFuelPresentation Get(EtaResult? forecast, ResolvedFuelStock stock, params SubmarineState[] submarines)
        => new FleetFuelCache(catalog, catalog).Get(Fc(1, submarines), Target, preferences, stock, settings, Now, forecast: forecast);

    private static ResolvedFuelStock Live(int tanks) => new(tanks, FuelStockSourceKind.LiveCharacter, 22, "Holder", "World", Now, true, null);

    /// <summary>Waiting to be collected and sent again.</summary>
    private static SubmarineState Submarine(long id, int rank, params uint[] route)
        => Sub(id, 0) with { Name = $"Sub {id}", Rank = rank, ReturnAtUtc = Now, CurrentRoute = route, CurrentVoyageKnown = route.Length > 0 };

    private static VoyagePlan Plan(long id, int day, int repeat, params uint[] route)
        => new(id, $"Sub {id}", Now.AddDays(day), Now.AddDays(day + repeat), "SSUW", route, 0, 60, 60, 0, 0, [], [],
            TimeSpan.FromDays(repeat), 0, EtaModel.PracticalLeveling, false, repeat, 0, TimeSpan.FromDays(1));

    private static EtaResult Forecast(long id, bool reachesTarget, params VoyagePlan[] plans)
    {
        var status = reachesTarget ? CalculationStatus.Complete : CalculationStatus.Partial;
        var sub = new PerSubEtaResult(id, $"Sub {id}", 60, reachesTarget ? 90 : 80, Now, TimeSpan.Zero, 0, "SSUW", plans.FirstOrDefault()?.Route ?? [], plans, [], [], status, null);
        return new([1], "FC", Now, Target, default, [sub], Now, 0, plans, [], [], status, null);
    }
}
