using System.Data.SQLite;
using MessagePack;
using SubmarineEtaPlanner.Parts;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerRuntime;

namespace SubmarineEtaPlanner.UiPreview;

/// <summary>
/// An invented fleet written in SubmarineTracker's schema, so previews exercise the real reader and simulator.
/// Its pictures are public: keep every tag, character, retainer and server here unrelated to a real fleet.
/// </summary>
internal sealed class DemoData
{
    private sealed record Boat(int Rank, double ReturnsInHours, string Kind = "farm", bool RouteKnown = true);
    private sealed record Fleet(string Tag, string World, string Holder, int Tanks, double StockAgeDays, uint UnlockedTo, Boat[] Boats, int HistoryDays = 0);

    private static readonly Fleet[] Fleets =
    [
        new("TIDE", "Cactuar", "Mira Saltmere", 412, .3, 200, [new(112, -1.4), new(112, -.6), new(111, 2.2), new(110, 7.5)], 140),
        new("KRKN", "Brynhildr", "Otto Brinefoot", 655, .2, 200, [new(118, 3.4), new(118, 3.6), new(117, 3.7), new(117, 9.1)], 160),
        new("ABYS", "Goblin", "Sela Harrow", 74, .4, 200, [new(105, 5.2), new(105, 5.4), new(104, 11), new(103, 11.3)], 110),
        new("NAUT", "Siren", "Bram Tidewell", 298, 6.2, 200, [new(110, 12.1), new(109, 12.3), new(109, 12.6), new(107, 13)], 120),
        new("CORL", "Faerie", "Ines Lockwood", 990, .6, 200, [new(124, 1.1), new(124, 14.2), new(123, 15), new(122, 15.4)], 170),
        new("LEVI", "Balmung", "Aldric Fenn", 540, .1, 200, [new(131, -3.2), new(130, .7), new(130, 4.9), new(129, 6.6)], 180),
        new("BRNE", "Sargatanas", "Thea Marlowe", 361, .5, 200, [new(101, 16), new(101, 16.4), new(100, 17), new(99, 0, "idle")], 90),
        new("ANCR", "Malboro", "", 0, 0, 200, [new(96, 18), new(96, 18.2), new(95, 19), new(94, 19.5)], 60),
        new("MIST", "Jenova", "Joss Pelham", 230, .7, 200, [new(94, 8), new(93, 8.2), new(92, 20), new(84, 21, "level")], 45),
        new("PRLS", "Coeurl", "Nora Quill", 477, 1.1, 200, [new(107, 21.5), new(107, 22), new(106, 22.4), new(105, 23)], 130),
        new("GULF", "Mateus", "Cato Rivers", 815, .9, 200, [new(115, 23.4), new(115, 25), new(114, 25.5), new(113, 26)], 150),
        new("REEF", "Diabolos", "Wren Castor", 502, .8, 200, [new(98, -.2, "farm", false), new(98, 27), new(97, 27.6), new(96, 28)], 80),
        new("SEAL", "Zalera", "Ada Northcote", 188, 1.4, 74, [new(71, 6.1, "level"), new(70, 9.7, "level"), new(68, 31, "level"), new(66, 33, "level")]),
        new("FOAM", "Gilgamesh", "Piers Halloway", 142, 2, 34, [new(43, -.9, "level"), new(41, 10.2, "level"), new(38, 18.4, "level")]),
        new("DRFT", "Adamantoise", "Lune Ashby", 66, 3, 15, [new(24, 2.9, "level"), new(19, 14.8, "level")]),
        new("WAVE", "Midgardsormr", "Rook Selwyn", 20, 1, 5, [new(6, 5.5, "level")]),
    ];

    private static readonly string[] BoatNames = ["Submersible-1", "Submersible-2", "Submersible-3", "Submersible-4"];
    private static readonly string[] FarmBuilds = ["SSUC", "WSUC", "WUWC", "SCUS", "YSYC", "WCWY", "S+S+U+C+", "S+S+S+C+", "W+W+W+W+", "C+Y+C+Y+"];
    internal static readonly uint[] SilverRoute = [10, 15, 18, 26]; // J O R Z, Deep-sea Site.
    private static readonly uint[] SalvageItems = [22500, 22501, 22502, 22503, 22504, 22505, 22506, 22507];

