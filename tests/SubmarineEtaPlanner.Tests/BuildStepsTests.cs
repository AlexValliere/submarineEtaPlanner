using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class BuildStepsTests
{
    private const int Maximum = 145;

    [Fact]
    public void ReadingGivesTheBuildThatIsUsedAtEveryRank()
    {
        // A gap, an overlap the earlier range wins, a reversed range and two neighbours with the same build.
        List<BuildProfileStep> profile = [new(1, 10, "SSSS"), new(20, 40, "SSUS"), new(30, 60, "SSUW"), new(90, 70, "YYYY"), new(61, 80, "ssuw"), new(100, 999, "WSCC")];

        var steps = BuildSteps.Read(profile);

        for (var rank = 1; rank <= 999; rank++)
            Assert.Equal(BuildResolver.ProfileCode(rank, profile).ToUpperInvariant(), steps.Last(step => step.From <= rank).Code);
        Assert.Equal(1, steps[0].From);
        Assert.True(steps.Zip(steps.Skip(1)).All(pair => pair.First.From < pair.Second.From && pair.First.Code != pair.Second.Code));
    }

    [Fact]
    public void WritingKeepsEveryRankCoveredOnce()
    {
        var written = BuildSteps.Write([new(1, "SSSS"), new(15, "SSUS"), new(20, "SSUS"), new(90, "WSCC")]);

        Assert.Equal([new(1, 14, "SSSS"), new(15, 89, "SSUS"), new(90, 999, "WSCC")], written);
        Assert.Equal(written, BuildSteps.Write(BuildSteps.Read(written)));
        Assert.Equal(EtaSettings.CreateDefault().BuildProfile, BuildSteps.Write(BuildSteps.Read(EtaSettings.CreateDefault().BuildProfile)));
    }

    [Fact]
    public void AnUnusualProfileThatWorksTheSameIsNotAChange()
    {
        List<BuildProfileStep> split = [new(1, 7, "SSSS"), new(8, 14, "ssss"), new(15, 24, "SSUS"), new(25, 999, "SSUW")];

        Assert.True(BuildSteps.Same(split, EtaSettings.CreateDefault().BuildProfile));
        Assert.False(BuildSteps.Same([new(1, 999, "SSSS")], EtaSettings.CreateDefault().BuildProfile));
    }

    [Fact]
    public void AChangeCannotPassItsNeighbours()
    {
        List<BuildStep> steps = [new(1, "SSSS"), new(15, "SSUS"), new(25, "SSUW")];

        BuildSteps.Move(steps, 1, 40, Maximum);
        Assert.Equal(24, steps[1].From);
        BuildSteps.Move(steps, 1, -3, Maximum);
        Assert.Equal(2, steps[1].From);
        BuildSteps.Move(steps, 2, 500, Maximum);
        Assert.Equal(Maximum, steps[2].From);
        BuildSteps.Move(steps, 0, 9, Maximum);
        Assert.Equal(1, steps[0].From);
    }

    [Fact]
    public void AddingStartsAtTheTargetRankAndElseHalvesTheWidestRange()
    {
        List<BuildStep> steps = [new(1, "SSSS"), new(15, "SSUS"), new(25, "SSUW")];

        Assert.Equal(3, BuildSteps.Add(steps, 90, Maximum));
        Assert.Equal(new(90, "SSUW"), steps[3]);
        Assert.Equal(3, BuildSteps.Add(steps, 90, Maximum));
        Assert.Equal(new(57, "SSUW"), steps[3]);
        Assert.Equal([1, 15, 25, 57, 90], steps.Select(step => step.From));

        // A target at the start of the line has a build already.
        List<BuildStep> single = [new(1, "SSSS")];
        Assert.Equal(1, BuildSteps.Add(single, 1, Maximum));
        Assert.Equal(73, single[1].From);
    }

    [Fact]
    public void AddingStopsWhenEveryRankHasAChange()
    {
        List<BuildStep> steps = [new(1, "SSSS")];
        for (var added = 1; added < 5; added++) Assert.NotNull(BuildSteps.Add(steps, 3, 5));

        Assert.Null(BuildSteps.Add(steps, 3, 5));
        Assert.Equal([1, 2, 3, 4, 5], steps.Select(step => step.From));
    }

    [Fact]
    public void RemovingTheFirstBuildLetsTheNextOneStart()
    {
        List<BuildStep> steps = [new(1, "SSSS"), new(15, "SSUS")];
        BuildSteps.Remove(steps, 0);

        Assert.Equal([new BuildStep(1, "SSUS")], steps);
    }

    [Theory]
    [InlineData("SSUW", new[] { 3, 4, 5, 10 })]
    [InlineData("SXUW", new[] { 3, 0, 5, 10 })]
    [InlineData("SS", new[] { 3, 4, 0, 0 })]
    [InlineData("?", new[] { 0, 0, 0, 0 })]
    public void ALetterThatNamesNoPartStaysVisible(string code, int[] slots) => Assert.Equal(slots, BuildSteps.Slots(code));

    [Theory]
    [InlineData("SSUW", 3, 3, "SSUC")]
    [InlineData("SXUW", 1, 2, "SWUW")]
    [InlineData("?", 0, 4, "YSSS")]
    public void PickingAPartAlwaysGivesAValidBuild(string code, int place, int type, string expected)
    {
        Assert.Equal(expected, BuildSteps.With(code, place, type));
        Assert.True(SubmarineParts.IsProfileCode(BuildSteps.With(code, place, type)));
    }

    [Fact]
    public void ABrokenCodeSurvivesUntilItIsFixed()
        => Assert.Equal([new(1, 14, "SSSS"), new(15, 999, "W+SCC")], BuildSteps.Write(BuildSteps.Read([new(1, 14, "SSSS"), new(15, 999, "w+scc ")])));

    [Fact]
    public void TheDefaultProfileReadsAsOneSentence()
        => Assert.Equal("SSSS, SSUS from 15, SSUW from 25", BuildSteps.Describe(BuildSteps.Read(EtaSettings.CreateDefault().BuildProfile)));
}
