using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class RouteSelectionCatalogTests
{
    private readonly CompatSubmarineCatalog catalog = new();
    private readonly RouteSelectionValidator validator;

    public RouteSelectionCatalogTests()
    {
        var destinations = this.catalog.RouteDestinations.ToDictionary(item => item.SectorId);
        this.validator = new RouteSelectionValidator(this.catalog, point => destinations.GetValueOrDefault(point)?.MapId);
    }

    [Fact]
    public void OrderedRouteRequiresAnExactMatchAndPreservesPreviewWhenReversed()
    {
        var distances = new OrderedRouteDistances([([1, 2], 150u)]);
        var build = this.catalog.ResolveBuild("SSSS", 10) with { Range = 150 };
        var unlocked = new HashSet<uint> { 1, 2 };
        var operations = new RouteOperationalCalculator(new Dictionary<uint, int> { [1] = 4, [2] = 7 },
            (route, _) => TimeSpan.FromHours(route[0] == 1 ? 18 : 20));

        var exact = this.validator.ValidateOrdered([1, 2], build, unlocked, distances, operations);
        var reverse = this.validator.ValidateOrdered([2, 1], build, unlocked, distances, operations);
        var shortRange = this.validator.ValidateOrdered([1, 2], build with { Range = 149 }, unlocked, distances, operations);

        Assert.True(exact.IsRunnable);
        Assert.Equal([1u, 2u], exact.Route);
        Assert.Equal(11, exact.CeruleumTanks);
        Assert.Equal(TimeSpan.FromHours(18), exact.Duration);
        Assert.Equal("Only the shortest order of these stops can be planned. Pin the route again in FC setup.", Assert.Single(reverse.Errors));
        Assert.Equal([2u, 1u], reverse.Route);
        Assert.Equal(11, reverse.CeruleumTanks);
        Assert.Equal(TimeSpan.FromHours(20), reverse.Duration);
        Assert.Equal("This route needs 150 range; the current build has 149.", Assert.Single(shortRange.Errors));
        Assert.Equal(11, shortRange.CeruleumTanks);
        Assert.Equal(TimeSpan.FromHours(18), shortRange.Duration);
    }

    [Fact]
    public void StopsAreFoundInTheOnlyOrderTheDataHolds()
    {
        var distances = new OrderedRouteDistances([([4, 1, 5, 2, 3], 150u), ([1, 2], 40u)]);

        Assert.Equal([4u, 1u, 5u, 2u, 3u], distances.FindOrder([1, 2, 3, 4, 5]));
        Assert.Equal([4u, 1u, 5u, 2u, 3u], distances.FindOrder([4, 1, 5, 2, 3]));
        Assert.Equal([1u, 2u], distances.FindOrder([2, 1]));
        Assert.Null(distances.FindOrder([1, 3]));
        Assert.Null(distances.FindOrder([]));
        Assert.Null(distances.FindOrder([1, 2, 3, 4, 5, 6]));
    }

    [Fact]
    public void RouteMissingInEveryOrderSaysSo()
    {
        var build = this.catalog.ResolveBuild("SSSS", 10);
        var operations = new RouteOperationalCalculator(new Dictionary<uint, int>(), (_, _) => TimeSpan.FromHours(1));

        var result = this.validator.ValidateOrdered([1, 2], build, new HashSet<uint> { 1, 2 }, new OrderedRouteDistances([]), operations);

        Assert.Equal("This route is not in the voyage data.", Assert.Single(result.Errors));
    }

    [Fact]
    public void LockedAndAboveRankStopsKeepTheOrderedRoutePreview()
    {
        var distances = new OrderedRouteDistances([([1, 10], 150u)]);
        var operations = new RouteOperationalCalculator(new Dictionary<uint, int> { [1] = 4, [10] = 7 },
            (_, _) => TimeSpan.FromHours(18));

        var result = this.validator.ValidateOrdered([1, 10], this.catalog.ResolveBuild("SSSS", 5),
            new HashSet<uint> { 1 }, distances, operations);

        Assert.Equal(["Not unlocked: M110.", "Requires a higher rank: M110."], result.Errors);
        Assert.Equal(11, result.CeruleumTanks);
        Assert.Equal(TimeSpan.FromHours(18), result.Duration);
    }

    [Theory]
    [InlineData("Select at least one destination.")]
    [InlineData("A destination can only be selected once.", 1u, 1u)]
    [InlineData("Every destination must be on the same map.", 1u, 31u)]
    [InlineData("Unknown destinations: 999.", 1u, 999u)]
    [InlineData("A voyage can visit at most five destinations.", 1u, 2u, 3u, 4u, 5u, 6u)]
    public void InvalidRouteShapeSkipsOrderedLookupAndPreview(string expectedError, params uint[] route)
    {
        var operations = new RouteOperationalCalculator(new Dictionary<uint, int>(),
            (_, _) => throw new InvalidOperationException("Invalid routes have no duration."));

        var result = this.validator.ValidateOrdered(route, this.catalog.ResolveBuild("CCCC", 149),
            route.ToHashSet(), new OrderedRouteDistances([]), operations);

        Assert.Equal(expectedError, Assert.Single(result.Errors));
        Assert.Null(result.CeruleumTanks);
        Assert.Null(result.Duration);
    }

    [Fact]
    public void OrderedRouteDoesNotShowIncompleteFuelOrZeroDuration()
    {
        var distances = new OrderedRouteDistances([([1, 2], 150u), ([1, 2], 175u)]);
        var build = this.catalog.ResolveBuild("SSSS", 10) with { Range = 150 };
        var operations = new RouteOperationalCalculator(new Dictionary<uint, int> { [1] = 4 }, (_, _) => TimeSpan.Zero);

        var result = this.validator.ValidateOrdered([1, 2], build, new HashSet<uint> { 1, 2 }, distances, operations);

        Assert.True(result.IsRunnable);
        Assert.Null(result.CeruleumTanks);
        Assert.Null(result.Duration);
    }

    [Fact]
    public void RunnableRoutePreservesPlayerOrdering()
    {
        var build = this.catalog.ResolveBuild("CCCC", 149);
        var unlocked = Enumerable.Range(1, 149).Select(value => (uint)value).ToHashSet();

        var result = this.catalog.ValidateRoute([3, 1, 2], build, unlocked);

        Assert.True(result.IsRunnable);
        Assert.Equal([3u, 1u, 2u], result.Route);
        Assert.NotNull(result.Duration);
    }

    [Fact]
    public void LockedAndAboveRankDestinationsAreRejected()
    {
        var build = this.catalog.ResolveBuild("SSSS", 5);

        var result = this.catalog.ValidateRoute([1, 10], build, new HashSet<uint> { 1 });

        Assert.False(result.IsRunnable);
        Assert.Contains(result.Errors, error => error.StartsWith("Not unlocked", StringComparison.Ordinal));
        Assert.Contains(result.Errors, error => error.StartsWith("Requires a higher rank", StringComparison.Ordinal));
        Assert.Null(result.CeruleumTanks);
        Assert.Null(result.Duration);
    }

    [Fact]
    public void MixedMapsDuplicatesAndMoreThanFiveStopsAreRejected()
    {
        var build = this.catalog.ResolveBuild("CCCC", 149);
        var unlocked = Enumerable.Range(1, 149).Select(value => (uint)value).ToHashSet();

        var result = this.catalog.ValidateRoute([1, 1, 2, 3, 4, 31], build, unlocked);

        Assert.False(result.IsRunnable);
        Assert.Contains("A voyage can visit at most five destinations.", result.Errors);
        Assert.Contains("A destination can only be selected once.", result.Errors);
        Assert.Contains("Every destination must be on the same map.", result.Errors);
    }

    [Fact]
    public void RouteBeyondBuildRangeIsRejected()
    {
        var build = this.catalog.ResolveBuild("SSSS", 1) with { Range = 1 };

        var result = this.catalog.ValidateRoute([1], build, new HashSet<uint> { 1 });

        Assert.False(result.IsRunnable);
        Assert.Contains(result.Errors, error => error.Contains("current build", StringComparison.Ordinal));
    }

    [Fact]
    public void DestinationMetadataCanBeGroupedByMapAndFilteredByRank()
    {
        var destinations = this.catalog.RouteDestinations;

        Assert.NotEmpty(destinations);
        Assert.True(destinations.Select(destination => destination.MapId).Distinct().Count() > 1);
        Assert.All(destinations, destination => Assert.False(string.IsNullOrWhiteSpace(destination.Code)));
        Assert.All(destinations, destination => Assert.NotNull(destination.MapPosition));
        Assert.Contains(destinations, destination => destination.RequiredRank <= 5);
    }
}
