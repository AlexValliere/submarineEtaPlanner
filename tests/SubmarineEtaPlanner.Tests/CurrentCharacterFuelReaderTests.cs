using SubmarineEtaPlanner.Fuel;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class CurrentCharacterFuelReaderTests
{
    [Fact]
    public void ValidCharacterReturnsLiveImmutableObservationWithCallerTimestamp()
    {
        var data = new CurrentCharacterFuelData(
            CharacterId: 123,
            FreeCompanyId: 456,
            CharacterName: "Alpha Beta",
            World: "Cerberus",
            CeruleumTanks: 789);
        var suppliedAt = new DateTimeOffset(2026, 8, 9, 14, 30, 0, TimeSpan.FromHours(2));
        var reader = CreateReader(new FakeGameFuelInventoryReader(data));

        var observation = reader.TryRead(suppliedAt, []);

        Assert.NotNull(observation);
        Assert.Equal(data.CharacterId, observation.CharacterId);
        Assert.Equal(data.FreeCompanyId, observation.FreeCompanyId);
        Assert.Equal(data.CharacterName, observation.CharacterName);
        Assert.Equal(data.World, observation.World);
        Assert.Equal(data.CeruleumTanks, observation.CeruleumTanks);
        Assert.Equal(suppliedAt, observation.ObservedAtUtc);
        Assert.Equal(TimeSpan.Zero, observation.ObservedAtUtc.Offset);
        Assert.True(observation.IsLive);
        Assert.True(typeof(CharacterFuelObservation).IsSealed);
    }

    [Fact]
    public void NoPlayerReturnsNoObservation()
    {
        var reader = CreateReader(new FakeGameFuelInventoryReader(null));
        var warnings = new List<string>();

        var observation = reader.TryRead(DateTimeOffset.UtcNow, warnings);

        Assert.Null(observation);
        Assert.Empty(warnings);
    }

    [Fact]
    public void NoFreeCompanyIdReturnsNoObservation()
    {
        var reader = CreateReader(new FakeGameFuelInventoryReader(
            new CurrentCharacterFuelData(123, 0, "Alpha Beta", "Cerberus", 10)));
        var warnings = new List<string>();

        var observation = reader.TryRead(DateTimeOffset.UtcNow, warnings);

        Assert.Null(observation);
        Assert.Empty(warnings);
    }

    [Fact]
    public void ZeroTanksIsAValidObservation()
    {
        var reader = CreateReader(new FakeGameFuelInventoryReader(
            new CurrentCharacterFuelData(123, 456, "Alpha Beta", "Cerberus", 0)));

        var observation = reader.TryRead(DateTimeOffset.UtcNow, []);

        Assert.NotNull(observation);
        Assert.Equal(0, observation.CeruleumTanks);
    }

    [Fact]
    public void ReaderExceptionIsLoggedWarnedAndReturnsNoObservation()
    {
        var exception = new InvalidOperationException("Inventory unavailable");
        var logs = new List<(Exception Exception, string Message)>();
        var warnings = new List<string>();
        var reader = new CurrentCharacterFuelReader(
            new FakeGameFuelInventoryReader(null) { Failure = exception },
            (loggedException, message) => logs.Add((loggedException, message)));

        var observation = reader.TryRead(DateTimeOffset.UtcNow, warnings);

        Assert.Null(observation);
        var log = Assert.Single(logs);
        Assert.Same(exception, log.Exception);
        Assert.Equal("Failed to read current character ceruleum stock.", log.Message);
        Assert.Equal(
            ["The current character's ceruleum tank count could not be read."],
            warnings);
    }

    [Fact]
    public void RepeatedFailuresWarnOnceAndLogAgainAfterRecovery()
    {
        var inventory = new FakeGameFuelInventoryReader(
            new CurrentCharacterFuelData(123, 456, "Alpha Beta", "Cerberus", 10))
        {
            Failure = new InvalidOperationException("Inventory unavailable"),
        };
        var logs = new List<Exception>();
        var warnings = new List<string>();
        var reader = new CurrentCharacterFuelReader(inventory, (error, _) => logs.Add(error));
        var now = DateTimeOffset.UtcNow;

        Assert.Null(reader.TryRead(now, warnings));
        Assert.Null(reader.TryRead(now.AddSeconds(1), warnings));
        Assert.Same(inventory.Failure, Assert.Single(logs));
        Assert.Single(warnings);

        inventory.Failure = null;
        Assert.NotNull(reader.TryRead(now.AddSeconds(2), warnings));
        inventory.Failure = new InvalidOperationException("Inventory unavailable again");
        Assert.Null(reader.TryRead(now.AddSeconds(3), warnings));
        Assert.Equal(2, logs.Count);
        Assert.Same(inventory.Failure, logs[1]);
        Assert.Single(warnings);
    }

    [Fact]
    public void ZeroCharacterIdReturnsNoObservation()
    {
        var reader = CreateReader(new FakeGameFuelInventoryReader(
            new CurrentCharacterFuelData(0, 456, "Alpha Beta", "Cerberus", 10)));

        Assert.Null(reader.TryRead(DateTimeOffset.UtcNow, []));
    }

    private static CurrentCharacterFuelReader CreateReader(IGameFuelInventoryReader gameReader) =>
        new(gameReader, (_, _) => { });

    private sealed class FakeGameFuelInventoryReader(CurrentCharacterFuelData? data) : IGameFuelInventoryReader
    {
        public Exception? Failure { get; set; }

        public CurrentCharacterFuelData? TryRead() => Failure is { } error ? throw error : data;
    }
}
