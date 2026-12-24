using System.Globalization;
using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class SettingsTextTests
{
    private static readonly EtaSettings Standard = EtaSettings.CreateDefault();

    private static string[] Changes(Action<EtaSettings> edit, EtaSettings? from = null)
    {
        from ??= Standard;
        var to = from.DeepClone();
        edit(to);
        return [.. SettingsText.Changes(from, to).Select(change => change.ToString())];
    }

    [Fact]
    public void NothingChangedLeavesNothingToSave()
    {
        Assert.Empty(Changes(_ => { }));
        Assert.Empty(Changes(draft => { draft.TargetRank = 100; draft.TargetRank = 90; }));
    }

    [Fact]
    public void EverySettingOnThePageIsNamed()
    {
        Assert.Equal(["target rank 90 → 100"], Changes(draft => draft.TargetRank = 100));
        Assert.Equal(["submarine slots unlock first → no priority"], Changes(draft => draft.PrioritizeSubSlots = false));
        Assert.Equal(["longest voyage any length → 36h"], Changes(draft => draft.PracticalMaxVoyageHours = draft.DurationLimitHours = 36));
        Assert.Equal(["resend after 2h → at once"], Changes(draft => draft.CollectionDelayMinutes = 0));
        Assert.Equal(["unlock chance 33% → 50%"], Changes(draft => draft.UnlockSuccessProbability = .5));
        Assert.Equal(["builds SSSS, SSUS from 15, SSUW from 25 → SSSS"], Changes(draft => draft.BuildProfile = [new(1, 999, "SSSS")]));
        Assert.Equal(["simulation together → each on its own"], Changes(draft => draft.SimulationMode = SimulationMode.OptimisticPerSub));
        Assert.Equal(["unknown voyage forecast without its EXP → leave it out"], Changes(draft => draft.UnknownCurrentVoyagePolicy = UnknownCurrentVoyagePolicy.BlockSimulation));
        Assert.Equal(["time for each FC 20s → no limit"], Changes(draft => draft.CalculationTimeLimitSeconds = 0));
        Assert.Equal(["when time runs out keep the last complete forecast → show the part that is done"], Changes(draft => draft.TimeoutResultBehavior = TimeoutResultBehavior.ShowPartial));
        Assert.Equal(["voyage limit 500 → 900"], Changes(draft => draft.SimulationSafetyVoyageCapPerSubmarine = 900));
        Assert.Equal(["voyage details shown → hidden"], Changes(draft => draft.ShowRouteDiagnostics = false));
        Assert.Equal(["routes entered by hand 0 → 1"], Changes(draft => draft.ManualCurrentRouteOverrides["1"] = [10]));
    }

    [Fact]
    public void VoyagesThatUnlockHaveAChoiceOnlyWhileThereIsALimit()
    {
        var limited = Standard with { PracticalMaxVoyageHours = 24, DurationLimitHours = 24 };
        Assert.True(Standard.AllowLongerUnlockVoyages);
        Assert.False(SettingsText.UsesUnlockVoyages(Standard));
        Assert.True(SettingsText.UsesUnlockVoyages(limited));
        // An FC with a strategy of its own can still unlock something, and has no other place for this choice.
        Assert.True(SettingsText.UsesUnlockVoyages(limited with { EtaModel = EtaModel.ExactRouteSearch, RouteGoal = RouteGoal.FastestLevelingOnly }));

        Assert.Equal(["voyages that unlock may take longer → keep the limit"], Changes(draft => draft.AllowLongerUnlockVoyages = false, limited));
        Assert.Empty(Changes(draft => draft.AllowLongerUnlockVoyages = false));
    }

    [Fact]
    public void SettingsSavedByAnEarlierVersionLetVoyagesThatUnlockTakeLonger()
    {
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<EtaSettings>("""{"PracticalMaxVoyageHours":24}""")!.AllowLongerUnlockVoyages);
        Assert.False((Standard with { AllowLongerUnlockVoyages = false }).DeepClone().AllowLongerUnlockVoyages);
    }

    [Fact]
    public void ALimitFromAnEarlierVersionDoesNotChangeUnseen()
    {
        var old = Standard with { DurationLimitHours = 48 };

        Assert.Equal(["longest voyage of FCs on a custom strategy 48h → any length"], Changes(draft => draft.DurationLimitHours = 0, old));
        Assert.Equal(["longest voyage any length → 24h"], Changes(draft => draft.DurationLimitHours = draft.PracticalMaxVoyageHours = 24, old));
        Assert.Equal(["longest voyage of FCs on the recommended strategy 36h → any length"],
            Changes(draft => draft.PracticalMaxVoyageHours = 0, Standard with { EtaModel = EtaModel.ExactRouteSearch, PracticalMaxVoyageHours = 36 }));
    }

    [Theory]
    [InlineData("EXP per hour", "EXP per hour")]
    [InlineData("Forecast without its EXP", "forecast without its EXP")]
    [InlineData("Together", "together")]
    public void LabelsFitIntoASentence(string label, string text) => Assert.Equal(text, SettingsText.InSentence(label));

    [Fact]
    public void TheDatabaseIsNamedWithoutItsPath()
    {
        Assert.Equal(["database standard place → own file"], Changes(draft => draft.SubmarineTrackerDatabasePathOverride = @"D:\a.db"));
        var own = Standard with { SubmarineTrackerDatabasePathOverride = @"D:\a.db" };
        Assert.Equal(["database own file → another file"], Changes(draft => draft.SubmarineTrackerDatabasePathOverride = @"D:\b.db", own));
        Assert.Equal(["database own file → standard place"], Changes(draft => draft.SubmarineTrackerDatabasePathOverride = null, own));
        Assert.Empty(Changes(draft => draft.SubmarineTrackerDatabasePathOverride = " ", Standard));
    }

    [Fact]
    public void CustomOptionsCountOnlyWhileTheyAreShown()
    {
        Assert.Empty(Changes(draft => { draft.RouteGoal = RouteGoal.FastestLevelingOnly; draft.ExpMode = ExpMode.Guaranteed; draft.OptimizeExpPerHour = false; }));
        // Custom starts out as what Recommended does.
        Assert.Equal(["strategy recommended → custom"], Changes(draft => draft.EtaModel = EtaModel.ExactRouteSearch));
        Assert.Equal(["strategy recommended → custom", "unlock first leveling routes → nothing", "best route by EXP per hour → EXP per voyage", "EXP average → guaranteed"],
            Changes(draft =>
            {
                draft.EtaModel = EtaModel.ExactRouteSearch;
                draft.RouteGoal = RouteGoal.FastestLevelingOnly;
                draft.OptimizeExpPerHour = false;
                draft.ExpMode = ExpMode.Guaranteed;
            }));
    }

    [Theory]
    [InlineData(RouteGoal.FastestLevelingOnly, false)]
    [InlineData(RouteGoal.UnlockSubSlotsThenLevel, false)]
    [InlineData(RouteGoal.UnlockLevelingRoutesThenLevel, true)]
    [InlineData(RouteGoal.UnlockEverythingThenLevel, true)]
    public void SlotsHaveAChoiceOnlyWhenSomethingElseIsUnlockedToo(RouteGoal goal, bool shown)
    {
        Assert.Equal(shown, SettingsText.UsesSlots(Standard with { EtaModel = EtaModel.ExactRouteSearch, RouteGoal = goal }));
        Assert.True(SettingsText.UsesSlots(Standard with { RouteGoal = goal }));
    }

    [Fact]
    public void EveryEnumValueHasItsWords()
    {
        Assert.Equal(Enum.GetValues<RouteGoal>().Order(), SettingsText.Goals.Select(item => item.Goal).Order());
        Assert.Equal(Enum.GetValues<EtaModel>().Length, SettingsText.Models.Length);
        Assert.Equal(Enum.GetValues<TimeoutResultBehavior>().Length, SettingsText.Timeouts.Length);
        Assert.Equal(Enum.GetValues<SimulationMode>().Length, SettingsText.Simulations.Length);
        // A manual override never did more than a warning, so both read the same.
        Assert.Equal(SettingsText.UnknownVoyage(UnknownCurrentVoyagePolicy.WarnAndIgnore), SettingsText.UnknownVoyage(UnknownCurrentVoyagePolicy.ManualOverride));
        Assert.Empty(Changes(draft => draft.UnknownCurrentVoyagePolicy = UnknownCurrentVoyagePolicy.ManualOverride));
    }

    [Fact]
    public void OnlyChangesThatMoveAForecastCalculateOne()
    {
        static bool Needs(Action<EtaSettings> edit)
        {
            var to = Standard.DeepClone();
            edit(to);
            return SettingsText.NeedsForecast(Standard, to);
        }

        Assert.False(Needs(draft => draft.ShowRouteDiagnostics = false));
        Assert.False(Needs(draft => draft.TimeoutResultBehavior = TimeoutResultBehavior.ShowPartial));
        Assert.True(Needs(draft => draft.TargetRank = 91));
        Assert.True(Needs(draft => draft.SubmarineTrackerDatabasePathOverride = @"D:\a.db"));
        // Hidden under Recommended, but an FC with its own strategy uses it.
        Assert.True(Needs(draft => { draft.ExpMode = ExpMode.Guaranteed; draft.ShowRouteDiagnostics = false; }));
    }

    [Theory]
    [InlineData(EtaModel.PracticalLeveling, 0, 24)]
    [InlineData(EtaModel.ExactRouteSearch, 24, 0)]
    public void AnFcOnTheOtherStrategyIsCalculatedAgainForItsLimit(EtaModel model, int recommended, int custom)
    {
        // Saved by an older version: the general strategy has no limit, the one an FC chose for itself has 24 hours.
        var old = Standard with { EtaModel = model, PracticalMaxVoyageHours = recommended, DurationLimitHours = custom };
        Assert.True(SettingsText.NeedsForecast(old, old with { AllowLongerUnlockVoyages = false }));
        Assert.True(SettingsText.NeedsForecast(old, old with { PracticalMaxVoyageHours = 0, DurationLimitHours = 0 }));
        var both = old with { PracticalMaxVoyageHours = 24, DurationLimitHours = 24 };
        Assert.True(SettingsText.NeedsForecast(both, recommended == 0 ? both with { DurationLimitHours = 48 } : both with { PracticalMaxVoyageHours = 48 }));
        Assert.False(SettingsText.NeedsForecast(old, old.DeepClone()));
        Assert.False(SettingsText.NeedsForecast(Standard, Standard with { AllowLongerUnlockVoyages = false }));
    }

    [Fact]
    public void TheBarSaysLessUntilItFits()
    {
        var draft = Standard with { TargetRank = 100, CollectionDelayMinutes = 90, ShowRouteDiagnostics = false };

        Assert.Equal(["Unsaved: target rank 90 → 100, resend after 2h → 1h 30m, voyage details shown → hidden", "Unsaved: target rank, resend after and voyage details", "3 unsaved changes"],
            SettingsText.Summaries(SettingsText.Changes(Standard, draft)));
        Assert.Equal("1 unsaved change", SettingsText.Summaries(SettingsText.Changes(Standard, Standard with { TargetRank = 91 })).Last());
    }

    [Theory]
    [InlineData(.33, "about 3 visits to find a sector")]
    [InlineData(.4, "about 2.5 visits to find a sector")]
    [InlineData(.5, "about 2 visits to find a sector")]
    [InlineData(.66, "about 1.5 visits to find a sector")]
    [InlineData(.15, "about 7 visits to find a sector")]
    [InlineData(.97, "almost every visit finds the sector")]
    [InlineData(.01, "about 100 visits to find a sector")]
    [InlineData(1, "every visit finds the sector")]
    public void TheChanceIsSaidInVisits(double chance, string text)
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.Equal(text, SettingsText.Visits(chance));
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    [Fact]
    public void TheTimeLimitIsComparedWithTheLastCalculation()
    {
        var start = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        FcCalculationProgress Took(string id, double seconds, FcCalculationStatus status = FcCalculationStatus.Complete) => new(id, id, status, start, start.AddSeconds(seconds));

        Assert.Null(SettingsText.Timing([new("a", "A", FcCalculationStatus.Reused)], id => id));
        Assert.Equal(("The slowest FC, B, took 7s last time.", false), SettingsText.Timing([Took("a", 2), Took("b", 7.2), Took("c", .3)], id => id.ToUpperInvariant()));
        Assert.Equal(("The slowest FC, a, took less than a second last time.", false), SettingsText.Timing([Took("a", .4)], id => id));
        Assert.Equal(("a and c ran out of time in the last calculation.", true),
            SettingsText.Timing([Took("a", 20, FcCalculationStatus.TimedOut), Took("b", 7), Took("c", 20, FcCalculationStatus.TimedOut)], id => id));
    }
}
