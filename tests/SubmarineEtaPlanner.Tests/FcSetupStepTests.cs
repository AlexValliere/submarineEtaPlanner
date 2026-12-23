using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class FcSetupStepTests
{
    private static readonly CurrentBuildPresentation Build = new("SSUC", null);
    private static readonly RouteFuelProfile Fuel = new(21, true, []);
    private static readonly FarmingRoutePlan Usable = new(1, "Sub 1", FarmingRouteSource.CurrentTrackerRoute, [10, 15], Build, Fuel, TimeSpan.FromHours(30), []);
    private static readonly RouteFuelProfile NoFuel = new(null, false, []);

    [Fact]
    public void FinishedFcHasNoSteps()
        => Assert.Empty(Steps([Usable], tanks: 400));

    [Fact]
    public void FcWithoutFarmersHasNoStepsEvenWithoutATankCount()
        => Assert.Empty(Steps([], tanks: null));

    [Theory]
    [InlineData(FarmingRouteSource.Missing, false, true, nameof(FcSetupStepKind.ChooseRoute), "Choose a farming route for Sub 2")]
    [InlineData(FarmingRouteSource.CurrentTrackerRoute, true, true, nameof(FcSetupStepKind.ChooseRoute), "Choose another farming route for Sub 2")]
    [InlineData(FarmingRouteSource.LastVoyage, true, true, nameof(FcSetupStepKind.ChooseRoute), "Choose another farming route for Sub 2")]
    [InlineData(FarmingRouteSource.Pinned, true, true, nameof(FcSetupStepKind.FixPin), "Fix the pinned route of Sub 2")]
    [InlineData(FarmingRouteSource.Pinned, true, false, nameof(FcSetupStepKind.ReadParts), "The parts of Sub 2 could not be read, so its route cannot be checked")]
    public void UnusableRouteNamesTheSubmarineAndWhatToDo(FarmingRouteSource source, bool hasRoute, bool buildKnown, string kind, string text)
    {
        var plan = new FarmingRoutePlan(2, "Sub 2", source, hasRoute ? [10] : [],
            buildKnown ? Build : CurrentBuildPresentation.Unavailable, NoFuel, null, ["Not usable."]);

        var step = Assert.Single(Steps([Usable, plan], tanks: 400));

        Assert.Equal(new FcSetupStep(Enum.Parse<FcSetupStepKind>(kind), text, 2), step);
    }

    [Theory]
    [InlineData(0, nameof(FcSetupStepKind.CountTanks))]
    [InlineData(2, nameof(FcSetupStepKind.ChooseCarrier))]
    public void MissingTankCountDependsOnWhetherACharacterWasSeen(int charactersSeen, string kind)
    {
        var step = Assert.Single(Steps([Usable], tanks: null, charactersSeen));

        Assert.Equal(kind, step.Kind.ToString());
        Assert.Null(step.SubmarineId);
    }

    [Fact]
    public void RoutesComeBeforeTheTankCount()
    {
        var missing = new FarmingRoutePlan(2, "Sub 2", FarmingRouteSource.Missing, [], Build, NoFuel, null, []);

        Assert.Equal([FcSetupStepKind.ChooseRoute, FcSetupStepKind.CountTanks], Steps([missing, Usable], tanks: null).Select(step => step.Kind));
    }

    private static IReadOnlyList<FcSetupStep> Steps(IReadOnlyList<FarmingRoutePlan> plans, int? tanks, int charactersSeen = 0)
    {
        var stock = tanks is { } count
            ? FuelStockResolver.Resolve(1, FuelStockMode.Manual, null, count, [])
            : FuelStockResolver.Resolve(1, FuelStockMode.Automatic, null, 0, []);
        var fuel = new FleetFuelPresentation(stock, plans, [], FuelRunwayCalculator.Calculate(stock, [], plans.Count, null, DateTimeOffset.UnixEpoch));
        var steps = FcSetupStep.Create(fuel, charactersSeen);
        // The sidebar and list count this flag, so it must never disagree with the steps shown.
        Assert.Equal(fuel.NeedsSetup, steps.Count > 0);
        return steps;
    }
}
