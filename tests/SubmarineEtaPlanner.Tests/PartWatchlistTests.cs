using System.Text.Json;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.TrackerData;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class PartWatchlistTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"PartWatchlist":null}""")]
    [InlineData("""{"PartWatchlist":{"Companies":null}}""")]
    public void MissingWatchlistDefaultsToFollowingNewTrackerCompanies(string json)
    {
        var config = JsonSerializer.Deserialize<Configuration>(json)!;
        config.Migrate();
        Assert.True(config.PartWatchlist.AutoWatchNewFcs);
        Assert.Empty(config.PartWatchlist.Companies);
        Assert.False(config.Migrate());
    }

    [Fact]
    public void MigrationDropsInvalidOrDuplicateCompaniesAndRepairsSizesOnce()
    {
        var config = new Configuration();
        config.Migrate();
        var entry = new PartCompany("cc2a", 42, "TAG", "World", 9, Watching: false, LastTrackedCount: -1);
        config.PartWatchlist.Companies =
        [
            null!, new("123", null, "Odd", "World", 1), new("ZZ", null, "Invalid", "World", 1),
            new("00", 0, "Invalid", "World", 1), entry, entry with { FcIdKey = "2A" },
            entry with { FcIdKey = "CC2A", GameFreeCompanyId = null },
        ];
        Assert.True(config.Migrate());
        Assert.Equal(entry with { FcIdKey = "CC2A", FleetSize = 4, LastTrackedCount = 0 },
            Assert.Single(config.PartWatchlist.Companies));
        Assert.False(config.Migrate());
    }

    [Fact]
    public void ForecastsGetThePlannedNumberOfEveryTrackedFc()
    {
        var list = new PartWatchlist();
        Assert.Equal(PartWatchlist.DefaultFleetSize, list.FleetSizeOfNewFcs);
        list.Sync([Tracker(42, 1), Tracker(43, 2)]);
        list.AddPlan("Manual", "World", 2);
        var (kept, removed) = (Tracker(42, 1).FcIdKey, Tracker(43, 2).FcIdKey);
        list.Watch(list.Companies.Single(company => company.FcIdKey == kept), 3);
        list.Remove(list.Companies.Single(company => company.FcIdKey == removed));

        // An FC off the list has no plan, so nothing is added to it. A name without an FC has no forecast.
        var sizes = list.PlannedFleetSizes();
        Assert.Equal([(kept, 3), (removed, 0)], sizes.Select(item => (item.Key, item.Value)).OrderByDescending(item => item.Value));
        Assert.Equal(3, sizes[kept.ToLowerInvariant()]);

        list.AutoWatchNewFcs = false;
        Assert.Equal(0, list.FleetSizeOfNewFcs);
    }

    [Fact]
    public void RemovedCompanyStaysRemovedAfterRestartRenameAndDifferentTrackerEncoding()
    {
        var config = new Configuration();
        config.Migrate();
        var original = PartCompany.ForGameFc(42, "Old", "World");
        config.PartWatchlist.Watch(original, 3);
        config.PartWatchlist.Remove(Assert.Single(config.PartWatchlist.Companies));
        var manual = config.PartWatchlist.AddPlan("Manual", "World", 2);
        config.PartWatchlist.AutoWatchNewFcs = false;
        var restored = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(config))!;
        restored.Migrate();

        var list = restored.PartWatchlist;
        Assert.False(list.AutoWatchNewFcs);
        Assert.Contains(manual!, list.Companies);
        var tracker = Tracker(42, 1) with { FcId = [0xCC, 42] };
        Assert.NotEqual(original.FcIdKey, tracker.FcIdKey);
        Assert.True(list.Sync([tracker]));
        Assert.False(list.Sync([tracker]));
        var synced = Assert.Single(list.Companies, item => item.GameFreeCompanyId == 42);
        Assert.True(synced.FromTracker);
        Assert.Equal(tracker.FcIdKey, synced.FcIdKey);
        Assert.Equal(tracker.FreeCompanyTag, synced.Label);
        Assert.Equal(1, synced.LastTrackedCount);
        Assert.Equal(3, synced.FleetSize);
        Assert.False(synced.Watching);
        Assert.Equal(manual!.FcIdKey, Assert.Single(list.Resolve([tracker])).Fleet.FcIdKey);

        list.Watch(original, 4);
        var readded = Assert.Single(list.Resolve([tracker]), result => result.Fleet.GameFreeCompanyId == 42);
        Assert.Same(tracker, readded.Fleet);
        Assert.Equal(4, readded.TargetSize);
        Assert.Equal(2, list.Companies.Count);
    }

    [Fact]
    public void DuplicateTrackerEncodingsChooseThePopulatedFleetWithoutRepeatedUpdates()
    {
        var empty = Tracker(42);
        var active = Tracker(42, 2) with { FcId = [0xCC, 42] };
        var list = new PartWatchlist();
        Assert.True(list.Sync([empty, active]));
        Assert.False(list.Sync([active, empty]));
        Assert.Equal(2, Assert.Single(list.Companies).LastTrackedCount);
        Assert.Same(active, Assert.Single(list.Resolve([empty, active])).Fleet);
    }

    [Fact]
    public void AutoWatchOnlyAffectsNewIdsEvenWhenTheTagAndWorldAreIdentical()
    {
        var list = new PartWatchlist { AutoWatchNewFcs = false };
        var first = Tracker(1);
        var second = Tracker(2);
        var third = Tracker(3, 1);
        list.Sync([first]);
        Assert.Empty(list.Resolve([first]));
        list.AutoWatchNewFcs = true;
        list.Sync([first, second, third]);
        var watched = list.Resolve([first, second, third]).ToArray();
        Assert.Equal(3, list.Companies.Count);
        Assert.Equal(4, Assert.Single(watched, result => result.Fleet == second).TargetSize);
        Assert.Equal(4, Assert.Single(watched, result => result.Fleet == third).TargetSize);
        Assert.DoesNotContain(watched, result => result.Fleet == first);
        list.AutoWatchNewFcs = false;
        Assert.False(list.Sync([first, second, third]));
        Assert.Equal(2, list.Resolve([first, second, third]).Count());
    }

    [Fact]
    public void LinkingToAnUnwatchedCharacterDoesNotReplaceACustomPlanWithTheDefault()
    {
        var list = new PartWatchlist();
        var plan = list.AddPlan("Manual", "World", 2)!;
        var recorded = PartCompany.ForGameFc(42, "TAG", "World") with { Watching = false };
        Assert.True(list.Link(plan, recorded));
        Assert.Equal(2, Assert.Single(list.Resolve([])).TargetSize);
    }

    [Fact]
    public void FreshManualAndCurrentCompaniesDefaultToFourSubmarines()
    {
        var list = new PartWatchlist();
        Assert.Equal(4, Assert.IsType<PartCompany>(list.AddPlan("Manual", "World")).FleetSize);
        Assert.Equal(4, PartCompany.ForGameFc(42, "TAG", "World").FleetSize);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void TrackerFillsOnlyUnbuiltSlotsAndPreservesExplicitSizesAcrossSync(int chosenSize)
    {
        var list = new PartWatchlist();
        var planner = new PartInventoryPlanner(EtaSettings.CreateDefault().BuildProfile, 149, []);
        var partial = Tracker(42, 2);
        list.Sync([partial]);
        var (fleet, target, _) = Assert.Single(list.Resolve([partial]));
        Assert.Equal(4, target);
        var refits = planner.Plan(fleet, new(), false, target).Refits;
        Assert.Equal(4, refits.Length);
        Assert.Equal(2, refits.Count(refit => refit.IsPlanned));

        list.Watch(Assert.Single(list.Companies), chosenSize);
        foreach (var tracked in new[] { Tracker(42), Tracker(42, 3) })
        {
            list.Sync([tracked]);
            var item = Assert.Single(list.Resolve([tracked]));
            Assert.Equal(chosenSize, item.TargetSize);
            var plan = planner.Plan(item.Fleet, new(), false, item.TargetSize);
            Assert.Equal(Math.Max(0, chosenSize - tracked.Submarines.Count), plan.Refits.Count(refit => refit.IsPlanned));
        }
    }

    [Fact]
    public void OfflinePickerUsesLatestRecordedTagAcrossAltsWithoutAddingACompany()
    {
        var first = new PartObservation(42, 0, 100, "Player", "World", 0, "",
            new Dictionary<int, int>(), DateTimeOffset.UnixEpoch) { FreeCompanyTag = "OLD" };
        var second = first with { CharacterId = 200, CharacterName = "Alt", FreeCompanyTag = "NEW",
            ObservedAtUtc = first.ObservedAtUtc.AddMinutes(1) };
        var retainer = first with { RetainerId = 1, RetainerName = "Retainer", FreeCompanyTag = null,
            ObservedAtUtc = first.ObservedAtUtc.AddMinutes(2) };
        var sources = PartObservation.Normalize([retainer, second, first]);
        var list = new PartWatchlist();
        var candidate = Assert.Single(PartCompany.FromObservations(sources));
        Assert.False(candidate.Watching);
        Assert.Equal(4, candidate.FleetSize);
        Assert.Equal("NEW - World", candidate.DisplayName);
        list.Watch(candidate, 2);
        var fleet = Assert.Single(list.Resolve([])).Fleet;
        Assert.Equal(42UL, fleet.GameFreeCompanyId);
        Assert.Equal("NEW", fleet.FreeCompanyTag);
        Assert.Equal("NEW", Assert.Single(PartCompany.FromObservations(sources.Where(s => s.CharacterId == 100).ToArray())).Label);
    }

    [Fact]
    public void OfflinePickerKeepsLegacyFallbackSeparateFromOtherFcsAndExcludesUnassignedOwners()
    {
        var first = new PartObservation(42, 0, 100, "Player", "World", 0, "",
            new Dictionary<int, int>(), DateTimeOffset.UnixEpoch);
        var other = first with { FreeCompanyId = 99, CharacterId = 200, FreeCompanyTag = "NEW" };
        var sources = PartObservation.Normalize([first, other, other with { CharacterId = 300, FreeCompanyId = 0 }]);
        var options = PartCompany.FromObservations(sources);
        Assert.Equal(2, options.Length);
        Assert.Equal("FC of Player", options.Single(item => item.GameFreeCompanyId == 42).Label);
        Assert.Equal("NEW", options.Single(item => item.GameFreeCompanyId == 99).Label);
    }

    [Fact]
    public void LocalCompanyLabelUpdatesByIdUntilTrackerTakesOver()
    {
        var list = new PartWatchlist();
        list.Watch(PartCompany.ForGameFc(42, "FC of Alt", "World"), 4);
        Assert.False(list.UpdateLocalLabel(99, "Other", "World"));
        Assert.False(list.UpdateLocalLabel(42, " ", "World"));
        Assert.True(list.UpdateLocalLabel(42, "New", "World"));
        Assert.False(list.UpdateLocalLabel(42, "New", "World"));
        Assert.Equal("New", Assert.Single(list.Resolve([])).Fleet.FreeCompanyTag);
        var tracked = Tracker(42);
        Assert.True(list.Sync([tracked]));
        Assert.False(list.UpdateLocalLabel(42, "Old", "World"));
        Assert.Equal("TAG", Assert.Single(list.Companies).Label);
        Assert.Equal(4, Assert.Single(list.Resolve([tracked])).TargetSize);
    }

    [Fact]
    public void ManualPlansAreDistinctUntilExplicitlyLinkedAndCanBeDeleted()
    {
        var list = new PartWatchlist();
        Assert.Null(list.AddPlan(" ", "World", 1));
        Assert.Null(list.AddPlan("Tag", "", 1));
        var plan = Assert.IsType<PartCompany>(list.AddPlan(" TAG ", " World ", 9));
        Assert.Null(list.AddPlan("tag", "world", 2));
        Assert.Equal(4, plan.FleetSize);
        var other = Assert.IsType<PartCompany>(list.AddPlan("TAG", "Other", 0));
        Assert.Equal(1, other.FleetSize);
        Assert.False(list.Link(plan, other));
        list.Remove(other);
        var tracked = Tracker(42, 1);
        list.Sync([tracked]);
        Assert.Equal(2, list.Resolve([tracked]).Count());
        var known = Assert.Single(list.Companies, item => item.FromTracker);
        list.Remove(known);
        Assert.True(list.Link(plan, Assert.Single(list.Companies, item => item.FromTracker)));
        Assert.False(list.Link(plan, known));
        var linked = Assert.Single(list.Resolve([tracked]));
        Assert.Same(tracked, linked.Fleet);
        Assert.Equal(4, linked.TargetSize);
        Assert.Single(list.Companies);
    }

    [Fact]
    public void LinkingToCurrentFcWithoutTrackerPreservesLargerTargetAndNumericIdentity()
    {
        const ulong id = 0x1234_5678_9ABC_DEF0;
        var list = new PartWatchlist();
        var manual = list.AddPlan("Future fleet", "World", 2)!;
        var destination = PartCompany.ForGameFc(id, "TAG", "World") with { FleetSize = 3 };
        Assert.True(list.Link(manual, destination));
        var (fleet, target, waiting) = Assert.Single(list.Resolve([]));
        Assert.Equal(id, FreeCompanyIdDecoder.TryDecode(fleet.FcId));
        Assert.Equal(id, fleet.GameFreeCompanyId);
        Assert.Equal(3, target);
        Assert.False(waiting);
        Assert.Empty(fleet.Submarines);
        Assert.False(fleet.UnlockDataKnown);
    }

    [Fact]
    public void ActualSubmarinesReplacePlannedSlotsAndTemporaryTrackerLossNeverRecreatesStarters()
    {
        var list = new PartWatchlist();
        list.Watch(PartCompany.ForGameFc(42, "TAG", "World"), 2);
        var chest = new PartObservation(42, 1, 0, "", "", 0, "",
            new Dictionary<int, int> { [3] = 1, [5] = 1 }, DateTimeOffset.UtcNow);
        var planner = new PartInventoryPlanner(EtaSettings.CreateDefault().BuildProfile, 149, [chest]);
        PartPlan Resolve(FcState[] tracked, bool expectWaiting = false)
        {
            list.Sync(tracked);
            var (fleet, target, waiting) = Assert.Single(list.Resolve(tracked));
            Assert.Equal(expectWaiting, waiting);
            var plan = planner.Plan(fleet, new(), false, target);
            Assert.Equal(chest, Assert.Single(plan.Sources));
            return plan;
        }

        var starters = Resolve([]);
        Assert.Equal(7, starters.Missing); // Two Shark sets with one hull in stock.
        Assert.All(starters.Refits, refit => Assert.True(refit.IsPlanned));
        var first = Tracker(42, 1);
        var mixed = Resolve([first]);
        Assert.Single(first.Submarines);
        Assert.Single(mixed.Refits, refit => refit.IsPlanned);
        Assert.Equal(3, mixed.Missing); // The tracked R14 boat can use the stored Unkiu bow.

        var offline = Resolve([], expectWaiting: true);
        Assert.Empty(offline.Refits);
        Assert.Equal(0, offline.Missing);
        var actual = Resolve([Tracker(42, 2)]);
        Assert.Equal(2, actual.Refits.Length);
        Assert.DoesNotContain(actual.Refits, refit => refit.IsPlanned);
        Assert.Equal(1, actual.Missing); // Two bows needed, shared stock covers one.
    }

    private static FcState Tracker(byte id, int count = 0)
    {
        byte[] key = [id];
        var subs = Enumerable.Range(1, count).Select(number => new SubmarineState(key, number,
            $"Boat {number}", 14, 0, 100, SubmarineParts.FromCode("SSSS"), DateTimeOffset.MinValue,
            [], true, [])).ToArray();
        return new(key, "TAG", "World", new HashSet<uint>(), new HashSet<uint>(), subs) { GameFreeCompanyId = id };
    }
}
