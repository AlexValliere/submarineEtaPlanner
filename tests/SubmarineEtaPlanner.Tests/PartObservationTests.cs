using SubmarineEtaPlanner.Fuel;
using SubmarineEtaPlanner.Parts;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class PartObservationTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-19T13:00:00+02:00");

    [Fact]
    public void ScanConfirmationNeedsTheSameSourceAndQuantitiesAcrossPolls()
    {
        var source = Retainer(1) with { Counts = new Dictionary<int, int> { [1] = 2, [6] = 1 } };
        var next = source with
        {
            Counts = new Dictionary<int, int> { [6] = 1, [1] = 2 },
            ObservedAtUtc = Now.AddMilliseconds(500),
        };
        Assert.True(source.Matches(next));
        Assert.False(source.Matches(next with { RetainerId = 2 }));
        Assert.False(source.Matches(next with { CharacterId = 2 }));
        Assert.False(source.Matches(next with { FreeCompanyId = 20 }));
        Assert.False(source.Matches(next with { Counts = new Dictionary<int, int> { [6] = 2, [1] = 2 } }));
        Assert.False(Chest(1).Matches(Chest(2)));
    }

    [Fact]
    public void PartialReadsReplaceOnlyObservedTabsAndRetainersIncludingEmptyCounts()
    {
        var counts = new Dictionary<int, int> { [5] = 3 };
        var reader = new Reader { Sources = [Chest(1) with { Counts = counts }, Chest(2), Retainer(1), Chest(1, 20)] };
        var store = new Store();
        using var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        counts.Clear();
        Assert.Equal(3, coordinator.Observations.Single(item => item.SourceKey == (PartSourceKind.Chest, 10UL, 1)).Counts[5]);

        reader.Sources = [Chest(1) with { Counts = new Dictionary<int, int>() }];
        coordinator.Tick(Now.AddSeconds(1));
        reader.Sources = [];
        coordinator.Tick(Now.AddSeconds(2));
        Assert.Equal(4, store.Saved.Count);
        var tab = store.Saved.Single(item => item.SourceKey == (PartSourceKind.Chest, 10UL, 1));
        Assert.Empty(tab.Counts);
        Assert.Equal(Now.AddSeconds(1), tab.ObservedAtUtc);
        Assert.All(store.Saved.Except([tab]), item =>
        {
            Assert.Equal(Now, item.ObservedAtUtc);
            Assert.Single(item.Counts);
        });
    }

    [Fact]
    public void LiveCharacterReusesSnapshotUntilRefreshAndLogoutSavesLastConfirmedRead()
    {
        var reader = new Reader { Sources = [Character()] };
        var store = new Store();
        using var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        var first = coordinator.Observations;
        Assert.Equal(100UL, coordinator.LiveCharacterId);
        Assert.False(coordinator.ForgetObservation(Assert.Single(first)));
        coordinator.Tick(Now.AddMilliseconds(500));
        coordinator.Tick(Now.AddSeconds(59));
        Assert.Same(first, coordinator.Observations);
        coordinator.Tick(Now.AddMinutes(1));
        Assert.Equal(Now.AddMinutes(1), Assert.Single(coordinator.Observations).ObservedAtUtc);
        Assert.Equal(1, store.SaveCount);
        coordinator.Tick(Now.AddSeconds(71));
        reader.Sources = [];
        coordinator.Tick(Now.AddSeconds(75));
        Assert.Null(coordinator.LiveCharacterId);
        var offline = Assert.Single(store.Saved);
        Assert.Equal(Now.AddSeconds(71), offline.ObservedAtUtc);
        Assert.Equal(1, offline.Counts[5]);
        Assert.False(coordinator.ForgetObservation(Assert.Single(first)));
        Assert.True(coordinator.ForgetObservation(offline));
        Assert.Empty(store.Saved);
    }

    [Fact]
    public void LiveLabelFollowsConfirmedPersonalBagsAndClearsWhenUnavailable()
    {
        var reader = new Reader { Sources = [Retainer(100), Character()] };
        var lookups = new List<ulong>();
        using var coordinator = new PartObservationCoordinator(reader, new Store(), [], id =>
        {
            lookups.Add(id);
            return id == 10 ? "FLEET" : null;
        });
        coordinator.Tick(Now);
        Assert.True(coordinator.LiveCharacter?.IsCharacter);
        Assert.Equal("FLEET", coordinator.LiveFcLabel);
        coordinator.Tick(Now.AddSeconds(1));
        Assert.Equal(10UL, Assert.Single(lookups));

        reader.Sources = [Character() with { FreeCompanyId = 20 }];
        coordinator.Tick(Now.AddSeconds(2));
        Assert.Equal(20UL, coordinator.LiveCharacter?.FreeCompanyId);
        Assert.Null(coordinator.LiveFcLabel);
        reader.Sources = [Character() with { FreeCompanyId = 0 }];
        coordinator.Tick(Now.AddSeconds(3));
        Assert.Equal(new ulong[] { 10, 20 }, lookups);
        reader.Sources = [Character()];
        coordinator.Tick(Now.AddSeconds(4));
        Assert.Equal("FLEET", coordinator.LiveFcLabel);
        reader.Sources = [];
        coordinator.Tick(Now.AddSeconds(5));
        Assert.Null(coordinator.LiveCharacter);
        Assert.Null(coordinator.LiveFcLabel);
    }

    [Fact]
    public void LegacyBagsGainAndPersistADelayedFcTagWithoutAnInventoryChange()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Path, """
            {"Version":1,"Sources":[{"FreeCompanyId":10,"ChestTab":0,"CharacterId":100,
                "CharacterName":"Player","World":"Cerberus","RetainerId":0,"RetainerName":"",
                "Counts":{"5":1},"ObservedAtUtc":"2026-01-01T10:00:00Z"}]}
            """);
        var warnings = new List<string>();
        string? tag = null;
        using var coordinator = new PartObservationCoordinator(new Reader { Sources = [Character()] },
            new JsonPartObservationStore(directory.Path), warnings, _ => tag);
        Assert.Null(Assert.Single(coordinator.Observations).FreeCompanyTag);
        coordinator.Tick(Now);
        tag = " FLEET ";
        coordinator.Tick(Now.AddSeconds(1));

        var offline = new JsonPartObservationStore(directory.Path).Load(warnings);
        var saved = Assert.Single(offline);
        Assert.Equal("FLEET", saved.FreeCompanyTag);
        Assert.Equal("FLEET - Cerberus", Assert.Single(Planner.PartCompany.FromObservations(offline)).DisplayName);
        Assert.Equal(1, saved.Counts[5]);
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(20UL)]
    public void MissingTagKeepsTheSavedTagOnlyWhileMembershipMatches(ulong nextFc)
    {
        var store = new Store();
        var reader = new Reader { Sources = [Character()] };
        using (var first = new PartObservationCoordinator(reader, store, [], _ => "FLEET"))
            first.Tick(Now);

        using var coordinator = new PartObservationCoordinator(reader, store, [], _ => null);
        reader.Sources = [Character() with { Counts = Counts(5, 2) }];
        coordinator.Tick(Now.AddSeconds(1));
        Assert.Equal("FLEET", Assert.Single(store.Saved).FreeCompanyTag);
        reader.Sources = [Character() with { FreeCompanyId = nextFc }];
        coordinator.Tick(Now.AddSeconds(2));
        var moved = Assert.Single(store.Saved);
        Assert.Equal(nextFc, moved.FreeCompanyId);
        Assert.Null(moved.FreeCompanyTag);
    }

    [Fact]
    public void SwitchingCharactersPreservesIndependentBagsAndDisposeFlushesTheLastPoll()
    {
        var reader = new Reader { Sources = [Character(), Retainer(100), Chest(1)] };
        var store = new Store();
        var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        reader.Sources = [Character()];
        coordinator.Tick(Now.AddSeconds(1));
        reader.Sources = [Character(200) with { Counts = Counts(7, 3) }];
        coordinator.Tick(Now.AddSeconds(2));
        Assert.Equal(200UL, coordinator.LiveCharacterId);
        Assert.Equal(4, store.Saved.Count);
        var first = store.Saved.Single(item => item.IsCharacter && item.CharacterId == 100);
        Assert.Equal(Now.AddSeconds(1), first.ObservedAtUtc);
        Assert.True(coordinator.ForgetObservation(first));
        Assert.Equal(2, store.Saved.Single(item => item.IsRetainer).Counts[7]);
        Assert.False(coordinator.ForgetObservation(store.Saved.Single(item => item.IsCharacter)));
        coordinator.Tick(Now.AddSeconds(3));
        coordinator.Dispose();
        var second = store.Saved.Single(item => item.IsCharacter);
        Assert.Equal(Now.AddSeconds(3), second.ObservedAtUtc);
        Assert.Equal(3, second.Counts[7]);
    }

    [Fact]
    public void ConfirmedTransfersReplaceBothInventoriesAndStorageCloseStillFlushesWithLiveBags()
    {
        var empty = Character() with { Counts = new Dictionary<int, int>() };
        var reader = new Reader { Sources = [empty, Chest(1)] };
        var store = new Store();
        using var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        reader.Sources = [Character(), Chest(1) with { Counts = empty.Counts }];
        coordinator.Tick(Now.AddSeconds(1));
        Assert.Equal(1, store.Saved.Single(item => item.IsCharacter).Counts[5]);
        Assert.Empty(store.Saved.Single(item => item.IsChest).Counts);
        reader.Sources = [empty, Retainer(1) with { Counts = Counts(5, 1) }];
        coordinator.Tick(Now.AddSeconds(2));
        coordinator.Tick(Now.AddSeconds(3));
        reader.Sources = [empty];
        coordinator.Tick(Now.AddSeconds(4));
        Assert.Equal(1, store.Saved.Sum(item => item.Counts.GetValueOrDefault(5)));
        Assert.Empty(store.Saved.Single(item => item.IsCharacter).Counts);
        Assert.Equal(Now.AddSeconds(3), store.Saved.Single(item => item.IsRetainer).ObservedAtUtc);
        Assert.Equal(100UL, coordinator.LiveCharacterId);
    }

    [Fact]
    public void ConfirmedDepartureAndRejoiningMoveOnlyThatCharactersInventories()
    {
        var unassigned = Character() with { FreeCompanyId = 0 };
        var reader = new Reader { Sources = [unassigned] };
        var store = new Store();
        using var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        Assert.Empty(coordinator.Observations);
        reader.Sources = [Character(), Retainer(1), Retainer(2) with { CharacterId = 200 }, Chest(1)];
        coordinator.Tick(Now.AddSeconds(1));
        reader.Sources = [unassigned];
        coordinator.Tick(Now.AddSeconds(2));
        Assert.Equal(2, store.Saved.Count(item => item.FreeCompanyId == 0));
        Assert.All(store.Saved.Where(item => item.CharacterId != 100), item => Assert.Equal(10UL, item.FreeCompanyId));
        reader.Sources = [Character() with { FreeCompanyId = 20, CharacterName = "Renamed" }];
        coordinator.Tick(Now.AddSeconds(3));
        Assert.Equal(2, store.Saved.Count(item => item.FreeCompanyId == 20));
        var retainer = store.Saved.Single(item => item.RetainerId == 1);
        Assert.Equal(20UL, retainer.FreeCompanyId);
        Assert.Equal("Renamed", retainer.CharacterName);
        Assert.Equal(Now.AddSeconds(1), retainer.ObservedAtUtc);
    }

    [Fact]
    public void ExistingChestAndRetainerJsonAcceptsPersonalBagsWithoutMigration()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Path, """
            {"Version":1,"Sources":[
                {"FreeCompanyId":10,"ChestTab":1,"CharacterId":0,"CharacterName":"","World":"",
                 "RetainerId":0,"RetainerName":"","Counts":{"5":2},"ObservedAtUtc":"2026-01-01T10:00:00Z"},
                {"FreeCompanyId":10,"ChestTab":0,"CharacterId":100,"CharacterName":"Player","World":"Cerberus",
                 "RetainerId":100,"RetainerName":"Retainer","Counts":{"7":1},"ObservedAtUtc":"2026-01-01T10:00:00Z"}
            ]}
            """);
        var reader = new Reader { Sources = [Character()] };
        var store = new JsonPartObservationStore(directory.Path);
        var warnings = new List<string>();
        using (var coordinator = new PartObservationCoordinator(reader, store, warnings))
        {
            Assert.Equal(2, coordinator.Observations.Count);
            coordinator.Tick(Now);
        }
        using var offline = new PartObservationCoordinator(new Reader(), store, warnings);
        Assert.Null(offline.LiveCharacterId);
        Assert.Equal(1, offline.Observations.Single(item => item.IsCharacter).Counts[5]);
        Assert.Equal(2, offline.Observations.Single(item => item.IsChest).Counts[5]);
        Assert.Equal(1, offline.Observations.Single(item => item.IsRetainer).Counts[7]);
        Assert.Empty(warnings);
    }

    [Fact]
    public void RetainersFollowTheirOwnerButKeepSeparateCountsAndObservationTimes()
    {
        var reader = new Reader { Sources = [Retainer(1), Retainer(2), Retainer(3) with { CharacterId = 200 }, Chest(1)] };
        var store = new Store();
        using var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        var previous = coordinator.Observations.Single(item => item.RetainerId == 2);

        reader.Sources = [Retainer(1) with { FreeCompanyId = 20, CharacterName = "Renamed", Counts = Counts(6, 4) }];
        coordinator.Tick(Now.AddSeconds(1));
        Assert.Equal(4, store.Saved.Count);
        var moved = store.Saved.Single(item => item.RetainerId == 2);
        Assert.Equal(previous with { FreeCompanyId = 20, CharacterName = "Renamed" }, moved);
        Assert.Equal(4, store.Saved.Single(item => item.RetainerId == 1).Counts[6]);
        Assert.Equal(2, store.Saved.Count(item => item.FreeCompanyId == 10));

        Assert.False(coordinator.ForgetObservation(previous));
        Assert.True(coordinator.ForgetObservation(moved));
        Assert.False(coordinator.ForgetObservation(moved));
        Assert.Equal(3, store.Saved.Count);
        Assert.DoesNotContain(store.Saved, item => item.RetainerId == 2);
    }

    [Fact]
    public void InvalidOrFailedReadsDoNotEraseValidStock()
    {
        var reader = new Reader { Sources = [Character(), Chest(1), Retainer(1)] };
        var warnings = new List<string>();
        using var coordinator = new PartObservationCoordinator(reader, new Store(), warnings);
        coordinator.Tick(Now);
        var original = coordinator.Observations;
        reader.Sources =
        [
            Chest(6), Chest(1, 0), Chest(1) with { Counts = Counts(41, 1) },
            Retainer(0), Retainer(1) with { Counts = Counts(1, -1) }, Retainer(1) with { CharacterId = 0 },
            Character(0), Character() with { CharacterName = "" }, Character() with { World = " " },
            Character() with { Counts = Counts(1, 0) }, Character() with { Counts = Counts(0, 1) },
        ];
        coordinator.Tick(Now.AddSeconds(1));
        reader.Fail = true;
        coordinator.Tick(Now.AddSeconds(2));
        coordinator.Tick(Now.AddSeconds(3));
        Assert.Single(warnings);
        Assert.Equal(original, coordinator.Observations);
    }

    [Fact]
    public void PollingAndWritesAreThrottledAndClosingAnInventoryFlushesTheLastTimestamp()
    {
        var reader = new Reader { Sources = [Chest(1)] };
        var store = new Store();
        using var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        coordinator.Tick(Now.AddMilliseconds(10));
        coordinator.Tick(Now.AddSeconds(1));
        Assert.Equal(2, reader.ReadCount);
        Assert.Equal(1, store.SaveCount);
        Assert.False(coordinator.ForgetObservation(Assert.Single(store.Saved)));
        reader.Sources = [];
        coordinator.Tick(Now.AddSeconds(2));
        Assert.Equal(2, store.SaveCount);
        Assert.Equal(Now.AddSeconds(1), Assert.Single(store.Saved).ObservedAtUtc);
    }

    [Fact]
    public void SaveFailureRetriesWhenNoInventoryIsOpenAndDisposeFlushesPendingChanges()
    {
        var reader = new Reader { Sources = [Chest(1)] };
        var store = new Store { Fail = true };
        var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        Assert.Contains("Automatic retry", coordinator.StorageStatus.Notice("Parts"));
        reader.Sources = [];
        coordinator.Tick(Now.AddSeconds(29));
        Assert.Equal(1, store.SaveCount);
        store.Fail = false;
        coordinator.Tick(Now.AddSeconds(30));
        Assert.Single(store.Saved);
        Assert.Null(coordinator.StorageStatus.Notice("Parts"));
        reader.Sources = [Chest(1)];
        coordinator.Tick(Now.AddSeconds(31));
        coordinator.Dispose();
        Assert.Equal(Now.AddSeconds(31), Assert.Single(store.Saved).ObservedAtUtc);
        Assert.False(coordinator.ForgetObservation(Assert.Single(store.Saved)));
    }

    [Fact]
    public void JsonRoundTripPreservesLatestSourceCountsAndUtcTimestamps()
    {
        using var directory = new TempDirectory();
        var store = new JsonPartObservationStore(directory.Path);
        var warnings = new List<string>();
        Assert.Empty(store.Load(warnings));
        Assert.True(store.Save([Retainer(1), Chest(5) with { Counts = Counts(40, 2) },
            Chest(5) with { ObservedAtUtc = Now.AddDays(-1) }, Retainer(2)], warnings));
        var read = store.Load(warnings);
        Assert.Equal(3, read.Count);
        Assert.Equal(2, read.Single(item => item.ChestTab == 5).Counts[40]);
        Assert.All(read, item => Assert.True(Now.ToUniversalTime().EqualsExact(item.ObservedAtUtc)));
        Assert.Empty(warnings);
        var original = File.ReadAllText(directory.Path);
        var failing = new JsonPartObservationStore(directory.Path, new FailingWriter());
        Assert.False(failing.Save([], warnings));
        Assert.False(failing.Save([], warnings));
        Assert.Single(warnings);
        Assert.Equal(original, File.ReadAllText(directory.Path));
    }

    [Fact]
    public void FutureFormatsRemainUntouchedEvenAfterAnInMemoryScan()
    {
        using var directory = new TempDirectory();
        const string future = """{"Version":2,"Sources":{}}""";
        File.WriteAllText(directory.Path, future);
        var reader = new Reader { Sources = [Chest(1)] };
        var store = new JsonPartObservationStore(directory.Path);
        var coordinator = new PartObservationCoordinator(reader, store, []);
        coordinator.Tick(Now);
        Assert.True(coordinator.StorageStatus.WritesBlocked);
        Assert.False(coordinator.ForgetObservation(Assert.Single(coordinator.Observations)));
        coordinator.Dispose();
        Assert.False(store.Save([], []));
        Assert.Equal(future, File.ReadAllText(directory.Path));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{\"Sources\":[{\"ChestTab\":1}]}")]
    [InlineData("{\"Sources\":null}")]
    public void CorruptJsonIsPreservedBeforeResumingSaves(string corrupt)
    {
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Path, corrupt);
        var store = new JsonPartObservationStore(directory.Path);
        Assert.Empty(store.Load([]));
        var backup = Assert.Single(Directory.GetFiles(directory.Root, "*.corrupt-*.json"));
        Assert.Equal(corrupt, File.ReadAllText(backup));
        Assert.True(store.Save([Chest(1)], []));
    }

    private static Dictionary<int, int> Counts(int part, int amount) => new() { [part] = amount };
    private static PartObservation Chest(int tab, ulong company = 10)
        => new(company, tab, 0, "", "", 0, "", Counts(5, 1), Now);
    private static PartObservation Retainer(ulong id)
        => new(10, 0, 100, "Player", "Cerberus", id, "Retainer", Counts(7, 2), Now);
    private static PartObservation Character(ulong id = 100)
        => new(10, 0, id, "Player", "Cerberus", 0, "", Counts(5, 1), Now);

    private sealed class Reader : IPartInventoryReader
    {
        public IReadOnlyList<PartObservation> Sources { get; set; } = [];
        public bool Fail { get; set; }
        public int ReadCount { get; private set; }
        public IReadOnlyList<PartObservation> Read(DateTimeOffset now, ICollection<string> warnings)
        {
            ReadCount++;
            return Fail ? throw new InvalidOperationException() : Sources;
        }
    }

    private sealed class Store : IPartObservationStore
    {
        public IReadOnlyList<PartObservation> Saved { get; private set; } = [];
        public bool Fail { get; set; }
        public int SaveCount { get; private set; }
        public bool WritesBlocked => false;
        public IReadOnlyList<PartObservation> Load(ICollection<string> warnings) => Saved;
        public bool Save(IReadOnlyList<PartObservation> observations, ICollection<string> warnings)
        {
            SaveCount++;
            if (Fail) return false;
            Saved = observations;
            return true;
        }
    }

    private sealed class FailingWriter : IAtomicFileWriter
    {
        public void Write(string destinationPath, Action<Stream> writeContent) => throw new IOException();
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("seta-parts-").FullName;
        public string Path => System.IO.Path.Combine(Root, "submarine-parts.json");
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
