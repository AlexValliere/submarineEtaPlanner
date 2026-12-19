using System.Text.Json;
using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class IgnoreForCraftingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IgnoringKeepsStockAndSkipsTrackedPausedInvalidAndPlannedSubmarines(bool full)
    {
        var fleet = Fleet(1, Sub(1), Sub(2), Sub(3) with { BuildParts = SubmarineBuildParts.Empty });
        var prefs = new FcPreferences
        {
            IgnoreForCrafting = true,
            Submarines = { [2] = new() { Assignment = SubmarineAssignment.Paused } },
        };
        var stock = new PartObservation(1, 1, 0, "", "", 0, "", new Dictionary<int, int> { [5] = 2 }, DateTimeOffset.UtcNow);
        var bags = stock with { ChestTab = 0, CharacterId = 10, CharacterName = "Owner", World = "World" };
        var planner = new PartInventoryPlanner(EtaSettings.CreateDefault(), 149,
            [stock, bags, bags with { RetainerId = 20, RetainerName = "Helper" }]);
        var ignored = planner.Plan(fleet, prefs, full, 4);
        Assert.True(ignored.IgnoreForCrafting);
        Assert.Empty(ignored.Refits);
        Assert.False(ignored.Incomplete);
        Assert.Equal(0, ignored.Missing);
        Assert.Equal(3, ignored.Sources.Length);
        Assert.Equal(new PartBalance(5, 0, 0, 2, 2, 2), Assert.Single(ignored.Parts));

        prefs.IgnoreForCrafting = false;
        var restored = planner.Plan(fleet, prefs, full, 4);
        Assert.False(restored.IgnoreForCrafting);
        Assert.True(restored.Missing > 0);
        Assert.True(restored.Incomplete);
        Assert.True(restored.Refits[1].Paused);
        Assert.Single(restored.Refits, refit => refit.IsPlanned);
        Assert.Equal(ignored.Sources, restored.Sources);
    }

    [Fact]
    public void SummaryExcludesIgnoredShortagesAndWaitingWarningsOnlyForThatCompany()
    {
        var planner = new PartInventoryPlanner(EtaSettings.CreateDefault(), 149, []);
        var first = planner.Plan(Fleet(1, Sub(1)), new(), false);
        var other = planner.Plan(Fleet(2, Sub(1)), new(), false);
        var ignored = first with { IgnoreForCrafting = true, WaitingForTracker = true };
        Assert.False(ignored.Incomplete);
        var summary = PartCraftSummary.Create([ignored, other]);
        Assert.Equal(1, summary.FcCount);
        Assert.Equal(1, summary.Total);
        Assert.Empty(summary.Incomplete);
        Assert.Same(other.Fleet, Assert.Single(summary.Unobserved));
        Assert.Same(other.Fleet, Assert.Single(Assert.Single(summary.Rows).FreeCompanies).Fleet);
        Assert.Equal(2, PartCraftSummary.Create([first, other]).Total);
    }

    [Fact]
    public void PerCompanyPreferenceSurvivesSavingWithoutHidingTheFcOrChangingForecasts()
    {
        var config = new Configuration();
        config.Migrate();
        var prefs = config.GetFcPreferences("01");
        Assert.False(prefs.IgnoreForCrafting);
        var draft = FcSetupDraft.Capture(prefs, [1]);
        prefs.IgnoreForCrafting = true;
        Assert.False(draft.ApplyTo(prefs).EtaRefreshRequired);
        var restored = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(config))!;
        restored.Migrate();
        Assert.True(restored.GetFcPreferences("01").IgnoreForCrafting);
        Assert.False(restored.GetFcPreferences("02").IgnoreForCrafting);
        Assert.True(restored.IsFcVisible("01"));
        Assert.Empty(restored.GetHiddenFreeCompanyIds());
        Assert.Empty(restored.GetSimulationOverrides());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void LinkingAndTrackerKeyChangesKeepTheIgnoreChoice(bool manualIgnored, bool currentIgnored)
    {
        var config = new Configuration();
        var manual = config.PartWatchlist.AddPlan("Manual", "World")!;
        var current = PartCompany.ForGameFc(1, "TAG", "World");
        config.GetFcPreferences(manual.FcIdKey).IgnoreForCrafting = manualIgnored;
        config.GetFcPreferences(current.FcIdKey).IgnoreForCrafting = currentIgnored;
        Assert.True(config.LinkPartPlan(manual, current));
        Assert.True(config.GetFcPreferences(current.FcIdKey).IgnoreForCrafting);
        var tracked = Fleet(1) with { FcId = [0xCC, 1] };
        Assert.True(config.PartWatchlist.Sync([tracked], config.CopyInventoryPreferences));
        Assert.True(config.GetFcPreferences(tracked.FcIdKey).IgnoreForCrafting);
    }

    private static FcState Fleet(byte id, params SubmarineState[] subs)
        => new([id], $"FC{id}", "World", new HashSet<uint>(), new HashSet<uint>(), subs) { GameFreeCompanyId = id };

    private static SubmarineState Sub(int id)
        => new([1], id, $"Sub {id}", 14, 0, 100, SubmarineParts.FromCode("SSSS"), DateTimeOffset.MinValue, [], true, []);
}
