using SubmarineEtaPlanner.Balances;
using SubmarineEtaPlanner.Fuel;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class JsonBalanceObservationStoreTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-26T10:00:00Z");

    [Fact]
    public void RoundTripKeepsSeparateBalancesAndClearsLiveState()
    {
        using var directory = new TempDirectory();
        var store = new JsonBalanceObservationStore(directory.Path);
        var snapshot = new GilBalanceSnapshot(
            [new(1, 10, "Character One", "Cerberus", 0, Now, true)],
            [new(10, 12345, Now.AddMinutes(-10))]);
        var warnings = new List<string>();
        Assert.True(store.Save(snapshot, warnings));
        var read = store.Load(warnings);
        Assert.Equal(0, Assert.Single(read.Characters).Gil);
        Assert.False(Assert.Single(read.Characters).IsLive);
        Assert.Equal(Now, read.Characters[0].ObservedAtUtc);
        Assert.Equal(12345, Assert.Single(read.Chests).Gil);
        Assert.Empty(warnings);
    }

    [Fact]
    public void WalletChoicesRoundTripAlongsideLegacyRecordsWithoutAChoice()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Path, """
            {"Version":1,"Characters":[{"CharacterId":1,"FreeCompanyId":10,"CharacterName":"One",
              "World":"Cerberus","Gil":100,"ObservedAtUtc":"2026-10-26T10:00:00Z","IsLive":false}],"Chests":[]}
            """);
        var warnings = new List<string>();
        var store = new JsonBalanceObservationStore(directory.Path);
        var legacy = Assert.Single(store.Load(warnings).Characters);
        Assert.Null(legacy.IncludeInTotals);

        var snapshot = new GilBalanceSnapshot([
            legacy,
            new(2, 0, "Two", "Cerberus", 200, Now, false) { IncludeInTotals = true },
            new(3, 10, "Three", "Cerberus", 300, Now, false) { IncludeInTotals = false },
        ], []);
        Assert.True(store.Save(snapshot, warnings));
        Assert.Equal(snapshot.Characters, store.Load(warnings).Characters);
        Assert.Empty(warnings);
    }

    [Fact]
    public void ReadLockPreservesTheExistingFileUntilReload()
    {
        using var directory = new TempDirectory();
        var store = new JsonBalanceObservationStore(directory.Path);
        var warnings = new List<string>();
        Assert.Empty(store.Load(warnings).Characters);
        Assert.False(store.WritesBlocked);
        Assert.Empty(warnings);
        Assert.True(store.Save(new([new(1, 10, "One", "Cerberus", 100, Now, false)], []), warnings));
        var original = File.ReadAllText(directory.Path);
        using (File.Open(directory.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Empty(store.Load(warnings).Characters);
        Assert.True(store.WritesBlocked);
        Assert.False(store.Save(GilBalanceSnapshot.Empty, warnings));
        Assert.Equal(original, File.ReadAllText(directory.Path));
        Assert.Equal(100, Assert.Single(store.Load(warnings).Characters).Gil);
        Assert.False(store.WritesBlocked);
    }

    [Fact]
    public void UnversionedBalancesLoadWithTheOriginalSchema()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Path, """
            {"Chests":[{"FreeCompanyId":10,"Gil":135,"ObservedAtUtc":"2026-10-26T10:00:00Z"}]}
            """);
        var warnings = new List<string>();
        var store = new JsonBalanceObservationStore(directory.Path);

        Assert.Equal(135, Assert.Single(store.Load(warnings).Chests).Gil);
        Assert.False(store.WritesBlocked);
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData("{\"Version\":99,\"Characters\":[],\"Chests\":[]}")]
    [InlineData("{\"Version\":99,\"Characters\":{}}")]
    [InlineData("{\"Chests\":{},\"Version\":99}")]
    public void FutureVersionCannotBeOverwritten(string original)
    {
        using var directory = new TempDirectory();
        File.WriteAllText(directory.Path, original);
        var warnings = new List<string>();
        var store = new JsonBalanceObservationStore(directory.Path);
        Assert.Empty(store.Load(warnings).Characters);
        Assert.True(store.WritesBlocked);
        Assert.False(store.Save(GilBalanceSnapshot.Empty, warnings));
        Assert.Equal(original, File.ReadAllText(directory.Path));
        Assert.Empty(Directory.GetFiles(directory.Directory, "*.corrupt-*.json"));
        Assert.Single(warnings);
    }

    [Fact]
    public void MissingRequiredWalletAmountIsPreservedAsCorruptInsteadOfBecomingZero()
    {
        using var directory = new TempDirectory();
        const string corrupt = "{\"Version\":1,\"Characters\":[{\"CharacterId\":1,\"FreeCompanyId\":10,\"CharacterName\":\"One\",\"World\":\"Cerberus\",\"ObservedAtUtc\":\"2026-10-26T10:00:00Z\",\"IsLive\":false}],\"Chests\":[]}";
        File.WriteAllText(directory.Path, corrupt);
        var warnings = new List<string>();
        var store = new JsonBalanceObservationStore(directory.Path);
        Assert.Empty(store.Load(warnings).Characters);
        var preserved = Assert.Single(Directory.GetFiles(directory.Directory, "gil-balances.corrupt-*.json"));
        Assert.Equal(corrupt, File.ReadAllText(preserved));
        Assert.True(store.Save(GilBalanceSnapshot.Empty, warnings));
    }

    [Fact]
    public void FailedAtomicWritePreservesPreviousFileAndDeduplicatesWarnings()
    {
        using var directory = new TempDirectory();
        const string original = "{\"Version\":1,\"Characters\":[],\"Chests\":[]}";
        File.WriteAllText(directory.Path, original);
        var store = new JsonBalanceObservationStore(directory.Path, new FailingWriter(), () => Now);
        var warnings = new List<string>();
        store.Load(warnings);
        Assert.False(store.Save(GilBalanceSnapshot.Empty, warnings));
        Assert.False(store.Save(GilBalanceSnapshot.Empty, warnings));
        Assert.Equal(original, File.ReadAllText(directory.Path));
        Assert.Single(warnings);
    }

    private sealed class FailingWriter : IAtomicFileWriter
    {
        public void Write(string destinationPath, Action<Stream> writeContent) => throw new IOException("Test failure");
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Directory { get; } = System.IO.Directory.CreateTempSubdirectory("seta-gil-store-").FullName;
        public string Path => System.IO.Path.Combine(Directory, "gil-balances.json");
        public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
    }
}