    internal required string DatabasePath { get; init; }
    internal required Configuration Configuration { get; init; }
    internal required List<CharacterFuelObservation> Fuel { get; init; }
    internal GilBalanceSnapshot Balances { get; set; } = GilBalanceSnapshot.Empty;
    internal required List<PartObservation> Parts { get; init; }

    /// <summary>Multiplies every wait, to see voyages longer than the usual ones.</summary>
    internal static double Stretch { get; set; } = 1;

    internal static DemoData Create(DalamudSubmarineCatalog catalog, string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "submarine-sqlite.db");
        // Settings shows the path, and pictures of it should not show who took them.
        Environment.SetEnvironmentVariable("DEMO", directory);
        File.Delete(path);
        var random = new Random(1977);
        var now = DateTimeOffset.UtcNow;
        var settings = EtaSettings.CreateDefault() with { SubmarineTrackerDatabasePathOverride = @"%DEMO%\submarine-sqlite.db" };
        var configuration = new Configuration { Settings = settings };
        var data = new DemoData
        {
            DatabasePath = path, Configuration = configuration, Fuel = [], Parts = [],
        };
        var wallets = new List<CharacterGilObservation>();
        var chests = new List<FcChestGilObservation>();

        SQLiteConnection.CreateFile(path);
        using var connection = new SQLiteConnection($"Data Source={path}");
        connection.Open();
        using var transaction = connection.BeginTransaction();
        Run(connection, """
            CREATE TABLE freecompany (FreeCompanyId BLOB NOT NULL, FreeCompanyTag TEXT NOT NULL, World TEXT NOT NULL,
                CharacterName TEXT NOT NULL, UnlockedSectors BLOB NOT NULL, ExploredSectors BLOB NOT NULL);
            CREATE TABLE submarine (FreeCompanyId BLOB NOT NULL, SubmarineId INTEGER NOT NULL, Return INTEGER NOT NULL,
                Name TEXT NOT NULL, Rank INTEGER NOT NULL, Route BLOB NOT NULL, Hull INTEGER NOT NULL, Stern INTEGER NOT NULL,
                Bow INTEGER NOT NULL, Bridge INTEGER NOT NULL, CExp INTEGER NOT NULL, NExp INTEGER NOT NULL);
            CREATE TABLE loot (FreeCompanyId BLOB NOT NULL, SubmarineId INTEGER NOT NULL, Return INTEGER NOT NULL,
                Sector INTEGER NOT NULL, Rank INTEGER NOT NULL, Surv INTEGER NOT NULL, Ret INTEGER NOT NULL, Fav INTEGER NOT NULL,
                PrimaryItem INTEGER NOT NULL, PrimaryCount INTEGER NOT NULL, AdditionalItem INTEGER NOT NULL,
                AdditionalCount INTEGER NOT NULL, Valid BOOLEAN NOT NULL);
            """);

