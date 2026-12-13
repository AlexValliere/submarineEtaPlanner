using SubmarineEtaPlanner.TrackerData;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class SubmarineTrackerDataFingerprintTests
{
    [Theory]
    [InlineData("")]
    [InlineData("-wal")]
    public void ExistingFileChangesAreDetectedByLengthAndWriteTimeIndependently(string suffix)
    {
        var directory = Directory.CreateTempSubdirectory("seta-fingerprint-");
        try
        {
            var database = Path.Combine(directory.FullName, "submarine-sqlite.db");
            var path = database + suffix;
            var written = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.WriteAllText(path, "a");
            File.SetLastWriteTimeUtc(path, written);
            var initial = SubmarineTrackerDataFingerprint.Capture(database);

            File.WriteAllText(path, "ab");
            File.SetLastWriteTimeUtc(path, written);
            var grown = SubmarineTrackerDataFingerprint.Capture(database);
            Assert.NotEqual(initial, grown);

            File.WriteAllText(path, "cd");
            File.SetLastWriteTimeUtc(path, written.AddMinutes(1));
            Assert.NotEqual(grown, SubmarineTrackerDataFingerprint.Capture(database));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void FingerprintChangesWhenDatabaseOrWalChanges()
    {
        var directory = Directory.CreateTempSubdirectory("seta-fingerprint-");
        try
        {
            var databasePath = Path.Combine(directory.FullName, "submarine-sqlite.db");
            var missing = SubmarineTrackerDataFingerprint.Capture(databasePath);

            File.WriteAllText(databasePath, "database");
            var databaseCreated = SubmarineTrackerDataFingerprint.Capture(databasePath);

            File.WriteAllText($"{databasePath}-wal", "wal");
            var walCreated = SubmarineTrackerDataFingerprint.Capture(databasePath);

            Assert.NotEqual(missing, databaseCreated);
            Assert.NotEqual(databaseCreated, walCreated);
            Assert.True(databaseCreated.Database.Exists);
            Assert.False(databaseCreated.WriteAheadLog.Exists);
            Assert.True(walCreated.WriteAheadLog.Exists);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
