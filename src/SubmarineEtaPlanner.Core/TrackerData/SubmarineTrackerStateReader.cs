using System.Data.SQLite;
using MessagePack;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.TrackerData;

public interface ISubmarineTrackerStateReader
{
    SubmarineTrackerDataFingerprint GetDataFingerprint(EtaSettings settings);

    /// <summary>An empty list means the database was read successfully and contains no fleets.</summary>
    /// <exception cref="IOException">The tracker database or required fleet tables could not be read.</exception>
    IReadOnlyList<FcState> Read(
        EtaSettings settings,
        ICollection<string> warnings,
        IReadOnlySet<string>? hiddenFreeCompanyIds = null,
        CancellationToken cancellationToken = default);

    /// <summary>The submarines of one FC as they are recorded now, without their history. Quick enough for a click.</summary>
    /// <exception cref="IOException">The tracker database could not be read.</exception>
    IReadOnlyList<SubmarineState> ReadSubmarines(EtaSettings settings, string fcIdKey)
        => Read(settings, []).FirstOrDefault(fc => fc.FcIdKey == fcIdKey)?.Submarines ?? [];

    /// <summary>The file these settings read.</summary>
    string ResolveDatabasePath(EtaSettings settings) => settings.SubmarineTrackerDatabasePathOverride ?? "";
}

