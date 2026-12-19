using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class FarmingBuildCodeTests
{
    [Theory]
    [InlineData("  sSuW ", "SSUW", 3, 4, 5, 10)]
    [InlineData("W+SCC", "W+SCC", 31, 4, 13, 14)]
    [InlineData("WSCC+", "WSCC+", 11, 4, 13, 34)]
    [InlineData("sY+u+C", "SY+U+C", 3, 40, 25, 14)]
    [InlineData("W+S+C+C+", "WSCC++", 31, 24, 33, 34)]
    [InlineData("  wscc++  ", "WSCC++", 31, 24, 33, 34)]
    [InlineData("YYYY++", "YYYY++", 39, 40, 37, 38)]
    public void ParsesEachPhysicalSlotAndRoundTripsTheDisplayCode(
        string input, string expected, int hull, int stern, int bow, int bridge)
    {
        Assert.True(SubmarineParts.TryParseFarmingBuild(input, out var parts));
        Assert.Equal(new[] { hull, stern, bow, bridge }, SubmarineParts.Slots(parts));
        Assert.Equal(expected, CurrentBuildCodeFormatter.Format(SubmarineParts.Format(parts)));
        Assert.True(SubmarineParts.TryParseFarmingBuild(expected, out var roundTrip));
        Assert.Equal(parts, roundTrip);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("WSC")]
    [InlineData("WSC++")]
    [InlineData("WSCCC")]
    [InlineData("WSXC")]
    [InlineData("W1CC")]
    [InlineData("W SCC")]
    [InlineData("+WSCC")]
    [InlineData("WS++CC")]
    [InlineData("W+SCC++")]
    [InlineData("WSCC+++")]
    [InlineData("W+S+C+C++")]
    [InlineData("WSCC!")]
    public void InvalidOverrideCannotSilentlySubstituteSharkParts(string? input)
    {
        Assert.False(SubmarineParts.TryParseFarmingBuild(input, out var parts));
        Assert.Equal(SubmarineBuildParts.Empty, parts);
    }

    [Fact]
    public void ModifiedPartsStayExclusiveToFarmingOverrides()
    {
        Assert.False(SubmarineParts.IsProfileCode("WSCC++"));
        Assert.False(SubmarineParts.IsProfileCode("W+SCC"));
        Assert.Equal(SubmarineParts.FromCode("SSCC"), SubmarineParts.FromCode("XSCC"));
    }
}
