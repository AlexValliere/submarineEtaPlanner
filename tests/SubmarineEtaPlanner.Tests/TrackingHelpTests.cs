using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class TrackingHelpTests
{
    private static FcState Fc(byte key, ulong? id) => new([key], $"FC{key}", "Cactuar", new HashSet<uint>(), new HashSet<uint>(), []) { GameFreeCompanyId = id };

    [Theory]
    [InlineData(false, false, "Install Submarine Tracker", false)]
    [InlineData(true, false, "Turn on Submarine Tracker", false)]
    [InlineData(true, true, "Submarine Tracker is on", true)]
    public void TheFirstStepIsSubmarineTrackerItself(bool installed, bool on, string text, bool done)
    {
        var steps = TrackingHelp.Steps(installed, on, null);
        Assert.Equal(new TrackingStep(text, done), steps[0]);
        Assert.Equal([done, false, false], steps.Select(step => step.Done));
        Assert.Contains("Submersible Management", steps[2].Text);
    }

    [Fact]
    public void PlayingInAnFcThatIsNotTrackedTicksOffTheLogin()
    {
        var steps = TrackingHelp.Steps(true, true, "PEAK - Ultros");
        Assert.Equal(new TrackingStep("You are playing in PEAK - Ultros", true), steps[1]);
        Assert.False(steps[2].Done);
    }

    [Fact]
    public void OnlyFcsWithoutSubmarinesInTheTrackerAreMissing()
    {
        var tracked = PartCompany.ForGameFc(7, "SEEN", "Cactuar");
        var unread = PartCompany.ForGameFc(8, "SAME", "Cactuar");
        var missing = PartCompany.ForGameFc(9, "PEAK", "Ultros");
        PartCompany[] known = [tracked, unread, missing, new("0A", null, "Only an idea", "Ultros", 4)];
        // One FC is matched by its game ID, the other by the tracker's own key.
        FcState[] fleets = [Fc(1, 7), new(Convert.FromHexString(unread.FcIdKey), "SAME", "Cactuar", new HashSet<uint>(), new HashSet<uint>(), [])];

        Assert.Equal([missing], TrackingHelp.Untracked(known, known, fleets));
        Assert.Equal([tracked, unread, missing], TrackingHelp.Untracked(known, known, []));
    }

    // The planner keeps an FC that was deleted in SubmarineTracker. Without a character in it, nothing is missing.
    [Fact]
    public void AnFcThatWasLeftIsNotMissing()
    {
        var left = PartCompany.ForGameFc(8, "GONE", "Ultros") with { FromTracker = true, LastTrackedCount = 4 };
        var joined = PartCompany.ForGameFc(9, "Better label", "Ultros");
        Assert.Equal([joined], TrackingHelp.Untracked([left, joined], [PartCompany.ForGameFc(9, "FC of Mira Saltmere", "Ultros")], []));
        Assert.Empty(TrackingHelp.Untracked([left, joined], [], []));
    }

    [Fact]
    public void OnlyAReadSaysWhatSubmarineTrackerHas()
    {
        EtaPlannerSnapshot Snapshot(CalculationStatus status, params FcState[] fleets) => new(DateTimeOffset.UnixEpoch, fleets, [], [], status, null);
        Assert.False(TrackingHelp.WasRead(null));
        Assert.False(TrackingHelp.WasRead(Snapshot(CalculationStatus.Failed)));
        Assert.True(TrackingHelp.WasRead(Snapshot(CalculationStatus.Failed, Fc(1, 7))));
        Assert.True(TrackingHelp.WasRead(Snapshot(CalculationStatus.Complete)));
    }

    [Fact]
    public void SubmarinesFromAnEarlierSessionAreRemembered()
    {
        var idea = PartCompany.ForGameFc(7, "IDEA", "Ultros");
        PartWatchlist List(PartCompany company) => new() { Companies = [company] };
        Assert.False(TrackingHelp.HadSubmarines(new()));
        Assert.False(TrackingHelp.HadSubmarines(List(idea)));
        Assert.False(TrackingHelp.HadSubmarines(List(idea with { FromTracker = true })));
        Assert.True(TrackingHelp.HadSubmarines(List(idea with { FromTracker = true, LastTrackedCount = 1, Watching = false })));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "Submarine Tracker has no submarines yet for FC1 - Ultros, where you have a character.")]
    [InlineData(2, "Submarine Tracker has no submarines yet for FC1 - Ultros and FC2 - Ultros, where you have characters.")]
    [InlineData(3, "Submarine Tracker has no submarines yet for FC1 - Ultros, FC2 - Ultros and FC3 - Ultros, where you have characters.")]
    [InlineData(5, "Submarine Tracker has no submarines yet for FC1 - Ultros, FC2 - Ultros, FC3 - Ultros and 2 more, where you have characters.")]
    public void MissingFcsAreNamedAsFarAsThereIsRoom(int count, string? note)
        => Assert.Equal(note, TrackingHelp.UntrackedNote(Enumerable.Range(1, count).Select(id => PartCompany.ForGameFc((ulong)id, $"FC{id}", "Ultros")).ToArray()));
}
