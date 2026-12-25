using MessagePack;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using SubmarineEtaPlanner.TrackerData;
using System.Data.SQLite;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class SubmarineTrackerStateReaderIntegrationTests
{
    private const ulong GameFreeCompanyId = 9_876_543_210;

    [Fact]
    public void CancellingWhileReadingLootAbortsTheSnapshotAndReleasesTheDatabase()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-cancel-loot-");
        try
        {
            var path = Path.Combine(directory.FullName, "tracker.db");
            CreateDatabase(path);
            // Inconsistent sector stats cause a warning as the first voyage is emitted.
            Execute(path, "UPDATE loot SET Rank = 75 WHERE Sector = 7");
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = path };
            using var cancel = new CancellationTokenSource();
            var warnings = new CancelOnWarning(cancel);
            var reader = new SubmarineTrackerStateReader();
            var interrupted = Assert.Throws<OperationCanceledException>(
                () => reader.Read(settings, warnings, cancellationToken: cancel.Token));
            Assert.Equal(cancel.Token, interrupted.CancellationToken);
            Assert.Contains("inconsistent rank", Assert.Single(warnings));

            Execute(path, "UPDATE loot SET Rank = 73 WHERE Sector = 7");
            using var retry = new CancellationTokenSource();
            var fc = Assert.Single(reader.Read(settings, new List<string>(), cancellationToken: retry.Token));
            Assert.Equal(IncomeHistoryReadStatus.Available, fc.IncomeHistory.Status);
            Assert.Equal(81_000, fc.RecordedSalvageGil);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void TheDatabaseIsFoundNextToThePluginsOwnFolder()
    {
        // Dalamud gives every plugin a folder side by side, wherever the launcher keeps them.
        var root = Directory.CreateTempSubdirectory("seta-tracker-beside-");
        try
        {
            var own = Path.Combine(root.FullName, "pluginConfigs", "SubmarineEtaPlanner");
            var tracker = Path.Combine(root.FullName, "pluginConfigs", "SubmarineTracker", "submarine-sqlite.db");
            Assert.Equal(tracker, SubmarineTrackerStateReader.DatabaseBeside(own));
            Assert.Equal(tracker, SubmarineTrackerStateReader.DatabaseBeside(own + Path.DirectorySeparatorChar));

            Directory.CreateDirectory(Path.GetDirectoryName(tracker)!);
            CreateDatabase(tracker);
            var reader = new SubmarineTrackerStateReader(standardDatabasePath: SubmarineTrackerStateReader.DatabaseBeside(own));
            var standard = EtaSettings.CreateDefault();
            Assert.Equal(tracker, reader.ResolveDatabasePath(standard));
            Assert.Single(reader.Read(standard, new List<string>()));

            // A path of one's own still comes first, and an empty one counts as none.
            var other = Path.Combine(root.FullName, "copy.db");
            Assert.Equal(other, reader.ResolveDatabasePath(standard with { SubmarineTrackerDatabasePathOverride = other }));
            Assert.Equal(tracker, reader.ResolveDatabasePath(standard with { SubmarineTrackerDatabasePathOverride = " " }));
        }
        finally { root.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(@"C:\Users\Player\AppData\Roaming\XIVLauncher\pluginConfigs\SubmarineEtaPlanner", @"C:\Users\Player\AppData\Roaming\XIVLauncher\pluginConfigs\SubmarineTracker\submarine-sqlite.db")]
    [InlineData(@"Z:\home\deck\.xlcore\pluginConfigs\SubmarineEtaPlanner", @"Z:\home\deck\.xlcore\pluginConfigs\SubmarineTracker\submarine-sqlite.db")]
    [InlineData(@"D:\Games\Launcher\pluginConfigs\SubmarineEtaPlannerDev\", @"D:\Games\Launcher\pluginConfigs\SubmarineTracker\submarine-sqlite.db")]
    public void TheDatabaseIsFoundOnWindowsLinuxAndInAFolderOfOnesOwn(string own, string tracker)
    {
        // The game always runs as a Windows program, so the paths look like this on every system.
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal(tracker, SubmarineTrackerStateReader.DatabaseBeside(own));
    }

    private sealed class CancelOnWarning(CancellationTokenSource cancellation) : System.Collections.ObjectModel.Collection<string>
    {
        protected override void InsertItem(int index, string item)
        {
            base.InsertItem(index, item);
            cancellation.Cancel();
        }
    }

    [Fact]
    public void IncrementalRefreshReadsLootEditsAndRestoresHistoryAfterVisibilityChanges()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-stream-");
        try
        {
            var path = Path.Combine(directory.FullName, "tracker.db");
            CreateDatabase(path);
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = path, TargetRank = 1 };
            var catalog = new CompatSubmarineCatalog();
            var graph = new RouteUnlockGraph(catalog);
            var service = new EtaPlannerService(new SubmarineTrackerStateReader(),
                new EtaSimulator(new BuildResolver(catalog), graph, new RouteSelector(catalog, graph), catalog));
            var now = DateTimeOffset.UtcNow;
            using var stop = new CancellationTokenSource();
            var initial = service.Calculate(settings, now, stop.Token);
            var fc = Assert.Single(initial.FreeCompanies);
            Assert.Equal(81_000, fc.RecordedSalvageGil);
            Execute(path, "UPDATE loot SET PrimaryCount = 3 WHERE Sector = 7");
            var updated = service.Calculate(settings, now, stop.Token, null, initial, ForecastRefreshMode.Incremental);
            var updatedFc = Assert.Single(updated.FreeCompanies);
            Assert.Equal(fc.DataFingerprint, updatedFc.DataFingerprint);
            Assert.Equal(89_000, updatedFc.RecordedSalvageGil);
            Assert.Equal(1, updated.Metrics!.ReusedFreeCompanies);

            var hiddenRequest = PlannerCalculationRequest.FromGlobalSettings(settings) with
            {
                HiddenFreeCompanyIds = new HashSet<string> { fc.FcIdKey },
            };
            var hidden = service.Calculate(hiddenRequest, now, stop.Token, null, updated, ForecastRefreshMode.Incremental);
            Assert.Empty(Assert.Single(Assert.Single(hidden.FreeCompanies).Submarines).VoyageHistory);
            Execute(path, "UPDATE loot SET PrimaryCount = 4 WHERE Sector = 7");
            var restored = service.Calculate(settings, now, stop.Token, null, hidden, ForecastRefreshMode.Incremental);
            Assert.Equal(97_000, Assert.Single(restored.FreeCompanies).RecordedSalvageGil);

            Execute(path, "ALTER TABLE loot DROP COLUMN Sector");
            var broken = service.Calculate(settings, now, stop.Token, null, restored, ForecastRefreshMode.Full);
            AssertHistoryUnavailable(Assert.Single(broken.FreeCompanies));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("PrimaryCount = 'not-a-number'")]
    [InlineData("Sector = -1")]
    [InlineData("PrimaryItem = 22500, PrimaryCount = 9223372036854775807, AdditionalItem = 22500, AdditionalCount = 1")]
    [InlineData("Return = 0")]
    [InlineData("Return = -1")]
    public void InvalidLootRowCannotPublishPartialOrZeroGilHistory(string corruption)
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-corrupt-row-");
        try
        {
            var path = Path.Combine(directory.FullName, "tracker.db");
            CreateDatabase(path);
            Execute(path, $"UPDATE loot SET {corruption} WHERE Return = 1700300000");
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = path };
            var warnings = new List<string>();
            var fc = Assert.Single(new SubmarineTrackerStateReader().Read(settings, warnings));
            AssertHistoryUnavailable(fc);
            Assert.Empty(Assert.Single(fc.Submarines).VoyageHistory);
            Assert.Contains("Could not read", Assert.Single(warnings));

            // A sentinel return would place local midnight before the earliest UTC date.
            var zone = TimeZoneInfo.CreateCustomTimeZone("UTC+01", TimeSpan.FromHours(1), "UTC+01", "UTC+01");
            var lifetime = IncomeChartSeriesBuilder.Build([fc], null, DateTimeOffset.UtcNow, zone);
            Assert.True(lifetime.HistoryUnavailable);
            Assert.Empty(lifetime.Buckets);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadFailureKeepsLastFleetUntilASuccessfulReadEvenWhenThatReadIsEmpty(bool missing)
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-failure-");
        try
        {
            var path = Path.Combine(directory.FullName, "tracker.db");
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = path, TargetRank = 1 };
            var catalog = new CompatSubmarineCatalog();
            var graph = new RouteUnlockGraph(catalog);
            var service = new EtaPlannerService(new SubmarineTrackerStateReader(),
                new EtaSimulator(new BuildResolver(catalog), graph, new RouteSelector(catalog, graph), catalog));
            var now = DateTimeOffset.UtcNow;
            var first = service.Calculate(settings, now);
            Assert.Equal(CalculationStatus.Failed, first.Status);
            Assert.Contains("not found", first.IncompleteReason);
            Assert.False(File.Exists(path));

            CreateDatabase(path);
            var valid = service.Calculate(settings, now.AddMinutes(1));
            Assert.True(valid.IsComplete);
            Assert.Single(valid.FreeCompanies);
            Assert.Single(valid.Results);
            settings.SubmarineTrackerDatabasePathOverride = Path.Combine(directory.FullName, "other.db");
            if (!missing) SQLiteConnection.CreateFile(settings.SubmarineTrackerDatabasePathOverride);

            var progress = new List<EtaPlannerSnapshot>();
            var failed = service.Calculate(settings, now.AddMinutes(2), CancellationToken.None,
                progress.Add, valid, ForecastRefreshMode.Incremental);
            Assert.Empty(progress);
            Assert.Equal(CalculationStatus.Failed, failed.Status);
            Assert.Contains(missing ? "not found" : "Could not read", failed.IncompleteReason);
            Assert.Same(valid.FreeCompanies, failed.FreeCompanies);
            Assert.Same(valid.Results, failed.Results);
            Assert.Equal(valid.GeneratedAtUtc, failed.GeneratedAtUtc);

            settings.SubmarineTrackerDatabasePathOverride = path;
            Execute(path, "DELETE FROM submarine; DELETE FROM freecompany;");
            var empty = service.Calculate(settings, now.AddMinutes(3), CancellationToken.None,
                progress.Add, failed, ForecastRefreshMode.Incremental);
            Assert.True(empty.IsComplete);
            Assert.Empty(empty.FreeCompanies);
            Assert.Empty(empty.Results);
            Assert.Null(empty.IncompleteReason);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // Someone else at the submarines changes a name on the page, not a forecast. A tracker without names still has the submarines.
    [Fact]
    public void ReadsWhoWasLastWithTheSubmarines()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-character-");
        try
        {
            var path = Path.Combine(directory.FullName, "tracker.db");
            CreateDatabase(path);
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = path };
            FcState Read()
            {
                var warnings = new List<string>();
                var fc = Assert.Single(new SubmarineTrackerStateReader().Read(settings, warnings));
                Assert.Empty(warnings);
                Assert.Single(fc.Submarines);
                return fc;
            }

            var first = Read();
            Assert.Equal("Mira Saltmere", first.LastCharacterName);
            Execute(path, "UPDATE freecompany SET CharacterName = 'Otto Brinefoot'");
            var second = Read();
            Assert.Equal("Otto Brinefoot", second.LastCharacterName);
            Assert.Equal(first.DataFingerprint, second.DataFingerprint);
            Execute(path, "UPDATE freecompany SET CharacterName = ' '");
            Assert.Null(Read().LastCharacterName);
            Execute(path, "ALTER TABLE freecompany DROP COLUMN CharacterName");
            var without = Read();
            Assert.Null(without.LastCharacterName);
            Assert.Equal(first.DataFingerprint, without.DataFingerprint);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void SimultaneousReturnsStaySeparateAcrossSubmarinesAndFreeCompanies()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-shared-returns-");
        try
        {
            var path = Path.Combine(directory.FullName, "tracker.db");
            CreateDatabase(path, [1]);
            // Both new sectors sort between FC 1 submarine 42's sectors 2 and 7.
            Execute(path, """
                INSERT INTO freecompany
                    SELECT X'02', 'OTHER', World, UnlockedSectors, ExploredSectors, '' FROM freecompany;
                INSERT INTO submarine VALUES
                    (X'01', 43, 0, 'Second submarine', 73, X'90', 1, 2, 3, 4, 0, 100),
                    (X'02', 42, 0, 'Shared ID', 73, X'90', 1, 2, 3, 4, 0, 100);
                INSERT INTO loot VALUES
                    (X'02', 42, 1700000000, 5, 73, 150, 120, 90, 22500, 2, 0, 0, 1),
                    (X'01', 43, 1700000000, 4, 73, 150, 120, 90, 22500, 1, 0, 0, 1);
                """);
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = path };
            var warnings = new List<string>();
            var fleets = new SubmarineTrackerStateReader().Read(settings, warnings);
            Assert.Empty(warnings);
            var returned = DateTimeOffset.FromUnixTimeSeconds(1700000000);
            VoyageObservation AtReturn(ulong fcId, long submarineId) => Assert.Single(fleets
                .Single(fc => fc.GameFreeCompanyId == fcId).Submarines
                .Single(sub => sub.SubmarineId == submarineId).VoyageHistory, voyage => voyage.ReturnAtUtc == returned);

            var original = AtReturn(1, 42);
            Assert.Equal([2u, 7u], original.SectorIds);
            Assert.Equal(60_000, original.GrossNpcGil);
            Assert.Equal(8_000, AtReturn(1, 43).GrossNpcGil);
            Assert.Equal(16_000, AtReturn(2, 42).GrossNpcGil);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void ReadsCurrentSubmarineTrackerSchemaFromSqlite()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-schema-");
        try
        {
            var databasePath = Path.Combine(directory.FullName, "submarine-sqlite.db");
            CreateDatabase(databasePath);
            var settings = EtaSettings.CreateDefault() with
            {
                SubmarineTrackerDatabasePathOverride = databasePath,
            };
            var warnings = new List<string>();

            var freeCompanies = new SubmarineTrackerStateReader().Read(settings, warnings);

            Assert.True(freeCompanies.Count == 1, string.Join(Environment.NewLine, warnings));
            var fc = freeCompanies[0];
            Assert.Equal(IncomeHistoryReadStatus.Available, fc.IncomeHistory.Status);
            var expectedRawFcId = MessagePackSerializer.Serialize(GameFreeCompanyId);
            Assert.Equal(expectedRawFcId, fc.FcId);
            Assert.Equal(Convert.ToHexString(expectedRawFcId), fc.FcIdKey);
            Assert.Equal(GameFreeCompanyId, fc.GameFreeCompanyId);
            Assert.Equal("TEST - Cerberus", fc.DisplayName);
            Assert.Equal(new HashSet<uint> { 1, 3 }, fc.UnlockedPoints);
            Assert.Equal(new HashSet<uint> { 1 }, fc.ExploredPoints);
            var submarine = Assert.Single(fc.Submarines);
            Assert.Equal(42, submarine.SubmarineId);
            Assert.Equal("Forecast Fixture", submarine.Name);
            Assert.Equal(73, submarine.Rank);
            Assert.Equal((uint)1234, submarine.CurrentExp);
            Assert.Equal((uint)5678, submarine.NextLevelExp);
            Assert.Equal(new SubmarineBuildParts(1, 2, 3, 4), submarine.BuildParts);
            Assert.Equal(new uint[] { 1, 3 }, submarine.CurrentRoute);
            Assert.True(submarine.CurrentVoyageKnown);
            Assert.Equal(3, submarine.VoyageHistory.Count);
            var firstVoyage = submarine.VoyageHistory[0];
            Assert.Equal(GameFreeCompanyId, firstVoyage.GameFreeCompanyId);
            Assert.Equal(42, firstVoyage.SubmarineId);
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), firstVoyage.ReturnAtUtc);
            Assert.Equal(new uint[] { 2, 7 }, firstVoyage.SectorIds);
            Assert.Equal(73, firstVoyage.Rank);
            Assert.Equal(150, firstVoyage.Surveillance);
            Assert.Equal(120, firstVoyage.Retrieval);
            Assert.Equal(90, firstVoyage.Favor);
            Assert.Collection(
                firstVoyage.Items,
                item =>
                {
                    Assert.Equal(22500u, item.ItemId);
                    Assert.Equal(3, item.Quantity);
                },
                item =>
                {
                    Assert.Equal(22501u, item.ItemId);
                    Assert.Equal(4, item.Quantity);
                });
            Assert.DoesNotContain(
                submarine.VoyageHistory,
                observation => observation.ReturnAtUtc == DateTimeOffset.FromUnixTimeSeconds(1700200000));
            Assert.Contains(submarine.VoyageHistory, voyage => voyage.GrossNpcGil == 0);
            Assert.Equal(3, submarine.Salvage.VoyageCount);
            Assert.Equal(3, submarine.Salvage.Voyages.Count);
            Assert.Contains(submarine.Salvage.Voyages, voyage => voyage.GrossNpcGil == 0);
            Assert.Equal(9, submarine.Salvage.ItemCount);
            Assert.Equal(81_000, submarine.Salvage.TotalGil);
            Assert.Equal(4, submarine.Salvage.Items.Single(item => item.ItemId == 22500).Quantity);
            Assert.Equal(8_000u, submarine.Salvage.Items.Single(item => item.ItemId == 22500).NpcSalePrice);
            Assert.Equal(submarine.VoyageHistory.Sum(voyage => voyage.GrossNpcGil), submarine.Salvage.TotalGil);
            Assert.Equal(
                submarine.VoyageHistory.SelectMany(voyage => voyage.Items).Sum(item => item.Quantity),
                submarine.Salvage.ItemCount);
            Assert.Equal(
                submarine.VoyageHistory
                    .SelectMany(voyage => voyage.Items)
                    .GroupBy(item => item.ItemId)
                    .OrderBy(group => group.Key)
                    .Select(group => (ItemId: group.Key, Quantity: group.Sum(item => item.Quantity))),
                submarine.Salvage.Items.Select(item => (item.ItemId, item.Quantity)));
            Assert.Equal(
                submarine.VoyageHistory.Select(voyage => (voyage.ReturnAtUtc, voyage.GrossNpcGil)),
                submarine.Salvage.Voyages.Select(voyage => (voyage.ReturnAtUtc, voyage.GrossNpcGil)));
            Assert.Equal(81_000, fc.RecordedSalvageGil);
            Assert.False(fc.DataFingerprint.IsEmpty);
            Assert.Equal(
                fc.DataFingerprint,
                new SubmarineTrackerStateReader().Read(settings, new List<string>())[0].DataFingerprint);

            using (var connection = new SQLiteConnection($"Data Source={databasePath}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE loot SET PrimaryCount = 3 WHERE SubmarineId = 42 AND Return = 1700000000 AND Sector = 7";
                command.ExecuteNonQuery();
            }

            var lootChanged = new SubmarineTrackerStateReader().Read(settings, new List<string>())[0];
            Assert.Equal(89_000, Assert.Single(lootChanged.Submarines).Salvage.TotalGil);
            Assert.Equal(fc.DataFingerprint, lootChanged.DataFingerprint);

            using (var connection = new SQLiteConnection($"Data Source={databasePath}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE submarine SET Rank = 74 WHERE SubmarineId = 42";
                command.ExecuteNonQuery();
            }

            var changed = new SubmarineTrackerStateReader().Read(settings, new List<string>())[0];
            Assert.NotEqual(fc.DataFingerprint, changed.DataFingerprint);

            using (var connection = new SQLiteConnection($"Data Source={databasePath}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE submarine SET Return = 0 WHERE SubmarineId = 42";
                command.ExecuteNonQuery();
            }

            var transitionSettings = settings with
            {
                ManualCurrentRouteOverrides = new Dictionary<string, List<uint>>
                {
                    ["42"] = [7, 9],
                },
            };
            var transition = Assert.Single(
                new SubmarineTrackerStateReader()
                    .Read(transitionSettings, new List<string>())[0]
                    .Submarines);
            Assert.Equal(DateTimeOffset.MinValue, transition.ReturnAtUtc);
            Assert.Empty(transition.CurrentRoute);
            Assert.False(transition.CurrentVoyageKnown);
            Assert.Equal([7u, 9u], transition.ManualCurrentRouteOverride);
            Assert.Equal([1u, 3u], transition.LastRoute);

            var now = Assert.Single(new SubmarineTrackerStateReader().ReadSubmarines(settings, fc.FcIdKey));
            Assert.Equal((42, 74, DateTimeOffset.MinValue), (now.SubmarineId, now.Rank, now.ReturnAtUtc));
            Assert.Empty(new SubmarineTrackerStateReader().ReadSubmarines(settings, "00"));
            Assert.Empty(warnings);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void MissingLootTableProducesEmptyHistoryWithoutFailure()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-no-loot-");
        try
        {
            var databasePath = Path.Combine(directory.FullName, "submarine-sqlite.db");
            CreateDatabase(databasePath);
            Execute(databasePath, "DROP TABLE loot");
            var settings = EtaSettings.CreateDefault() with
            {
                SubmarineTrackerDatabasePathOverride = databasePath,
            };
            var warnings = new List<string>();

            var fc = Assert.Single(new SubmarineTrackerStateReader().Read(settings, warnings));

            var submarine = Assert.Single(fc.Submarines);
            Assert.Empty(submarine.VoyageHistory);
            Assert.Equal(SubmarineSalvageSummary.Empty, submarine.Salvage);
            Assert.Equal(IncomeHistoryReadStatus.Unavailable, fc.IncomeHistory.Status);
            Assert.Contains("no loot history table", fc.IncomeHistory.Reason);
            AssertHistoryUnavailable(fc);
            Assert.Empty(warnings);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void MalformedLootTableWarnsButOperationalStateRemainsAvailable()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-malformed-loot-");
        try
        {
            var databasePath = Path.Combine(directory.FullName, "submarine-sqlite.db");
            CreateDatabase(databasePath);
            Execute(databasePath, "ALTER TABLE loot DROP COLUMN Sector");
            var settings = EtaSettings.CreateDefault() with
            {
                SubmarineTrackerDatabasePathOverride = databasePath,
            };
            var warnings = new List<string>();

            var fc = Assert.Single(new SubmarineTrackerStateReader().Read(settings, warnings));

            var submarine = Assert.Single(fc.Submarines);
            Assert.Equal(73, submarine.Rank);
            Assert.Empty(submarine.VoyageHistory);
            Assert.Equal(SubmarineSalvageSummary.Empty, submarine.Salvage);
            var warning = Assert.Single(warnings);
            Assert.Equal(IncomeHistoryReadStatus.Unavailable, fc.IncomeHistory.Status);
            Assert.Contains("Could not read", fc.IncomeHistory.Reason);
            AssertHistoryUnavailable(fc);
            Assert.Contains("Could not read SubmarineTracker loot history", warning);
            Assert.Contains("Voyage history and recorded salvage value are unavailable", warning);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void AssertHistoryUnavailable(FcState fc)
    {
        var now = DateTimeOffset.UtcNow;
        var metric = IncomeMetricsCalculator.Calculate(fc, now, null);
        var summary = IncomeMetricsCalculator.Summarize([metric], now, null);
        Assert.True(summary.HistoryUnavailable);
        Assert.Equal($"This FC's history could not be read. {fc.IncomeHistory.Reason}", IncomeText.EarnedBy(metric, now));
    }

    [Fact]
    public void InvalidFreeCompanyIdDoesNotPreventReadingTheFreeCompanyAndSubmarine()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-invalid-fc-id-");
        try
        {
            var databasePath = Path.Combine(directory.FullName, "submarine-sqlite.db");
            var invalidFcId = new byte[] { 0xc1 };
            CreateDatabase(databasePath, invalidFcId);
            var settings = EtaSettings.CreateDefault() with
            {
                SubmarineTrackerDatabasePathOverride = databasePath,
            };
            var warnings = new List<string>();

            var fc = Assert.Single(new SubmarineTrackerStateReader().Read(settings, warnings));

            Assert.Equal(invalidFcId, fc.FcId);
            Assert.Equal(Convert.ToHexString(invalidFcId), fc.FcIdKey);
            Assert.Null(fc.GameFreeCompanyId);
            Assert.Single(fc.Submarines);
            Assert.Empty(warnings);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void EmptyLootTableIsAvailableWithNoRecordedReturns()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-empty-loot-");
        try
        {
            var databasePath = Path.Combine(directory.FullName, "submarine-sqlite.db");
            CreateDatabase(databasePath);
            Execute(databasePath, "DELETE FROM loot");
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = databasePath };
            var warnings = new List<string>();
            var fc = Assert.Single(new SubmarineTrackerStateReader().Read(settings, warnings));
            Assert.Equal(IncomeHistoryReadStatus.Available, fc.IncomeHistory.Status);
            Assert.Empty(Assert.Single(fc.Submarines).VoyageHistory);
            var metric = IncomeMetricsCalculator.Calculate(fc, DateTimeOffset.UtcNow, null);
            Assert.Equal("No returns in this period.", IncomeText.EarnedBy(metric, DateTimeOffset.UtcNow));
            Assert.Empty(warnings);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void HiddenFcSuppressesItsDecodeWarningsWhileRemainingDiscoverable()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-hidden-warning-");
        try
        {
            var databasePath = Path.Combine(directory.FullName, "submarine-sqlite.db");
            CreateDatabase(databasePath);
            Execute(databasePath, "UPDATE freecompany SET UnlockedSectors = X'C1', ExploredSectors = X'C1'");
            Execute(databasePath, "UPDATE submarine SET Route = X'C1'");
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = databasePath };
            var warnings = new List<string>();
            var fcIdKey = Convert.ToHexString(MessagePackSerializer.Serialize(GameFreeCompanyId));

            var fc = Assert.Single(new SubmarineTrackerStateReader().Read(
                settings,
                warnings,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { fcIdKey.ToLowerInvariant() }));

            Assert.Equal(fcIdKey, fc.FcIdKey);
            Assert.Single(fc.Submarines);
            Assert.Empty(fc.UnlockedPoints);
            Assert.Empty(fc.ExploredPoints);
            Assert.Empty(Assert.Single(fc.Submarines).CurrentRoute);
            Assert.Empty(Assert.Single(fc.Submarines).VoyageHistory);
            Assert.Equal(IncomeHistoryReadStatus.Unknown, fc.IncomeHistory.Status);
            AssertHistoryUnavailable(fc);
            Assert.Empty(warnings);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void EmptyRouteStatusUsesTheRenderClockAndSurvivesRereadingUntilTheTrackerChanges()
    {
        var directory = Directory.CreateTempSubdirectory("seta-tracker-return-");
        try
        {
            var path = Path.Combine(directory.FullName, "tracker.db");
            CreateDatabase(path);
            // A historical return must still be upcoming when the supplied clock is earlier.
            Execute(path, "UPDATE submarine SET Return = 1700000000, Route = X''");
            var at = DateTimeOffset.FromUnixTimeSeconds(1700000000);
            var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = path };
            var catalog = new CompatSubmarineCatalog();
            var reader = new SubmarineTrackerStateReader();
            FcState Read() => Assert.Single(reader.Read(settings, new List<string>()));
            OperationalState Status(FcState fc, DateTimeOffset now)
                => Assert.Single(FleetPresentationBuilder.Create(fc, null, settings, catalog, now).Submarines).State;

            var first = Read();
            Assert.False(Assert.Single(first.Submarines).CurrentVoyageKnown);
            Assert.Equal(OperationalState.Syncing, Status(first, at.AddTicks(-1)));
            Assert.Equal(OperationalState.ReturnDue, Status(first, at));
            var reread = Read();
            Assert.Equal(first.DataFingerprint, reread.DataFingerprint);
            Assert.Equal(OperationalState.ReturnDue, Status(reread, at.AddSeconds(1)));
            Execute(path, "UPDATE submarine SET Route = X'9101'"); // MessagePack [1]
            Assert.Equal(OperationalState.ReadyToCollect, Status(Read(), at.AddSeconds(2)));
            Execute(path, "UPDATE submarine SET Return = 0");
            Assert.Equal(OperationalState.Idle, Status(Read(), at.AddSeconds(3)));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void CreateDatabase(string path, byte[]? freeCompanyId = null)
    {
        SQLiteConnection.CreateFile(path);
        using var connection = new SQLiteConnection($"Data Source={path}");
        connection.Open();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                CREATE TABLE freecompany (
                    FreeCompanyId BLOB NOT NULL,
                    FreeCompanyTag TEXT NOT NULL,
                    World TEXT NOT NULL,
                    UnlockedSectors BLOB NOT NULL,
                    ExploredSectors BLOB NOT NULL,
                    CharacterName TEXT NOT NULL
                );
                CREATE TABLE submarine (
                    FreeCompanyId BLOB NOT NULL,
                    SubmarineId INTEGER NOT NULL,
                    Return INTEGER NOT NULL,
                    Name TEXT NOT NULL,
                    Rank INTEGER NOT NULL,
                    Route BLOB NOT NULL,
                    Hull INTEGER NOT NULL,
                    Stern INTEGER NOT NULL,
                    Bow INTEGER NOT NULL,
                    Bridge INTEGER NOT NULL,
                    CExp INTEGER NOT NULL,
                    NExp INTEGER NOT NULL
                );
                CREATE TABLE loot (
                    FreeCompanyId BLOB NOT NULL,
                    SubmarineId INTEGER NOT NULL,
                    Return INTEGER NOT NULL,
                    Sector INTEGER NOT NULL,
                    Rank INTEGER NOT NULL,
                    Surv INTEGER NOT NULL,
                    Ret INTEGER NOT NULL,
                    Fav INTEGER NOT NULL,
                    PrimaryItem INTEGER NOT NULL,
                    PrimaryCount INTEGER NOT NULL,
                    AdditionalItem INTEGER NOT NULL,
                    AdditionalCount INTEGER NOT NULL,
                    Valid BOOLEAN NOT NULL
                );
                """;
            command.ExecuteNonQuery();
        }

        var fcId = freeCompanyId ?? MessagePackSerializer.Serialize(GameFreeCompanyId);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT INTO freecompany (FreeCompanyId, FreeCompanyTag, World, UnlockedSectors, ExploredSectors, CharacterName)
                VALUES (@fc, 'TEST', 'Cerberus', @unlocked, @explored, 'Mira Saltmere')
                """;
            command.Parameters.AddWithValue("@fc", fcId);
            command.Parameters.AddWithValue(
                "@unlocked",
                MessagePackSerializer.Serialize(new Dictionary<uint, bool> { [1] = true, [2] = false, [3] = true }));
            command.Parameters.AddWithValue(
                "@explored",
                MessagePackSerializer.Serialize(new Dictionary<uint, bool> { [1] = true, [3] = false }));
            command.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT INTO submarine
                    (FreeCompanyId, SubmarineId, Return, Name, Rank, Route, Hull, Stern, Bow, Bridge, CExp, NExp)
                VALUES
                    (@fc, 42, @return, 'Forecast Fixture', 73, @route, 1, 2, 3, 4, 1234, 5678)
                """;
            command.Parameters.AddWithValue("@fc", fcId);
            command.Parameters.AddWithValue("@return", DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds());
            command.Parameters.AddWithValue("@route", MessagePackSerializer.Serialize(new uint[] { 1, 3 }));
            command.ExecuteNonQuery();
        }

        // Interleave two returns so the reader has to group sectors independently of insertion order.
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                INSERT INTO loot
                    (FreeCompanyId, SubmarineId, Return, Sector, Rank, Surv, Ret, Fav,
                     PrimaryItem, PrimaryCount, AdditionalItem, AdditionalCount, Valid)
                VALUES
                    (@fc, 42, 1700000000, 7, 73, 150, 120, 90, 22500, 2, 22501, 3, 1),
                    (@fc, 42, 1700100000, 9, 74, 155, 125, 95, 22503, 1, 22500, 1, 1),
                    (@fc, 42, 1700000000, 2, 73, 150, 120, 90, 22501, 1, 22500, 1, 1),
                    (@fc, 42, 1700200000, 4, 72, 140, 110, 80, 22507, 10, 0, 0, 0),
                    (@fc, 42, 1700300000, 12, 75, 160, 130, 100, 5069, 999, 0, 0, 1)
                """;
            command.Parameters.AddWithValue("@fc", fcId);
            command.ExecuteNonQuery();
        }
    }

    private static void Execute(string databasePath, string commandText)
    {
        using var connection = new SQLiteConnection($"Data Source={databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = commandText;
        command.ExecuteNonQuery();
    }
}