        for (var index = 0; index < Fleets.Length; index++)
        {
            var fleet = Fleets[index];
            var gameId = 9_100_000_000UL + (ulong)index;
            var characterId = 8_100_000_000UL + (ulong)index;
            var id = MessagePackSerializer.Serialize(gameId);
            var unlocked = Unlocked(catalog, fleet.UnlockedTo);
            var explored = fleet.UnlockedTo >= 200 ? unlocked : unlocked.Order().Take(Math.Max(1, unlocked.Count - 3)).ToHashSet();
            // One FC was only ever visited before the planner was installed.
            Run(connection, "INSERT INTO freecompany VALUES (@a, @b, @c, @d, @e, @f)", id, fleet.Tag, fleet.World, fleet.Holder.Length > 0 ? fleet.Holder : "Tamsin Reed",
                MessagePackSerializer.Serialize(unlocked.ToDictionary(point => point, _ => true)),
                MessagePackSerializer.Serialize(explored.ToDictionary(point => point, _ => true)));

            var preferences = configuration.GetFcPreferences(Convert.ToHexString(id));
            preferences.Favorite = fleet.Tag is "LEVI" or "SEAL";
            for (var slot = 0; slot < fleet.Boats.Length; slot++)
            {
                var boat = fleet.Boats[slot];
                var submarineId = 1_700_000_000L + index * 10 + slot;
                var farming = boat.Kind is "farm" or "idle";
                var (parts, build, route) = farming
                    ? FarmingBuild(catalog, boat.Rank, unlocked)
                    : LevelingBuild(catalog, settings, boat.Rank, unlocked, slot);
                var returnAt = boat.Kind == "idle" ? 0 : now.AddHours(boat.ReturnsInHours * (boat.ReturnsInHours > 0 ? Stretch : 1)).ToUnixTimeSeconds();
                var next = catalog.ApplyExp(boat.Rank, 0, 0, catalog.MaximumRank + 1).NextLevelExp;
                Run(connection, "INSERT INTO submarine VALUES (@a, @b, @c, @d, @e, @f, @g, @h, @i, @j, @k, @l)",
                    id, submarineId, returnAt, BoatNames[slot], boat.Rank,
                    MessagePackSerializer.Serialize(boat.RouteKnown && boat.Kind != "idle" ? route : []),
                    (int)parts.Hull, (int)parts.Stern, (int)parts.Bow, (int)parts.Bridge, (long)(next * random.NextDouble() * .9), (long)next);
                if (farming) AddHistory(connection, random, id, submarineId, boat, build, fleet.HistoryDays, now,
                    catalog.CalculateDuration(route, build).TotalHours + settings.CollectionDelayMinutes / 60d + (index % 3 - 1) * .7);
            }

            if (fleet.Holder.Length == 0) continue;
            var observed = now.AddDays(-fleet.StockAgeDays);
            data.Fuel.Add(new(characterId, gameId, fleet.Holder, fleet.World, fleet.Tanks, observed, false));
            wallets.Add(new(characterId, gameId, fleet.Holder, fleet.World, random.Next(2, 90) * 137_411L, observed, false));
            if (index % 4 != 3) chests.Add(new(gameId, random.Next(5, 160) * 251_903L, observed.AddHours(-6)));
            // A generator of its own, so the parts can change without moving the other numbers of the demo.
            // The four FCs that once drew from the shared one still do, for the same reason.
            var shelf = new Random(410 + index);
            if (index is 0 or 5 or 12 or 13)
                foreach (var kinds in new[] { 2, 3, 3 }) _ = Enumerable.Range(0, kinds).Select(_ => random.Next(1, 21)).Distinct().ToDictionary(id => id, _ => random.Next(1, 4));
            if (fleet.Tag is "MIST" or "DRFT") continue;
            data.Parts.Add(new(gameId, 0, characterId, fleet.Holder, fleet.World, 0, "", SpareParts(shelf, 2), observed) { FreeCompanyTag = fleet.Tag });
            if (index % 4 != 3) data.Parts.Add(new(gameId, 1 + index % 5, 0, "", "", 0, "", SpareParts(shelf, 3), observed.AddHours(-6)));
            if (index % 5 != 4)
                data.Parts.Add(new(gameId, 0, characterId, fleet.Holder, fleet.World, 7_100_000_000UL + (ulong)index,
                    RetainerNames[index % RetainerNames.Length], SpareParts(shelf, 3), observed.AddDays(-index % 9)));
        }
        // The active character. Its wallet belongs to no tracked FC until the user includes it.
        wallets.Add(new(8_200_000_000UL, null, "Mira Saltmere", "Gilgamesh", 48_210_555, now, true));
        transaction.Commit();

