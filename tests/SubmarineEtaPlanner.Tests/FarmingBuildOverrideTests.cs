using System.Text.Json;
using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class FarmingBuildOverrideTests
{
    private static EtaSettings Settings() => new()
    {
        TargetRank = 90,
        BuildProfile = [new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 89, "SSUW"), new(90, 999, "WSCC")],
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompanyOverridesUseTheFittedPartsAndLeaveOtherCompaniesAlone(bool full)
    {
        var settings = Settings();
        var planner = new PartInventoryPlanner(settings, 149, []);
        var a = Fleet(1, Sub(1, 89, "SSUW"), Sub(2, 98, "SSUC"));
        var b = Fleet(2, Sub(1, 90, "SSUW"));
        var c = Fleet(3, Sub(1, 92, "SSUW"));
        var first = planner.Plan(a, new() { FarmingBuildOverride = "SSUC" }, full);
        var second = planner.Plan(b, new() { FarmingBuildOverride = "SSUW" }, full);
        var third = planner.Plan(c, new(), full);
        var change = Assert.Single(first.Refits[0].Changes);
        Assert.Equal(90, change.Rank);
        Assert.Equal("SSUC", change.Build);
        Assert.Equal([14], change.Added);
        Assert.Empty(first.Refits[1].Changes);
        Assert.Equal(0, second.Missing);
        Assert.Equal(3, third.Missing);
        Assert.Equal("WSCC", Assert.Single(third.Refits[0].Changes).Build);
        Assert.Equal("WSCC", settings.BuildProfile[^1].BuildCode);
        var summary = PartCraftSummary.Create([first, second, third]);
        Assert.Equal(4, summary.Total);
        Assert.Equal(2, summary.FcCount);
        Assert.Equal([a, c], summary.Rows.Single(row => row.PartId == 14).FreeCompanies.Select(need => need.Fleet));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FarmersKeepTheirPartsWhenTheProfileOnlySaysHowToLevel(bool full)
    {
        var settings = EtaSettings.CreateDefault();
        var prefs = new FcPreferences { Submarines = { [4] = new() { Assignment = SubmarineAssignment.Farming }, [5] = new() { Assignment = SubmarineAssignment.Leveling } } };
        var fleet = Fleet(1, Sub(1, 131, "SSUC"), Sub(2, settings.TargetRank, "SSUC"), Sub(3, settings.TargetRank - 1, "SSUC"), Sub(4, 60, "SSUC"), Sub(5, 131, "SSUC"));
        var plan = new PartInventoryPlanner(settings, 149, []).Plan(fleet, prefs, full);
        Assert.Equal([true, true, false, true, false], plan.Refits.Select(refit => refit.KeepsParts));
        Assert.Equal([0, 0, 1, 0, 1], plan.Refits.Select(refit => refit.Changes.Count));
        Assert.Equal(2, plan.Missing);
        // A low target does not turn the default leveling builds into farming builds.
        Assert.Empty(BuildSteps.ForFarmers(settings.BuildProfile, 149));
        Assert.Equal(0, new PartInventoryPlanner(settings, 149, []).Plan(Fleet(1, Sub(1, 26, "SSUC")), new() { TargetRankOverride = 20 }, full).Missing);
    }

    [Theory]
    [InlineData(90, 90, "WSCC")]
    [InlineData(91, 91, "WSCC")]
    [InlineData(89, null, null)]
    public void AProfileChangeCountsForFarmersFromTheTargetRankOn(int from, int? asked, string? build)
    {
        var settings = Settings();
        settings.BuildProfile = [new(1, 14, "SSSS"), new(15, from - 1, "SSUS"), new(from, 999, "WSCC")];
        var change = new PartInventoryPlanner(settings, 149, []).Plan(Fleet(1, Sub(1, 90, "SSUC")), new(), true).Refits[0].Changes.SingleOrDefault();
        Assert.Equal((asked, build), (change?.Rank, change?.Build));
        // FC setup names the same build.
        var step = BuildSteps.ForFarmers(settings.BuildProfile, 149).FirstOrDefault(step => step.From >= 90);
        Assert.Equal((asked, build), (step?.From, step?.Code));
        Assert.Equal(from switch { 90 => "WSCC", 91 => "As fitted, WSCC from 91", _ => "As fitted" },
            BuildSteps.FarmingLabel(BuildSteps.From(BuildSteps.ForFarmers(settings.BuildProfile, 149), 90), 90));
        // A rank nobody can reach changes nothing.
        Assert.Equal(2, BuildSteps.ForFarmers(settings.BuildProfile, from - 1).Count);
    }

    [Theory]
    [InlineData(80, "SSUC, WSCC from 105")]
    [InlineData(79, "As fitted, SSUC from 80, WSCC from 105")]
    [InlineData(81, "As fitted, WSCC from 105")]
    [InlineData(20, "As fitted, 3 changes from 25")]
    [InlineData(25, "SSUW, 2 changes from 80")]
    [InlineData(106, "As fitted")]
    public void TheLabelNamesEveryChangeAFarmerWillGet(int target, string label)
    {
        BuildProfileStep[] profile = [new(1, 14, "SSSS"), new(15, 24, "SSUS"), new(25, 79, "SSUW"), new(80, 104, "SSUC"), new(105, 999, "WSCC")];
        Assert.Equal(label, BuildSteps.FarmingLabel(BuildSteps.From(BuildSteps.ForFarmers(profile, 149), target), target));
    }

    [Fact]
    public void RoleAndFcTargetControlWhenTheOverrideApplies()
    {
        var prefs = new FcPreferences
        {
            TargetRankOverride = 76,
            FarmingBuildOverride = "SSUC",
            Submarines =
            {
                [12] = new() { Assignment = SubmarineAssignment.Farming },
                [9] = new() { Assignment = SubmarineAssignment.Leveling },
                [21] = new() { Assignment = SubmarineAssignment.Paused },
            },
        };
        var fleet = Fleet(1, Sub(5, 65, "SSUW"), Sub(12, 63, "SSUW"), Sub(9, 91, "SSUW"), Sub(21, 100, "SSUW"));
        var plan = new PartInventoryPlanner(Settings(), 149, []).Plan(fleet, prefs, true);
        Assert.Equal([(76, "SSUC"), (63, "SSUC"), (91, "WSCC")],
            plan.Refits.SelectMany(r => r.Changes.Select(step => (step.Rank, step.Build))));
        Assert.True(plan.Refits[3].Paused);
        Assert.Empty(plan.Refits[3].Changes);
        Assert.Equal(3, plan.Parts.Single(part => part.PartId == 14).Needed);
    }

    [Fact]
    public void PlannedBoatsFollowTheProfileUpToTheGlobalTargetEvenWithoutARankBoundary()
    {
        var settings = EtaSettings.CreateDefault();
        settings.TargetRank = 87;
        var planner = new PartInventoryPlanner(settings, 149, []);
        var prefs = new FcPreferences { FarmingBuildOverride = "WSCC++" };
        var next = planner.Plan(Fleet(1), prefs, false, 2);
        Assert.Equal(8, next.Missing);
        var full = planner.Plan(Fleet(1), prefs, true, 2);
        Assert.All(full.Refits, refit =>
        {
            Assert.Equal([1, 15, 25, 87], refit.Changes.Select(change => change.Rank));
            Assert.Equal("WSCC++", refit.Changes[^1].Build);
        });
        Assert.Equal([24, 31, 33, 34], full.Parts.Where(p => p.PartId > 20).Select(p => p.PartId));
        Assert.All(full.Parts, part => Assert.Equal(2, part.Missing));
    }

    [Fact]
    public void ModifiedHullOnlyRequiresTheMissingModifiedPartAndRespectsStock()
    {
        var prefs = new FcPreferences { FarmingBuildOverride = "W+SCC" };
        var fleet = Fleet(1, Sub(1, 90, "WSCC"), Sub(2, 105, "WSCC"));
        var chest = new PartObservation(1, 1, 0, "", "", 0, "",
            new Dictionary<int, int> { [11] = 4, [31] = 1 }, DateTimeOffset.UtcNow);
        var planner = new PartInventoryPlanner(Settings(), 149, [chest]);
        var plan = planner.Plan(fleet, prefs, true);
        var missing = Assert.Single(plan.Parts, part => part.Missing > 0);
        Assert.Equal(31, missing.PartId);
        Assert.Equal(1, missing.Missing);
        Assert.Equal(0, planner.Plan(fleet, new(), false).Missing);
    }

    [Fact]
    public void SavingASeparateSetupDraftAndReopeningConfigurationKeepsTheOverrideOutOfSimulation()
    {
        var config = new Configuration();
        config.Migrate();
        var preferences = config.GetFcPreferences("01");
        var draft = FcSetupDraft.Capture(preferences, [1]);
        preferences.FarmingBuildOverride = " w+s+c+c+ ";
        Assert.False(draft.ApplyTo(preferences).EtaRefreshRequired);
        var restored = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(config))!;
        Assert.True(restored.Migrate());
        Assert.False(restored.Migrate());
        Assert.Equal("WSCC++", restored.GetFcPreferences("01").FarmingBuildOverride);
        Assert.Empty(restored.GetSimulationOverrides());
        restored.GetFcPreferences("01").FarmingBuildOverride = "BAD!";
        Assert.True(restored.Migrate());
        Assert.Null(restored.GetFcPreferences("01").FarmingBuildOverride);
    }

    [Theory]
    [InlineData(null, "W+SCC")]
    [InlineData("SSUC", "SSUC")]
    public void LinkingPlansPreservesTheCurrentFcsChoiceAndHandlesAReencodedTrackerId(string? existing, string expected)
    {
        var config = new Configuration();
        var list = config.PartWatchlist;
        var manual = list.AddPlan("Manual", "World", 4)!;
        config.GetFcPreferences(manual.FcIdKey).FarmingBuildOverride = "W+SCC";
        config.GetFcPreferences(manual.FcIdKey).Favorite = true;
        var live = PartCompany.ForGameFc(1, "FC", "World");
        config.GetFcPreferences(live.FcIdKey).FarmingBuildOverride = existing;
        Assert.True(config.LinkPartPlan(manual, live));
        Assert.DoesNotContain(manual.FcIdKey, config.FreeCompanyPreferences.Keys);
        config.GetFcPreferences(live.FcIdKey).TargetRankOverride = 84;
        var tracked = Fleet(1, Sub(1, 90, "WSCC")) with { FcId = [0xCC, 1] };
        config.GetFcPreferences(tracked.FcIdKey).TargetRankOverride = 95;
        Assert.True(list.Sync([tracked], config.CopyInventoryPreferences));
        Assert.Equal(84, config.FreeCompanyPreferences[live.FcIdKey].TargetRankOverride);
        var saved = config.FreeCompanyPreferences[tracked.FcIdKey];
        Assert.Equal(95, saved.TargetRankOverride);
        Assert.Equal(expected, saved.FarmingBuildOverride);
        Assert.True(saved.Favorite);
        Assert.Equal(4, Assert.Single(list.Resolve([tracked])).TargetSize);
    }

    private static FcState Fleet(byte id, params SubmarineState[] subs)
        => new([id], $"FC{id}", "World", new HashSet<uint>(), new HashSet<uint>(), subs) { GameFreeCompanyId = id };

    private static SubmarineState Sub(int id, int rank, string build)
        => new([1], id, $"Sub {id}", rank, 0, 100, SubmarineParts.FromCode(build), DateTimeOffset.MinValue, [], true, []);
}
