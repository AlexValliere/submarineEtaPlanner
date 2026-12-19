using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class PartInventoryPlannerTests
{
    private static readonly BuildProfileStep[] Profile =
    [
        new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 89, "SSUW"), new(90, 999, "WSCC"),
    ];

    [Theory]
    [InlineData(14, "SSSS", 15, "SSUS", "Unkiu bow")]
    [InlineData(15, "SSSS", 15, "SSUS", "Unkiu bow")]
    [InlineData(24, "SSUS", 25, "SSUW", "Whale bridge")]
    [InlineData(89, "SSUW", 90, "WSCC", "Whale hull, Coelacanth bow, Coelacanth bridge")]
    [InlineData(120, "SSUW", 120, "WSCC", "Whale hull, Coelacanth bow, Coelacanth bridge")]
    public void NextChangeUsesActualFittedPartsEvenWhenOverdue(int rank, string equipped, int when, string target, string names)
    {
        var plan = Plan([Sub(1, rank, equipped)]);
        var step = Assert.Single(Assert.Single(plan.Refits).Changes);
        Assert.Equal(when, step.Rank);
        Assert.Equal(target, step.Build);
        Assert.Equal(names, string.Join(", ", step.Added.Select(SubmarineParts.Name)));
        Assert.Equal(step.Added.Length, plan.Missing);
        Assert.Equal(step.Added.Order(), plan.Parts.Select(row => row.PartId).Order());
        Assert.DoesNotContain(plan.Parts, row => row.PartId == 4); // Shark stern stays fitted throughout.
    }

    [Fact]
    public void NextChangeCountsOneStoredBowOnlyOnceWithinItsOwnCompany()
    {
        var chest = Chest(10, 5);
        var otherChest = Chest(11, 5);
        var plan = Plan([Sub(1, 14, "SSSS"), Sub(2, 14, "SSSS")], [chest, otherChest]);
        var bow = Assert.Single(plan.Parts);
        Assert.Equal(5, bow.PartId);
        Assert.Equal(2, bow.Needed);
        Assert.Equal(1, bow.Chest);
        Assert.Null(bow.Retainers);
        Assert.Equal(1, bow.Missing);
        var retainer = new PartObservation(10, 0, 100, "Player", "World", 200, "Retainer",
            new Dictionary<int, int> { [5] = 1, [7] = 2 }, DateTimeOffset.UtcNow);
        var stocked = Plan([Sub(1, 14, "SSSS"), Sub(2, 14, "SSSS")], [chest, otherChest, retainer]);
        Assert.Equal(0, stocked.Missing);
        Assert.Equal(2, stocked.Parts.Single(row => row.PartId == 5).Stored);
        Assert.Equal(0, stocked.Parts.Single(row => row.PartId == 7).Needed);
    }

    [Fact]
    public void OneBowInCharacterBagsCoversOnlyOneUpgradeForTheCorrectFc()
    {
        var players = new[] { Bags(10, 100, 5), Bags(11, 101, 5), Bags(0, 102, 5) };
        var one = Plan([Sub(1, 14, "SSSS")], players);
        Assert.Equal(0, one.Missing);
        Assert.Equal(1, one.StoredTotal(PartSourceKind.Character));
        Assert.Null(one.StoredTotal(PartSourceKind.Retainer));
        var two = Plan([Sub(1, 14, "SSSS"), Sub(2, 14, "SSSS")], players);
        var bow = Assert.Single(two.Parts);
        Assert.Equal(1, bow.Characters);
        Assert.Null(bow.Chest);
        Assert.Null(bow.Retainers);
        Assert.Equal(1, bow.Missing);
    }

    [Fact]
    public void CharacterChestAndRetainerSourcesCombineWithoutCollidingOrCountingOldBags()
    {
        var first = Bags(10, 100, 5);
        var second = Bags(10, 101, 11);
        var retainer = new PartObservation(10, 0, 100, "Player", "World", 100, "Retainer",
            new Dictionary<int, int> { [13] = 1 }, DateTimeOffset.UtcNow);
        var old = first with { Counts = new Dictionary<int, int> { [14] = 1 }, ObservedAtUtc = DateTimeOffset.UnixEpoch };
        var sources = PartObservation.Normalize([first, second, old, Chest(10, 10), retainer]);
        var plan = Plan([Sub(1, 14, "SSSS")], sources, full: true);
        Assert.Equal(4, plan.Sources.Length);
        Assert.Equal(2, plan.StoredTotal(PartSourceKind.Character));
        Assert.Equal(1, plan.StoredTotal(PartSourceKind.Chest));
        Assert.Equal(1, plan.StoredTotal(PartSourceKind.Retainer));
        Assert.Equal(1, plan.Missing);
        Assert.Equal(14, Assert.Single(plan.Parts, row => row.Missing > 0).PartId);
        Assert.Equal(0, plan.Parts.Single(row => row.PartId == 13).Characters);
    }

    [Fact]
    public void ObservedEmptyBagsAreZeroAndUnobservedBagsAreUnknown()
    {
        var empty = Bags(10, 100, 5) with { Counts = new Dictionary<int, int>() };
        var plan = Plan([Sub(1, 14, "SSSS")], [empty]);
        Assert.Equal(0, plan.StoredTotal(PartSourceKind.Character));
        Assert.Equal(0, Assert.Single(plan.Parts).Characters);
        Assert.Equal(1, plan.Missing);
        Assert.Null(Assert.Single(Plan([Sub(1, 14, "SSSS")]).Parts).Characters);
    }

    [Fact]
    public void UnseenIsDifferentFromEmptyAndFcIdentityIsRequired()
    {
        var sub = Sub(1, 14, "SSSS");
        var planner = new PartInventoryPlanner(Profile, 149, [Chest(10, 5), Chest(11, 5) with { Counts = new Dictionary<int, int>() }]);
        var unknown = planner.Plan(Fleet([sub]) with { GameFreeCompanyId = null }, new(), false);
        Assert.Empty(unknown.Sources);
        Assert.Null(Assert.Single(unknown.Parts).Chest);
        var empty = planner.Plan(Fleet([sub]) with { GameFreeCompanyId = 11 }, new(), false);
        Assert.Single(empty.Sources);
        Assert.Equal(0, Assert.Single(empty.Parts).Chest);
    }

    [Fact]
    public void FullProfileIncludesFarmingBuildAndReusesEveryUnchangedSlot()
    {
        var plan = Plan([Sub(1, 14, "SSSS")], [Chest(10, 5)], full: true);
        Assert.Equal([15, 25, 90], Assert.Single(plan.Refits).Changes.Select(change => change.Rank));
        Assert.Equal([5, 10, 11, 13, 14], plan.Parts.Select(p => p.PartId).Order());
        Assert.Equal(4, plan.Missing);
        Assert.Empty(Plan([Sub(1, 90, "WSCC")], full: true).Parts);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(4, 4)]
    [InlineData(5, 4)]
    public void EmptyFleetPlansOnlyTheRequestedStartersWithoutCreatingTrackedSubmarines(int size, int count)
    {
        var fleet = Fleet([]);
        var planner = new PartInventoryPlanner(Profile, 149, []);
        var plan = planner.Plan(fleet, new(), false, size);
        Assert.Same(fleet, plan.Fleet);
        Assert.Empty(fleet.Submarines);
        Assert.Equal(count, plan.Refits.Length);
        Assert.Equal(count, plan.Refits.Select(r => r.Submarine.SubmarineId).Distinct().Count());
        Assert.Equal(count * 4, plan.Missing);
        Assert.All(plan.Refits, refit =>
        {
            Assert.True(refit.IsPlanned);
            Assert.Equal(1, refit.Submarine.Rank);
            Assert.Equal(SubmarineBuildParts.Empty, refit.Submarine.BuildParts);
            var change = Assert.Single(refit.Changes);
            Assert.Equal(1, change.Rank);
            Assert.Equal("SSSS", change.Build);
            Assert.Equal([3, 4, 1, 2], change.Added);
            Assert.Empty(change.Removed);
        });
        Assert.Empty(planner.Plan(fleet, new(), false).Refits);
    }

    [Fact]
    public void TargetIncludesPausedAndInvalidSubmarinesAndStopsAddingStartersAsTrackerCatchesUp()
    {
        var paused = Sub(1, 14, "SSSS");
        var invalid = Sub(2, 1, "SSSS") with { BuildParts = SubmarineBuildParts.Empty };
        var prefs = new FcPreferences { Submarines = { [1] = new() { Assignment = SubmarineAssignment.Paused } } };
        var planner = new PartInventoryPlanner(Profile, 149, []);
        var plan = planner.Plan(Fleet([paused, invalid]), prefs, false, 3);
        Assert.True(plan.Refits[0].Paused);
        Assert.NotNull(plan.Refits[1].Warning);
        Assert.Equal("Planned sub 1", Assert.Single(plan.Refits, refit => refit.IsPlanned).Submarine.Name);
        Assert.Equal(4, plan.Missing);
        var updated = Fleet([paused, invalid, Sub(3, 1, "SSSS")]);
        foreach (var target in new[] { 1, 3 })
        {
            var tracked = planner.Plan(updated, prefs, false, target);
            Assert.Equal(3, tracked.Refits.Length);
            Assert.DoesNotContain(tracked.Refits, refit => refit.IsPlanned);
            Assert.Equal(5, Assert.Single(tracked.Parts).PartId);
        }
    }

    [Fact]
    public void StartersFollowTheSavedRankOneBuildAndShareStockWithinTheFc()
    {
        var planner = new PartInventoryPlanner([new(1, 999, "SSUS")], 149,
            [Chest(10, 5), Bags(10, 100, 4), Chest(11, 5)]);
        var plan = planner.Plan(Fleet([]), new(), false, 2);
        Assert.Equal(6, plan.Missing);
        Assert.Equal([2, 3, 4, 5], plan.Parts.Select(part => part.PartId).Order());
        Assert.All(plan.Parts, part => Assert.Equal(2, part.Needed));
        Assert.Equal(1, plan.Parts.Single(part => part.PartId == 5).Missing);
    }

    [Fact]
    public void FullStarterProfileFitsAllFourSlotsOnceThenReusesReleasedPartsOnlyWhenAvailable()
    {
        var planner = new PartInventoryPlanner(Profile, 149, []);
        var plan = planner.Plan(Fleet([Sub(1, 89, "SSUW")]), new(), true, 2);
        var starter = Assert.Single(plan.Refits, refit => refit.IsPlanned);
        Assert.Equal([1, 15, 25, 90], starter.Changes.Select(change => change.Rank));
        Assert.Equal([4, 1, 1, 3], starter.Changes.Select(change => change.Added.Length));
        // The hull is needed immediately, before the tracked sub releases it at rank 90.
        Assert.Equal(1, plan.Parts.Single(part => part.PartId == 3).Missing);
        Assert.Equal([5, 10], plan.Parts.Where(part => part.Reused > 0).Select(part => part.PartId));
        Assert.Equal(10, plan.Missing);
        var repeated = new PartInventoryPlanner([new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 999, "SSSS")], 149, []);
        Assert.Equal(5, repeated.Plan(Fleet([]), new(), true, 1).Missing);
    }

    [Fact]
    public void MalformedProfileWarnsOnlyForStarterChangesInScope()
    {
        var badStart = new PartInventoryPlanner([new(1, 999, "XS")], 149, []).Plan(Fleet([]), new(), false, 1);
        Assert.True(Assert.Single(badStart.Refits).IsPlanned);
        Assert.True(badStart.Incomplete);
        Assert.Empty(badStart.Parts);
        var badLater = new PartInventoryPlanner([new(1, 14, "SSSS"), new(15, 999, "SSXS")], 149, []);
        Assert.Equal(4, badLater.Plan(Fleet([]), new(), false, 1).Missing);
        var full = badLater.Plan(Fleet([]), new(), true, 1);
        Assert.True(full.Incomplete);
        Assert.Contains("rank 15", Assert.Single(full.Refits).Warning);
        Assert.Empty(full.Parts);
    }

    [Fact]
    public void RepeatedStepsAndSwitchingBackDoNotRequireCraftingAgain()
    {
        BuildProfileStep[] profile =
        [
            new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 30, "SSUS"),
            new(31, 40, "SSSS"), new(41, 999, "SSUS"),
        ];
        var plan = new PartInventoryPlanner(profile, 149, []).Plan(Fleet([Sub(1, 1, "SSSS")]), new(), true);
        Assert.Equal([15, 31, 41], Assert.Single(plan.Refits).Changes.Select(change => change.Rank));
        Assert.Equal(5, Assert.Single(plan.Parts).PartId);
        Assert.Equal(1, plan.Missing);
    }

    [Fact]
    public void FirstSwapCanSupplyAnotherSubmarineButCannotUsePausedOrStillFittedParts()
    {
        var recipient = Sub(1, 14, "SSSS");
        var donor = Sub(2, 89, "SSUW");
        var plan = Plan([recipient, donor]);
        var bow = plan.Parts.Single(p => p.PartId == 5);
        Assert.Equal(1, bow.Reused);
        Assert.Equal(0, bow.Missing);
        var paused = new FcPreferences { Submarines = { [2] = new() { Assignment = SubmarineAssignment.Paused } } };
        var noTransfer = new PartInventoryPlanner(Profile, 149, []).Plan(Fleet([recipient, donor]), paused, false);
        Assert.True(noTransfer.Refits[1].Paused);
        Assert.Equal(1, noTransfer.Missing);
        Assert.Equal(1, Plan([recipient, Sub(2, 24, "SSUS")]).Parts.Single(p => p.PartId == 5).Missing);
    }

    [Theory]
    [InlineData(15, 89, 1)] // Due now, donor still one rank away.
    [InlineData(14, 25, 1)] // A much later removal cannot cover the next change.
    [InlineData(14, 89, 0)] // Both change on the next rank.
    [InlineData(13, 89, 0)] // Donor frees its bow first.
    public void ReuseDependsOnWhenTheOtherBowComesOff(int recipientRank, int donorRank, int missing)
    {
        var first = Sub(1, recipientRank, "SSSS");
        var second = Sub(2, donorRank, "SSUW");
        foreach (var full in new[] { false, true })
        {
            Assert.Equal(missing, Plan([first, second], full: full).Parts.Single(p => p.PartId == 5).Missing);
            Assert.Equal(missing, Plan([second, first], full: full).Parts.Single(p => p.PartId == 5).Missing);
        }
    }

    [Fact]
    public void InvalidCodesAndIncompleteOrWrongSlotTrackerDataNeverInventParts()
    {
        var planner = new PartInventoryPlanner([new(1, 999, "SSXS")], 149, []);
        var plan = planner.Plan(Fleet([Sub(1, 1, "SSSS")]), new(), false);
        Assert.True(plan.Incomplete);
        Assert.Empty(plan.Parts);
        var invalid = Plan([Sub(1, 15, "SSSS") with { BuildParts = SubmarineBuildParts.Empty },
            Sub(2, 15, "SSSS") with { BuildParts = new(1, 2, 3, 4) }]);
        Assert.All(invalid.Refits, sub => Assert.NotNull(sub.Warning));
        Assert.Empty(invalid.Parts);
    }

    [Fact]
    public void ModifiedPartsStayDistinctAndCodesRoundTripInHullSternBowBridgeOrder()
    {
        Assert.Equal(new SubmarineBuildParts(3, 4, 5, 10), SubmarineParts.FromCode("SSUW"));
        Assert.Equal(new SubmarineBuildParts(11, 4, 13, 14), SubmarineParts.FromCode("wscc"));
        Assert.Equal("Y+Y+Y+Y+", SubmarineParts.Format(new(39, 40, 37, 38)));
        Assert.Equal("Modified Syldra bridge", SubmarineParts.Name(38));
        var plan = Plan([Sub(1, 14, "SSSS")], [Chest(10, 25)]);
        Assert.Equal(1, plan.Missing);
        Assert.Equal(1, plan.Parts.Single(p => p.PartId == 25).Stored);
    }

    [Fact]
    public void CustomRangesRespectGameCapAndDefaultGapResolution()
    {
        var planner = new PartInventoryPlanner([new(90, 999, "WSCC"), new(1, 14, "SSSS")], 89, []);
        var plan = planner.Plan(Fleet([Sub(1, 14, "SSSS")]), new(), true);
        Assert.Equal(["SSUS", "SSUW"], Assert.Single(plan.Refits).Changes.Select(change => change.Build));
    }

    private static PartPlan Plan(SubmarineState[] subs, PartObservation[]? sources = null, bool full = false)
        => new PartInventoryPlanner(Profile, 149, sources ?? []).Plan(Fleet(subs), new(), full);

    private static FcState Fleet(SubmarineState[] subs)
        => new([1], "FC", "World", new HashSet<uint>(), new HashSet<uint>(), subs) { GameFreeCompanyId = 10 };

    private static SubmarineState Sub(int id, int rank, string build)
        => new([1], id, $"Sub {id}", rank, 0, 100, SubmarineParts.FromCode(build), DateTimeOffset.MinValue, [], true, []);

    private static PartObservation Chest(ulong fc, int id)
        => new(fc, 1, 0, "", "", 0, "", new Dictionary<int, int> { [id] = 1 }, DateTimeOffset.UtcNow);

    private static PartObservation Bags(ulong fc, ulong player, int id)
        => new(fc, 0, player, "Player", "World", 0, "", new Dictionary<int, int> { [id] = 1 }, DateTimeOffset.UtcNow);
}
