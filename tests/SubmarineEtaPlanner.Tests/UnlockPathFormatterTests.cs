using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class UnlockPathFormatterTests
{
    [Fact]
    public void SiblingsRepeatTheDepartureAndOnlyDirectDescendantsExtendAChain()
    {
        var all = MapFive();

        Assert.Equal("L → N", UnlockPathFormatter.Format(all[108], all));
        Assert.Equal("L → N, L → Q", UnlockPathFormatter.Format(all[111], all));
        Assert.Equal("L → N, L → Q → T", UnlockPathFormatter.Format(all[114], all));
    }

    [Theory]
    [InlineData(UnlockDestinationState.Explored)]
    [InlineData(UnlockDestinationState.Unlocked)]
    public void CompletedSiblingAtStartOfPathIsNotTheDeparture(UnlockDestinationState state)
    {
        var all = MapFive();
        all[108] = all[108] with { State = state, RemainingUnlockPath = [] };
        all[111] = all[111] with { State = UnlockDestinationState.Discoverable, RemainingUnlockPath = [108, 111] };

        Assert.Equal("L → Q", UnlockPathFormatter.Format(all[111], all));
        Assert.Empty(UnlockPathFormatter.Format(all[108], all));
    }

    [Fact]
    public void CrossMapChainsQualifyAllSectorCodes()
    {
        var all = MapFive();
        var next = Sector(116, "A", UnlockDestinationState.Locked, 114, [106, 108, 111, 114, 116], map: 6);

        Assert.Equal("Map 5:L → Map 5:N, Map 5:L → Map 5:Q → Map 5:T → Map 6:A",
            UnlockPathFormatter.Format(next, all));
    }

    [Fact]
    public void MissingMetadataUsesSectorIdAndMissingRulesDoNotInventConnections()
    {
        var all = MapFive();
        all.Remove(106);
        Assert.Equal("106 → N, 106 → Q", UnlockPathFormatter.Format(all[111], all));

        var unknownSource = all[111] with { IncomingRule = null };
        Assert.Equal("106 → N, Q", UnlockPathFormatter.Format(unknownSource, all));
    }

    private static Dictionary<uint, UnlockMapDestinationPresentation> MapFive() => new()
    {
        [106] = Sector(106, "L", UnlockDestinationState.Unlocked, 104, []),
        [108] = Sector(108, "N", UnlockDestinationState.Discoverable, 106, [106, 108]),
        [111] = Sector(111, "Q", UnlockDestinationState.Locked, 106, [106, 108, 111]),
        [114] = Sector(114, "T", UnlockDestinationState.Locked, 111, [106, 108, 111, 114]),
    };

    private static UnlockMapDestinationPresentation Sector(
        uint id, string code, UnlockDestinationState state, uint source, uint[] path, uint map = 5)
        => new(new(id, code, code, map, $"Map {map}", 1), state, new(source, id, 1, 1), path, []);
}
