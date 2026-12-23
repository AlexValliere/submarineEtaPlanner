using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class SettingsReachTests
{
    private static readonly string[] Strategies = ["Recommended", "Now", "Slots", "Everything"];
    private readonly Dictionary<string, FcPreferences> preferences = [];

    [Fact]
    public void WithoutPreferencesEverySubmarineFollows()
    {
        var reach = Reach(Fleet(1, "AAA", 10, 90), Fleet(2, "BBB", 100));

        Assert.Equal([10, 90, 100], reach.Following.Order());
        Assert.Equal(1, reach.LevelingAt(90));
        Assert.Equal(3, reach.Submarines.Length);
        Assert.Empty(reach.Targets);
    }

    [Fact]
    public void FcsAndSubmarinesWithTheirOwnValuesAreLeftToThem()
    {
        var own = Fleet(1, "OWN", 10, 20);
        var roles = Fleet(2, "ROL", 30, 40, 50);
        this.preferences[own.FcIdKey] = new() { TargetRankOverride = 100, StrategyOverride = FcStrategyPreset.ImmediateExpOnly, FarmingBuildOverride = "WSCC" };
        this.preferences[roles.FcIdKey] = new()
        {
            Submarines = { [1] = new() { Assignment = SubmarineAssignment.Farming, CollectionDelayMinutes = 60 }, [2] = new() { Assignment = SubmarineAssignment.Paused, CollectionDelayMinutes = 0 } },
        };

        var reach = Reach(own, roles);

        Assert.Equal([50], reach.Following);
        Assert.Equal(2, reach.FixedRoles);
        Assert.Equal([new OwnSetting(own.FcIdKey, "OWN", "100")], reach.Targets);
        Assert.Equal([new OwnSetting(own.FcIdKey, "OWN", "Now")], reach.Strategies);
        Assert.Equal([new OwnSetting(own.FcIdKey, "OWN", "WSCC")], reach.Builds);
        Assert.Equal([new OwnSetting(roles.FcIdKey, "ROL", "at once, 1h")], reach.Delays);
    }

    [Fact]
    public void HiddenFcsDoNotCount()
    {
        var hidden = Fleet(1, "HID", 10);
        this.preferences[hidden.FcIdKey] = new() { Hidden = true, TargetRankOverride = 100 };

        var reach = Reach(hidden, Fleet(2, "BBB", 20));

        Assert.Equal([20], reach.Following);
        Assert.Single(reach.Submarines);
        Assert.Empty(reach.Targets);
    }

    [Fact]
    public void ANewTargetSaysWhichSubmarinesChangeTheirRole()
    {
        var reach = Reach(Fleet(1, "AAA", 60, 89, 90, 99), Fleet(2, "BBB", 100));

        Assert.Null(reach.Moved(90, 90));
        Assert.Null(reach.Moved(90, 89 + 1));
        Assert.Equal("2 submarines that farm now would go back to leveling.", reach.Moved(90, 100));
        Assert.Equal("1 submarine that farms now would go back to leveling.", reach.Moved(90, 95));
        Assert.Equal("1 submarine that is still leveling would start farming.", reach.Moved(90, 70));
        Assert.Equal("2 submarines that are still leveling would start farming.", reach.Moved(90, 1));
    }

    [Fact]
    public void TheMostCommonPlainBuildsAreOffered()
    {
        var fleet = Fleet(1, "AAA", 90, 95, 100, 20, 99) with { };
        string[] builds = ["WSCC", "SSUC", "WSCC", "YYYY", "SSUC"];
        fleet = fleet with { Submarines = [.. fleet.Submarines.Select((submarine, index) => submarine with { BuildParts = SubmarineParts.FromCode(builds[index]) }),
            fleet.Submarines[0] with { SubmarineId = 9, BuildParts = SubmarineParts.Set(2, true) }] };

        Assert.Equal([("SSUC", 2), ("WSCC", 2)], Reach(fleet).Fitted(90, 145));
        Assert.Equal([("YYYY", 1)], Reach(fleet).Fitted(1, 89));
    }

    [Fact]
    public void OwnValuesReadAsASentence()
    {
        OwnSetting Own(string tag) => new(tag, tag, "");

        Assert.Equal("AAA has its own target rank.", SettingsReach.Say([Own("AAA")], "target rank"));
        Assert.Equal("AAA and BBB have their own strategy.", SettingsReach.Say([Own("AAA"), Own("BBB")], "strategy"));
        Assert.Equal("AAA, BBB and 2 more have their own strategy.", SettingsReach.Say([Own("AAA"), Own("BBB"), Own("CCC"), Own("DDD")], "strategy"));
    }

    private SettingsReach Reach(params FcState[] fleets) => SettingsReach.Of(fleets, this.preferences, Strategies);

    private static FcState Fleet(byte id, string tag, params int[] ranks) => new([id], tag, "World", new HashSet<uint>(), new HashSet<uint>(),
        [.. ranks.Select((rank, index) => new SubmarineState([id], index + 1, $"Sub {index + 1}", rank, 0, 100, SubmarineParts.FromCode("SSSS"), DateTimeOffset.MinValue, [], true, []))]);
}