/// <param name="standardDatabasePath">Where SubmarineTracker keeps its file here. Without one, the usual place on Windows.</param>
public sealed class SubmarineTrackerStateReader(ISalvageValueCatalog? salvageValueCatalog = null, string? standardDatabasePath = null)
    : ISubmarineTrackerStateReader
{
    private const string DatabaseFileName = "submarine-sqlite.db";

    private readonly string standardDatabasePath = standardDatabasePath ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "XIVLauncher", "pluginConfigs", "SubmarineTracker", DatabaseFileName);

    private readonly IReadOnlyList<SalvageItemValue> salvageItems =
        (salvageValueCatalog ?? KnownSalvageValueCatalog.Instance).Items;

    public SubmarineTrackerDataFingerprint GetDataFingerprint(EtaSettings settings)
        => SubmarineTrackerDataFingerprint.Capture(ResolveDatabasePath(settings));

    public IReadOnlyList<FcState> Read(
        EtaSettings settings,
        ICollection<string> warnings,
        IReadOnlySet<string>? hiddenFreeCompanyIds = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dbPath = ResolveDatabasePath(settings);
        if (!File.Exists(dbPath))
            throw new FileNotFoundException($"SubmarineTracker database was not found at {dbPath}.", dbPath);

        try
        {
            using var connection = OpenReadOnly(dbPath);
            // SQLite may be sorting before Read() ever returns a row. Interrupt this read-only
            // connection as well as the managed loops, and unregister before the connection closes.
            using var interrupt = cancellationToken.Register(connection.Cancel);
            using var transaction = connection.BeginTransaction();
            var fcs = ReadFreeCompanies(connection, transaction, warnings, hiddenFreeCompanyIds, cancellationToken);
            var voyageHistory = ReadVoyageHistory(connection, transaction, warnings, hiddenFreeCompanyIds, cancellationToken);
            var subs = ReadSubmarines(
                    connection,
                    transaction,
                    settings,
                    warnings,
                    voyageHistory.Observations,
                    hiddenFreeCompanyIds,
                    cancellationToken)
                .GroupBy(s => Convert.ToHexString(s.FcId))
                .ToDictionary(g => g.Key, g => (IReadOnlyList<SubmarineState>)g.OrderBy(s => s.Name).ToArray());

            var states = fcs.Select(fc =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                subs.TryGetValue(fc.FcIdKey, out var fcSubs);
                // Hidden FCs skip loot rows. If made visible, keep their history pending until the next read.
                var history = hiddenFreeCompanyIds?.Contains(fc.FcIdKey) == true
                    ? new IncomeHistoryReadState(IncomeHistoryReadStatus.Unknown, "Refresh to load this FC’s history.")
                    : voyageHistory.State;
                var complete = fc with { Submarines = fcSubs ?? [], IncomeHistory = history };
                return complete with { DataFingerprint = FcDataFingerprint.Create(complete) };
            }).OrderBy(fc => fc.DisplayName).ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return states;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException($"Could not read the SubmarineTracker database. {ex.Message}", ex);
        }
    }

    public IReadOnlyList<SubmarineState> ReadSubmarines(EtaSettings settings, string fcIdKey)
    {
        var dbPath = ResolveDatabasePath(settings);
        if (!File.Exists(dbPath))
            throw new FileNotFoundException($"SubmarineTracker database was not found at {dbPath}.", dbPath);
        try
        {
            using var connection = OpenReadOnly(dbPath);
            // The tracker writes for a moment only. The click that asks must not wait longer.
            connection.DefaultTimeout = 1;
            using var transaction = connection.BeginTransaction();
            return ReadSubmarines(connection, transaction, settings, [], new Dictionary<TrackedSubmarineKey, List<VoyageObservation>>(), null, default)
                .Where(sub => Convert.ToHexString(sub.FcId) == fcIdKey).ToArray();
        }
        catch (Exception ex)
        {
            throw new IOException($"Could not read the SubmarineTracker database. {ex.Message}", ex);
        }
    }

    public static string FormatMissingUnlockDataWarning(string freeCompanyTag)
        => $"Unlock data is missing for {freeCompanyTag}; its leveling ETA is incomplete.";

    /// <summary>
    /// SubmarineTracker's file, found from this plugin's own folder. Dalamud keeps the folders of all plugins side by side,
    /// so this holds on Linux, Steam Deck, Mac and with a launcher folder of one's own, where %APPDATA% points elsewhere.
    /// </summary>
    public static string DatabaseBeside(string pluginConfigDirectory)
        => Path.Combine(Path.GetFullPath(Path.Combine(pluginConfigDirectory, "..")), "SubmarineTracker", DatabaseFileName);

    public string ResolveDatabasePath(EtaSettings settings)
        => string.IsNullOrWhiteSpace(settings.SubmarineTrackerDatabasePathOverride)
            ? this.standardDatabasePath
            : Environment.ExpandEnvironmentVariables(settings.SubmarineTrackerDatabasePathOverride);

    private static IReadOnlyList<FcState> ReadFreeCompanies(
        SQLiteConnection connection,
        SQLiteTransaction transaction,
        ICollection<string> warnings,
        IReadOnlySet<string>? hiddenFreeCompanyIds,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // The name is only shown, so a database without it still gives every submarine.
        var name = ColumnExists(connection, transaction, "freecompany", "CharacterName") ? "CharacterName" : "NULL";
        command.CommandText = $"SELECT FreeCompanyId, FreeCompanyTag, World, UnlockedSectors, ExploredSectors, {name} FROM freecompany";

        using var reader = command.ExecuteReader();
        var fcs = new List<FcState>();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fcId = (byte[])reader["FreeCompanyId"];
            var fcWarnings = WarningsForFc(fcId, warnings, hiddenFreeCompanyIds);
            var unlocked = DecodeDictionaryKeys((byte[])reader["UnlockedSectors"], fcWarnings, "UnlockedSectors");
            var explored = DecodeDictionaryKeys((byte[])reader["ExploredSectors"], fcWarnings, "ExploredSectors");
            var unlockDataKnown = unlocked.Count > 0;
            if (!unlockDataKnown)
                fcWarnings.Add(FormatMissingUnlockDataWarning(reader.GetString(1)));

            fcs.Add(new FcState(
                fcId,
                reader.GetString(1),
                reader.GetString(2),
                unlocked,
                explored,
                [])
            {
                GameFreeCompanyId = FreeCompanyIdDecoder.TryDecode(fcId),
                LastCharacterName = reader.GetValue(5) is string seen && !string.IsNullOrWhiteSpace(seen) ? seen.Trim() : null,
                UnlockDataKnown = unlockDataKnown,
            });
        }

        return fcs;
    }

    private static IReadOnlyList<SubmarineState> ReadSubmarines(
        SQLiteConnection connection,
        SQLiteTransaction transaction,
        EtaSettings settings,
        ICollection<string> warnings,
        IReadOnlyDictionary<TrackedSubmarineKey, List<VoyageObservation>> voyageHistory,
        IReadOnlySet<string>? hiddenFreeCompanyIds,
        CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT FreeCompanyId, SubmarineId, Return, Name, Rank, Route, Hull, Stern, Bow, Bridge, CExp, NExp
            FROM submarine
            """;

        using var reader = command.ExecuteReader();
        var subs = new List<SubmarineState>();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fcId = (byte[])reader["FreeCompanyId"];
            var route = DecodeRoute(
                (byte[])reader["Route"],
                WarningsForFc(fcId, warnings, hiddenFreeCompanyIds));
            var returnSeconds = Convert.ToInt64(reader["Return"]);
            var hasValidReturn = returnSeconds > 0;
            var returnAt = hasValidReturn ? DateTimeOffset.FromUnixTimeSeconds(returnSeconds) : DateTimeOffset.MinValue;
            var name = reader.GetString(3);
            var submarineId = Convert.ToInt64(reader["SubmarineId"]);
            var manualOverride = GetManualOverride(settings, fcId, submarineId);
            IReadOnlyList<uint> beforePort = hasValidReturn ? [] : route;
            if (!hasValidReturn)
                route = [];
            else if (manualOverride.Count > 0)
                route = manualOverride;

            // Passing the deadline does not supply missing route evidence. Derive
            // whether a return is due from the caller's clock, never from read time.
            var currentVoyageKnown = hasValidReturn && route.Count > 0;
            var key = new TrackedSubmarineKey(Convert.ToHexString(fcId), submarineId);
            IReadOnlyList<VoyageObservation> history = voyageHistory.TryGetValue(key, out var voyages)
                ? voyages.AsReadOnly() : [];

            var state = new SubmarineState(
                fcId,
                submarineId,
                name,
                Convert.ToInt32(reader["Rank"]),
                Convert.ToUInt32(reader["CExp"]),
                Convert.ToUInt32(reader["NExp"]),
                new SubmarineBuildParts(
                    Convert.ToUInt16(reader["Hull"]),
                    Convert.ToUInt16(reader["Stern"]),
                    Convert.ToUInt16(reader["Bow"]),
                    Convert.ToUInt16(reader["Bridge"])),
                returnAt,
                route,
                currentVoyageKnown,
                manualOverride)
            {
                Salvage = DeriveSalvageSummary(history, cancellationToken),
                VoyageHistory = history,
                RouteBeforePort = beforePort,
            };
            subs.Add(state);
        }

        return subs;
    }

    private sealed record VoyageHistoryReadResult(
        IReadOnlyDictionary<TrackedSubmarineKey, List<VoyageObservation>> Observations,
        IncomeHistoryReadState State);

    private VoyageHistoryReadResult ReadVoyageHistory(
        SQLiteConnection connection,
        SQLiteTransaction transaction,
        ICollection<string> warnings,
        IReadOnlySet<string>? hiddenFreeCompanyIds,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!TableExists(connection, transaction, "loot"))
                return new(new Dictionary<TrackedSubmarineKey, List<VoyageObservation>>(),
                    new(IncomeHistoryReadStatus.Unavailable, "SubmarineTracker has no loot history table."));

            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT
                    FreeCompanyId,
                    SubmarineId,
                    Return,
                    Sector,
                    Rank,
                    Surv,
                    Ret,
                    Fav,
                    PrimaryItem,
                    PrimaryCount,
                    AdditionalItem,
                    AdditionalCount
                FROM loot
                WHERE Valid = 1
                ORDER BY FreeCompanyId, SubmarineId, Return, Sector
                """;

            using var reader = command.ExecuteReader();
            var rows = ReadLootRows(reader, hiddenFreeCompanyIds, cancellationToken);
            var observations = new Dictionary<TrackedSubmarineKey, List<VoyageObservation>>();
            foreach (var voyage in VoyageObservationBuilder.BuildOrdered(rows, this.salvageItems, warnings, cancellationToken))
            {
                var key = new TrackedSubmarineKey(voyage.FcIdKey, voyage.SubmarineId);
                if (!observations.TryGetValue(key, out var history))
                    observations.Add(key, history = []);
                history.Add(voyage);
            }
            return new(observations, IncomeHistoryReadState.Available);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            warnings.Add($"Could not read SubmarineTracker loot history: {ex.Message} Voyage history and recorded salvage value are unavailable.");
            return new(new Dictionary<TrackedSubmarineKey, List<VoyageObservation>>(),
                new(IncomeHistoryReadStatus.Unavailable, $"Could not read SubmarineTracker loot history: {ex.Message}"));
        }
    }

    private static IEnumerable<VoyageObservationRawRow> ReadLootRows(
        SQLiteDataReader reader, IReadOnlySet<string>? hiddenFreeCompanyIds, CancellationToken cancellationToken)
    {
        byte[]? lastFc = null;
        var hidden = false;
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fcId = (byte[])reader[0];
            if (lastFc is null || !fcId.AsSpan().SequenceEqual(lastFc))
            {
                lastFc = fcId;
                hidden = hiddenFreeCompanyIds?.Contains(Convert.ToHexString(fcId)) == true;
            }
            if (hidden) continue;

            // Only the current submarine can be idle. Historical returns need a real date.
            var returnSeconds = reader.GetInt64(2);
            if (returnSeconds <= 0)
                throw new InvalidDataException("A loot row has an invalid return timestamp.");

            // Typed ordinals avoid a name lookup and boxed value for every numeric field.
            yield return new VoyageObservationRawRow(
                fcId, reader.GetInt64(1), DateTimeOffset.FromUnixTimeSeconds(returnSeconds),
                checked((uint)reader.GetInt64(3)), checked((int)reader.GetInt64(4)),
                checked((int)reader.GetInt64(5)), checked((int)reader.GetInt64(6)),
                checked((int)reader.GetInt64(7)), checked((uint)reader.GetInt64(8)),
                reader.GetInt64(9), checked((uint)reader.GetInt64(10)), reader.GetInt64(11));
        }
    }

    private static SubmarineSalvageSummary DeriveSalvageSummary(
        IReadOnlyList<VoyageObservation> observations, CancellationToken cancellationToken)
    {
        if (observations.Count == 0)
            return SubmarineSalvageSummary.Empty;

        var voyages = new SalvageVoyageRecord[observations.Count];
        var totals = new Dictionary<uint, (SalvageItemTotal Item, long Quantity)>();
        for (var index = 0; index < observations.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observation = observations[index];
            voyages[index] = new SalvageVoyageRecord(observation.FcIdKey, observation.SubmarineId,
                observation.ReturnAtUtc, observation.Items);
            foreach (var item in observation.Items)
            {
                totals.TryGetValue(item.ItemId, out var previous);
                totals[item.ItemId] = (item, checked(previous.Quantity + item.Quantity));
            }
        }
        var items = totals.OrderBy(pair => pair.Key)
            .Select(pair => pair.Value.Item with { Quantity = pair.Value.Quantity }).ToArray();
        return new SubmarineSalvageSummary(
            observations.Count,
            observations[0].ReturnAtUtc,
            observations[^1].ReturnAtUtc,
            items)
        {
            Voyages = voyages,
        };
    }

    private static bool ColumnExists(SQLiteConnection connection, SQLiteTransaction transaction, string table, string column)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM pragma_table_info(@table) WHERE name = @column COLLATE NOCASE)";
        command.Parameters.AddWithValue("@table", table);
        command.Parameters.AddWithValue("@column", column);
        return Convert.ToInt64(command.ExecuteScalar()) != 0;
    }

    private static bool TableExists(SQLiteConnection connection, SQLiteTransaction transaction, string tableName)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = @name";
        command.Parameters.AddWithValue("@name", tableName);
        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }

    private static ICollection<string> WarningsForFc(
        byte[] fcId,
        ICollection<string> warnings,
        IReadOnlySet<string>? hiddenFreeCompanyIds)
        => hiddenFreeCompanyIds?.Contains(Convert.ToHexString(fcId)) == true
            ? new List<string>()
            : warnings;

    private static SQLiteConnection OpenReadOnly(string dbPath)
    {
        var builder = new SQLiteConnectionStringBuilder
        {
            DataSource = dbPath,
            ReadOnly = true,
        };

        var connection = new SQLiteConnection(builder.ToString());
        connection.Open();
        return connection;
    }

    private static IReadOnlySet<uint> DecodeDictionaryKeys(byte[] blob, ICollection<string> warnings, string fieldName)
    {
        try
        {
            var value = MessagePackSerializer.Deserialize<Dictionary<uint, bool>>(blob);
            return value.Where(pair => pair.Value).Select(pair => pair.Key).ToHashSet();
        }
        catch (Exception ex)
        {
            warnings.Add($"Could not decode {fieldName}: {ex.Message}");
            return new HashSet<uint>();
        }
    }

    private static IReadOnlyList<uint> DecodeRoute(byte[] blob, ICollection<string> warnings)
    {
        if (blob.Length == 0)
            return [];

        try
        {
            return MessagePackSerializer.Deserialize<uint[]>(blob);
        }
        catch
        {
            try
            {
                return MessagePackSerializer.Deserialize<List<uint>>(blob);
            }
            catch (Exception ex)
            {
                warnings.Add($"Could not decode a submarine route: {ex.Message}");
                return [];
            }
        }
    }

    private static IReadOnlyList<uint> GetManualOverride(EtaSettings settings, byte[] fcId, long submarineId)
    {
        var fcHex = Convert.ToHexString(fcId);
        var keys = new[]
        {
            $"{fcHex}:{submarineId}",
            submarineId.ToString(),
        };

        foreach (var key in keys)
        {
            if (settings.ManualCurrentRouteOverrides.TryGetValue(key, out var route))
                return route.Where(point => point > 0).Distinct().ToArray();
        }

        return [];
    }

    private readonly record struct TrackedSubmarineKey(string FcIdKey, long SubmarineId);
}
