using SubmarineEtaPlanner.Fuel;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class FuelObservationCoordinatorTests
{
    [Fact]
    public void SwitchingCharactersPreservesTheOtherCharactersObservation()
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore();
        using var coordinator = CreateCoordinator(reader, store);

        coordinator.Tick(Utc(0));
        reader.Current = Observation(2, 20, 200, Utc(1));
        coordinator.Tick(Utc(1));

        Assert.Equal(2, coordinator.Observations.Count);
        Assert.Equal([1UL, 2UL], coordinator.Observations.Select(item => item.CharacterId));
        Assert.False(coordinator.Observations.Single(item => item.CharacterId == 1).IsLive);
        Assert.True(coordinator.Observations.Single(item => item.CharacterId == 2).IsLive);
        Assert.Equal(2, store.Saves.Count);
    }

    [Fact]
    public void TankCountChangeReplacesCharacterAndSavesImmediately()
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore();
        using var coordinator = CreateCoordinator(reader, store);
        coordinator.Tick(Utc(0));

        reader.Current = Observation(1, 10, 125, Utc(1));
        coordinator.Tick(Utc(1));

        Assert.Equal(125, Assert.Single(coordinator.Observations).CeruleumTanks);
        Assert.Equal(2, store.Saves.Count);
        Assert.Equal(125, Assert.Single(store.Saves[1]).CeruleumTanks);
    }

    [Fact]
    public void FreeCompanyChangeReplacesOldAssociationRatherThanDuplicatingCharacter()
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore();
        using var coordinator = CreateCoordinator(reader, store);
        coordinator.Tick(Utc(0));

        reader.Current = Observation(1, 99, 100, Utc(1));
        coordinator.Tick(Utc(1));

        var current = Assert.Single(coordinator.Observations);
        Assert.Equal(99UL, current.FreeCompanyId);
        Assert.DoesNotContain(coordinator.Observations, item => item.FreeCompanyId == 10);
        Assert.Equal(2, store.Saves.Count);
    }

    [Fact]
    public void PollingIntervalThrottlesReadsAndMaterialChangeSaves()
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore();
        using var coordinator = CreateCoordinator(reader, store);
        coordinator.Tick(Utc(0));
        reader.Current = Observation(1, 10, 200, Utc(0));

        coordinator.Tick(Utc(0).AddMilliseconds(999));

        Assert.Equal(1, reader.ReadCount);
        Assert.Single(store.Saves);
        Assert.Equal(100, Assert.Single(coordinator.Observations).CeruleumTanks);

        coordinator.Tick(Utc(0).AddSeconds(1));
        Assert.Equal(2, reader.ReadCount);
        Assert.Equal(2, store.Saves.Count);
        Assert.Equal(200, Assert.Single(coordinator.Observations).CeruleumTanks);
    }

    [Fact]
    public void UnchangedObservationDoesNotSaveAgainBeforeTimestampRefresh()
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore();
        using var coordinator = CreateCoordinator(reader, store);
        coordinator.Tick(Utc(0));

        coordinator.Tick(Utc(1));

        Assert.Equal(2, reader.ReadCount);
        Assert.Single(store.Saves);
        Assert.Equal(Utc(1), coordinator.LiveObservation?.ObservedAtUtc);
    }

    [Fact]
    public void UnchangedObservationRefreshesPersistedTimestampPeriodically()
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore();
        using var coordinator = CreateCoordinator(reader, store);
        coordinator.Tick(Utc(0));

        coordinator.Tick(Utc(10).AddSeconds(-1));
        Assert.Single(store.Saves);
        coordinator.Tick(Utc(10));

        Assert.Equal(2, store.Saves.Count);
        Assert.Equal(Utc(10), Assert.Single(store.Saves[1]).ObservedAtUtc);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedSaveRetriesTheLatestObservationAfterBackoffEvenIfLoggedOut(bool loggedIn)
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore();
        using var coordinator = CreateCoordinator(reader, store);
        coordinator.Tick(Utc(0));
        store.FailSave = true;
        reader.Current = Observation(1, 10, 95, Utc(1));
        coordinator.Tick(Utc(1));

        store.FailSave = false;
        reader.Current = Observation(1, 10, 90, Utc(1));
        coordinator.Tick(Utc(1).AddSeconds(1));
        if (!loggedIn)
            reader.Current = null;
        coordinator.Tick(Utc(1).AddSeconds(29));
        Assert.Equal(2, store.SaveAttempts);
        Assert.Single(store.Saves);

        coordinator.Tick(Utc(1).AddSeconds(30));
        Assert.Equal(3, store.SaveAttempts);
        coordinator.Tick(Utc(2));
        Assert.Equal(3, store.SaveAttempts);
        Assert.Equal(2, store.Saves.Count);
        Assert.Equal(90, Assert.Single(store.Saves[1]).CeruleumTanks);
    }

    [Fact]
    public void DisposeRetriesFailedSaveWithoutWaitingForBackoff()
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore { FailSave = true };
        var coordinator = CreateCoordinator(reader, store);
        coordinator.Tick(Utc(0));
        store.FailSave = false;

        coordinator.Dispose();

        Assert.Equal(2, store.SaveAttempts);
        Assert.Equal(100, Assert.Single(Assert.Single(store.Saves)).CeruleumTanks);
    }

    [Fact]
    public void CurrentLiveObservationSupersedesItsStoredCopy()
    {
        var stored = Observation(1, 10, 80, Utc(0)) with { IsLive = false };
        var reader = new FakeReader(Observation(1, 10, 100, Utc(5)));
        var store = new RecordingStore([stored]);
        using var coordinator = CreateCoordinator(reader, store);

        coordinator.Tick(Utc(5));

        var observation = Assert.Single(coordinator.Observations);
        Assert.Same(observation, coordinator.LiveObservation);
        Assert.True(observation.IsLive);
        Assert.Equal(100, observation.CeruleumTanks);
        Assert.Equal(Utc(5), observation.ObservedAtUtc);
    }

    [Fact]
    public void LoadedDuplicateCharactersAreNormalizedBeforeLiveUpdates()
    {
        CharacterFuelObservation[] loaded =
        [
            Observation(1, 10, 80, Utc(0)),
            Observation(1, 20, 90, Utc(1)),
        ];
        var store = new RecordingStore(loaded);
        using var coordinator = CreateCoordinator(new FakeReader(null), store);

        var normalized = Assert.Single(coordinator.Observations);
        Assert.Equal(20UL, normalized.FreeCompanyId);
        Assert.Equal(90, normalized.CeruleumTanks);
        Assert.False(normalized.IsLive);
    }

    [Fact]
    public void DisposeFlushesTheLatestUnchangedTimestampPendingInMemory()
    {
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var store = new RecordingStore();
        var coordinator = CreateCoordinator(reader, store);
        coordinator.Tick(Utc(0));
        coordinator.Tick(Utc(1));

        coordinator.Dispose();

        Assert.Equal(2, store.Saves.Count);
        Assert.Equal(Utc(1), Assert.Single(store.Saves[1]).ObservedAtUtc);
    }

    [Fact]
    public void ForgettingAnObservationDeletesOnlyThatLocalSnapshotAndSavesImmediately()
    {
        var stored = new[]
        {
            Observation(1, 10, 100, Utc(0)) with { IsLive = false },
            Observation(2, 10, 200, Utc(1)) with { IsLive = false },
        };
        var store = new RecordingStore(stored);
        using var coordinator = CreateCoordinator(new FakeReader(null), store);

        var forgotten = coordinator.ForgetObservation(1);

        Assert.True(forgotten);
        var remaining = Assert.Single(coordinator.Observations);
        Assert.Equal(2UL, remaining.CharacterId);
        var saved = Assert.Single(store.Saves);
        Assert.Equal(2UL, Assert.Single(saved).CharacterId);
    }

    [Fact]
    public void FailedFuelRemovalStaysVisibleUntilTheOfflineRetrySavesOnlyTheRemainingCharacter()
    {
        var store = new RecordingStore([Observation(1, 10, 100, Utc(0)), Observation(2, 10, 200, Utc(0))])
        {
            FailSave = true,
        };
        using var coordinator = CreateCoordinator(new FakeReader(null), store);
        Assert.Null(coordinator.StorageStatus.Notice("Fuel records"));
        Assert.True(coordinator.ForgetObservation(1));
        var retry = Assert.IsType<DateTimeOffset>(coordinator.StorageStatus.RetryAtUtc);
        Assert.Contains("Automatic retry", coordinator.StorageStatus.Notice("Fuel records"));
        Assert.Equal(2UL, Assert.Single(coordinator.Observations).CharacterId);
        store.FailSave = false;
        coordinator.Tick(retry.AddSeconds(-1));
        Assert.Equal(1, store.SaveAttempts);
        coordinator.Tick(retry);
        Assert.Equal(2UL, Assert.Single(Assert.Single(store.Saves)).CharacterId);
        Assert.Null(coordinator.StorageStatus.Notice("Fuel records"));
    }

    [Fact]
    public void ACharacterThatBecameLiveBeforeConfirmationCannotBeForgotten()
    {
        var observation = Observation(1, 10, 100, Utc(0));
        var store = new RecordingStore([observation]);
        using var coordinator = CreateCoordinator(new FakeReader(observation), store);
        Assert.False(Assert.Single(coordinator.Observations).IsLive);
        coordinator.Tick(Utc(0));
        Assert.False(coordinator.ForgetObservation(1));
        Assert.True(Assert.Single(coordinator.Observations).IsLive);
        Assert.Single(store.Saves);
    }

    [Fact]
    public void BlockedFuelFileShowsReloadGuidanceAndNeverSchedulesAnUnsafeRetry()
    {
        var store = new RecordingStore { WritesBlocked = true };
        var reader = new FakeReader(Observation(1, 10, 100, Utc(0)));
        var coordinator = CreateCoordinator(reader, store);
        Assert.Contains("reload", coordinator.StorageStatus.Notice("Fuel records"));
        coordinator.Tick(Utc(0));
        reader.Current = null;
        coordinator.Tick(Utc(1));
        Assert.False(coordinator.ForgetObservation(1));
        Assert.Null(coordinator.StorageStatus.RetryAtUtc);
        coordinator.Dispose();
        Assert.Equal(0, store.SaveAttempts);
    }

    [Fact]
    public void ForgettingUnknownObservationDoesNotRewriteStore()
    {
        var store = new RecordingStore([Observation(1, 10, 100, Utc(0))]);
        using var coordinator = CreateCoordinator(new FakeReader(null), store);

        Assert.False(coordinator.ForgetObservation(99));
        Assert.Empty(store.Saves);
    }

    private static FuelObservationCoordinator CreateCoordinator(
        ICurrentCharacterFuelReader reader,
        IFuelObservationStore store) =>
        new(reader, store, []);

    private static CharacterFuelObservation Observation(
        ulong characterId,
        ulong freeCompanyId,
        int tanks,
        DateTimeOffset observedAt) =>
        new(characterId, freeCompanyId, $"Character {characterId}", "Cerberus", tanks, observedAt, IsLive: true);

    private static DateTimeOffset Utc(int minute) =>
        new DateTimeOffset(2026, 8, 9, 14, 0, 0, TimeSpan.Zero).AddMinutes(minute);

    private sealed class FakeReader(CharacterFuelObservation? current) : ICurrentCharacterFuelReader
    {
        public CharacterFuelObservation? Current { get; set; } = current;

        public int ReadCount { get; private set; }

        public CharacterFuelObservation? TryRead(
            DateTimeOffset now,
            ICollection<string> warnings)
        {
            ReadCount++;
            return Current;
        }
    }

    private sealed class RecordingStore(IEnumerable<CharacterFuelObservation>? loaded = null) : IFuelObservationStore
    {
        private readonly CharacterFuelObservation[] loaded = loaded?.ToArray() ?? [];

        public List<CharacterFuelObservation[]> Saves { get; } = [];
        public int SaveAttempts { get; private set; }
        public bool FailSave { get; set; }
        public bool WritesBlocked { get; init; }

        public IReadOnlyList<CharacterFuelObservation> Load(ICollection<string> warnings) => this.loaded;

        public bool Save(
            IReadOnlyList<CharacterFuelObservation> observations,
            ICollection<string> warnings)
        {
            SaveAttempts++;
            if (FailSave)
                return false;
            Saves.Add(observations.ToArray());
            return true;
        }
    }
}