        configuration.PartWatchlist.AddPlan("New alt FC", "Gilgamesh");
        configuration.Migrate();
        data.Balances = new GilBalanceSnapshot(wallets, chests);
        return data;
    }

    private static readonly string[] RetainerNames = ["Pennywhistle", "Oddments", "Barnacle", "Quillfeather", "Tidewick"];

    // The parts players really have lying around: what a common profile asks for next, and leftovers from before.
    private static Dictionary<int, int> SpareParts(Random random, int kinds)
    {
        int[] common = [1, 2, 3, 4, 4, 5, 5, 6, 10, 10, 10, 11, 13, 14, 16, 30];
        return Enumerable.Range(0, kinds).Select(_ => common[random.Next(common.Length)]).Distinct().ToDictionary(id => id, _ => random.Next(1, 4));
    }

    private static HashSet<uint> Unlocked(DalamudSubmarineCatalog catalog, uint limit)
    {
        var points = new HashSet<uint> { 1, 2 };
        bool added;
        do
        {
            added = false;
            foreach (var rule in catalog.UnlockRules)
                if (rule.UnlocksPoint <= limit && points.Contains(rule.SourcePoint)) added |= points.Add(rule.UnlocksPoint);
        } while (added);
        return points;
    }

    private static (SubmarineBuildParts, SubmarineBuild, uint[]) FarmingBuild(DalamudSubmarineCatalog catalog, int rank, HashSet<uint> unlocked)
    {
        foreach (var code in FarmBuilds)
        {
            if (!SubmarineParts.TryParseFarmingBuild(code, out var parts) || catalog.ResolveBuild(parts, rank) is not { } build) continue;
            var validation = catalog.ValidateRoute(SilverRoute, build, unlocked);
            if (validation.IsRunnable) return (parts, build, validation.Route.ToArray());
        }
        throw new InvalidOperationException($"No demo build can run the farming route at rank {rank}.");
    }

    private static (SubmarineBuildParts, SubmarineBuild, uint[]) LevelingBuild(
        DalamudSubmarineCatalog catalog, EtaSettings settings, int rank, HashSet<uint> unlocked, int slot)
    {
        var code = settings.BuildProfile.First(step => step.Contains(rank)).BuildCode;
        var parts = SubmarineParts.FromCode(code);
        var build = catalog.ResolveBuild(parts, rank)!;
        // Vary the routes a little: later boats skip the first choice's best sector.
        var available = unlocked.ToHashSet();
        uint[] route = [];
        for (var pass = 0; pass <= slot % 2; pass++)
        {
            var found = catalog.FindBestRoute(new RouteSearchRequest(build, available, SectorMask.From(available), default, settings)).Route;
            if (found is null) break;
            route = found.Route.ToArray();
            available.Remove(route[^1]);
        }
        return (parts, build, route);
    }

    private static void AddHistory(SQLiteConnection connection, Random random, byte[] fcId, long submarineId, Boat boat,
        SubmarineBuild build, int days, DateTimeOffset now, double cycleHours)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO loot VALUES (@fc, @sub, @at, @sector, @rank, @surv, @ret, @fav, @item, @count, 0, 0, 1)";
        var names = new[] { "@fc", "@sub", "@at", "@sector", "@rank", "@surv", "@ret", "@fav", "@item", "@count" };
        foreach (var name in names) command.Parameters.Add(new SQLiteParameter(name));
        // The voyage and about the wait that forecasts count, so what was earned and the forecast describe the same fleet.
        var at = now.AddHours(boat.ReturnsInHours - cycleHours - random.NextDouble() * 3);
        for (var day = 0; day < days; day++)
        {
            foreach (var sector in SilverRoute)
            {
                var salvage = random.NextDouble() < .86;
                object[] values =
                [
                    fcId, submarineId, at.ToUnixTimeSeconds(), (long)sector, day < 40 ? boat.Rank : boat.Rank - 1,
                    build.Surveillance, build.Retrieval, build.Favor,
                    (long)(salvage ? SalvageItems[Math.Min(7, (int)(random.NextDouble() * random.NextDouble() * 11))] : 5530), 1L + random.Next(3),
                ];
                for (var field = 0; field < names.Length; field++) command.Parameters[field].Value = values[field];
                command.ExecuteNonQuery();
            }
            // Collection is not perfectly regular: some evenings are skipped.
            at = at.AddHours(-(cycleHours + random.NextDouble() * 4 - 2 + (random.NextDouble() < .015 ? 24 : 0)));
        }
    }

    private static void Run(SQLiteConnection connection, string sql, params object[] values)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        for (var index = 0; index < values.Length; index++)
            command.Parameters.AddWithValue($"@{(char)('a' + index)}", values[index]);
        command.ExecuteNonQuery();
    }

    internal sealed class PartStore(DemoData data) : IPartObservationStore
    {
        public bool WritesBlocked => false;
        public IReadOnlyList<PartObservation> Load(ICollection<string> warnings) => data.Parts;
        public bool Save(IReadOnlyList<PartObservation> observations, ICollection<string> warnings) => true;
    }

    internal sealed class PartReader : IPartInventoryReader
    {
        /// <summary>The character that is logged in. Nobody is, unless a scene says so.</summary>
        internal PartObservation? Playing { get; set; }
        public IReadOnlyList<PartObservation> Read(DateTimeOffset now, ICollection<string> warnings) => Playing is null ? [] : [Playing with { ObservedAtUtc = now }];
    }

    /// <summary>A character in an FC that the tracker has not seen.</summary>
    internal static PartObservation Newcomer { get; } = new(9_100_000_099, 0, 8_300_000_000, "Tobin Larke", "Ultros", 0, "", new Dictionary<int, int>(), default);
    internal const string NewcomerTag = "PEAK";
}
