using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.TrackerData;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

/// <summary>FCs with fewer submarines than planned, and voyages that take longer than the limit to unlock something.</summary>
public sealed class NewSubmarineTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    /// <summary>The second slot opens on the first visit to sector 2, the third on the first visit to sector 3.</summary>
    private static readonly UnlockRule[] Slots =
    [
        new(1, 2, 1, 1, UnlocksSubSlot: true, IsMainProgression: true),
        new(2, 3, 1, 1, UnlocksSubSlot: true, IsMainProgression: true),
    ];

    private static EtaSettings Settings(Action<EtaSettings>? edit = null)
    {
        var settings = EtaSettings.CreateDefault() with { TargetRank = 5, UnlockSuccessProbability = 1, CollectionDelayMinutes = 0 };
        edit?.Invoke(settings);
        return settings;
    }

    private static SubmarineState Sub(long id, int rank = 1)
        => new([1, 2, 3], id, $"Tern {id}", rank, 0, 100, SubmarineBuildParts.Empty, DateTimeOffset.MinValue, [], false, []);

    private static FcState Fc(uint[] explored, params SubmarineState[] submarines)
        => new([1, 2, 3], "TERN", "World", explored.Append(99u).ToHashSet(), explored.Append(99u).ToHashSet(), submarines);

    private static EtaResult Simulate(FcState fc, int newSubmarines, EtaSettings? settings = null, Catalog? catalog = null)
    {
        catalog ??= new Catalog(Slots);
        settings ??= Settings();
        var graph = new RouteUnlockGraph(catalog);
        return new EtaSimulator(new BuildResolver(catalog), graph, new RouteSelector(catalog, graph), catalog).Simulate(
            fc, settings, EtaSimulationScope.CreateDefault(fc, settings.TargetRank) with { NewSubmarines = newSubmarines }, Now, null, CancellationToken.None);
    }

    [Fact]
    public void ANewSubmarineIsBuiltOnTheVisitThatOpensItsSlotAndTheDateWaitsForIt()
    {
        var alone = Simulate(Fc([1], Sub(1)), 0);
        var result = Simulate(Fc([1], Sub(1)), 1);

        // One voyage finds sector 2, the next one visits it. Four voyages of an hour reach rank 5.
        Assert.Equal(Now.AddHours(4), alone.FcCompletionAtUtc);
        Assert.Empty(alone.NewSubmarines);
        Assert.Equal(new NewSubmarineForecast(2, Now.AddHours(2), Now.AddHours(6), 4), Assert.Single(result.NewSubmarines));
        Assert.Equal(Now.AddHours(6), result.FcCompletionAtUtc);
        Assert.Equal(Now.AddHours(6), result.CompletionForecast!.P50AtUtc);
        Assert.Equal((CalculationStatus.Complete, 8, 0), (result.Status, result.VoyageCount, result.NewSubmarinesWithoutSlot));
        // The submarine in the workshop is not one of the FC's own, so nothing else can take it for one.
        Assert.Equal((1L, Now.AddHours(4)), (Assert.Single(result.PerSubResults).SubmarineId, result.PerSubResults[0].EtaAtUtc));
    }

    [Fact]
    public void ASlotThatIsAlreadyOpenIsUsedAtOnce()
    {
        var result = Simulate(Fc([1, 2], Sub(1, 4)), 1);
        Assert.Equal(new NewSubmarineForecast(2, Now, Now.AddHours(4), 4), Assert.Single(result.NewSubmarines));
        Assert.Equal(Now.AddHours(4), result.FcCompletionAtUtc);
        Assert.Equal(Now.AddHours(1), Assert.Single(result.PerSubResults).EtaAtUtc);

        // Nobody has to come back first.
        var away = Sub(1) with { CurrentRoute = [99], CurrentVoyageKnown = true, ReturnAtUtc = Now.AddHours(40) };
        Assert.Equal(Now, Assert.Single(Simulate(Fc([1, 2], away), 1).NewSubmarines).BuiltAtUtc);
    }

    [Fact]
    public void SeveralAreBuiltInTheOrderTheirSlotsOpen()
    {
        var result = Simulate(Fc([1], Sub(1)), 2);
        Assert.Equal([2, 3], result.NewSubmarines.Select(item => item.Number));
        Assert.Equal(Now.AddHours(2), result.NewSubmarines[0].BuiltAtUtc);
        Assert.True(result.NewSubmarines[1].BuiltAtUtc > Now.AddHours(2));
        Assert.Equal(result.NewSubmarines.Max(item => item.ReadyAtUtc), result.FcCompletionAtUtc);
        Assert.Equal(2, Simulate(Fc([1, 2, 3], Sub(1)), 2).NewSubmarines.Count(item => item.BuiltAtUtc == Now));
    }

    [Fact]
    public void AnFcNeverGetsMoreThanItsSlotsOrThanPlanned()
    {
        // Rank 4 is there after one voyage, before any slot opens.
        var early = Simulate(Fc([1], Sub(1, 4)), 1);
        Assert.Empty(early.NewSubmarines);
        Assert.Equal((1, CalculationStatus.Complete, Now.AddHours(1)), (early.NewSubmarinesWithoutSlot, early.Status, early.FcCompletionAtUtc));

        Assert.Single(Simulate(Fc([1, 2, 3], Sub(1)), 1).NewSubmarines);
        var full = Fc([1, 2, 3], [.. Enumerable.Range(1, 4).Select(id => Sub(id))]);
        var asked = Simulate(full, 3);
        Assert.Empty(asked.NewSubmarines);
        Assert.Equal(0, asked.NewSubmarinesWithoutSlot);
        Assert.Equal(Simulate(full, 0).FcCompletionAtUtc, asked.FcCompletionAtUtc);
    }

    [Fact]
    public void AnFcThatOnlyFarmsHasNoDateToAddThemTo()
    {
        var result = Simulate(Fc([1, 2], Sub(1, 50)), 1);
        Assert.Empty(result.NewSubmarines);
        Assert.Equal(0, result.NewSubmarinesWithoutSlot);
    }

    [Fact]
    public void EachOnItsOwnStartsWhenTheFirstOfTheOthersOpensTheSlot()
    {
        var settings = Settings(edit => edit.SimulationMode = SimulationMode.OptimisticPerSub);
        var result = Simulate(Fc([1], Sub(1), Sub(2)), 1, settings);
        // Both open the third slot on their third voyage. The second slot is in use, visit recorded or not.
        var item = Assert.Single(result.NewSubmarines);
        Assert.Equal((3, Now.AddHours(3), Now.AddHours(7)), (item.Number, item.BuiltAtUtc, item.ReadyAtUtc));
        Assert.Equal(Now.AddHours(7), result.FcCompletionAtUtc);
        Assert.Equal([1L, 2L], result.PerSubResults.Select(sub => sub.SubmarineId).Order());

        var away = Sub(2) with { CurrentRoute = [99], CurrentVoyageKnown = true, ReturnAtUtc = Now.AddHours(40) };
        Assert.Equal(Now.AddHours(3), Assert.Single(Simulate(Fc([1], Sub(1), away), 1, settings).NewSubmarines).BuiltAtUtc);

        var open = Simulate(Fc([1, 2], Sub(1, 4)), 1, settings);
        Assert.Equal((1, 0, Now.AddHours(4)), (open.NewSubmarines.Count, open.NewSubmarinesWithoutSlot, open.FcCompletionAtUtc));
        // What the others found until then is open to the new one: it never goes to these sectors again.
        Assert.DoesNotContain(result.PlannedRoutes, plan => plan.SubmarineId < 0 && plan.Route.Any(point => point is 1 or 2 or 3));
        // One that starts today knows nothing of what they find later.
        Assert.Contains(Simulate(Fc([1, 2], Sub(1)), 1, settings).PlannedRoutes, plan => plan.SubmarineId < 0 && plan.Route.Contains(2u));
    }

    [Fact]
    public void ANewSubmarineThatDoesNotGetThereLeavesTheForecastIncomplete()
    {
        // Enough voyages for the last rank, not for all of them.
        var settings = Settings(edit => edit.SimulationSafetyVoyageCapPerSubmarine = 2);
        var result = Simulate(Fc([1, 2], Sub(1, 4)), 1, settings);
        Assert.True(Assert.Single(result.PerSubResults).IsComplete);
        var item = Assert.Single(result.NewSubmarines);
        Assert.Null(item.ReadyAtUtc);
        Assert.NotNull(item.IncompleteReason);
        Assert.Equal(CalculationStatus.Partial, result.Status);
        Assert.Null(result.CompletionForecast);
    }

    [Fact]
    public void DatesComeFromTheUsualCourseWhenUnlocksDependOnLuck()
    {
        // With one chance in four the slot sometimes opens too late, so the runs differ in who is there and when.
        var result = Simulate(Fc([1], Sub(1)), 1, Settings(edit => edit.UnlockSuccessProbability = .25));
        var item = Assert.Single(result.NewSubmarines);
        Assert.Equal((Now.AddHours(3), Now.AddHours(7)), (item.BuiltAtUtc, item.ReadyAtUtc));
        Assert.Equal((Now.AddHours(6), Now.AddHours(7)), (result.CompletionForecast!.P10AtUtc, result.FcCompletionAtUtc));
    }

    [Fact]
    public void WhatTheForecastFindsReachesThePage()
    {
        var fc = Fc([1], Sub(1));
        var shown = FleetPresentationBuilder.Create(fc, Simulate(fc, 3), Settings(), new Catalog(Slots), Now);
        Assert.Equal((2, 1), (shown.NewSubmarines.Count, shown.NewSubmarinesWithoutSlot));
    }

    /// <summary>One submarine that is there after four hours, with the new ones of a single run.</summary>
    private static EtaResult Run(int hours, params NewSubmarineForecast[] built) => new([1, 2, 3], "TERN", Now, 5, SimulationMode.Fleet,
        [new(1, "Tern 1", 1, 5, Now.AddHours(4), TimeSpan.FromHours(4), 4, "SSSS", [], [], [], [], CalculationStatus.Complete, null) { IncludedInLevelingTarget = true }],
        Now.AddHours(hours), 4 + built.Sum(item => item.VoyageCount), [], [], [], CalculationStatus.Complete, null) { NewSubmarines = built };

    private static EtaResult Aggregate(int newSubmarines, params EtaResult[] runs)
    {
        var catalog = new Catalog(Slots);
        var graph = new RouteUnlockGraph(catalog);
        return new EtaSimulator(new BuildResolver(catalog), graph, new RouteSelector(catalog, graph), catalog)
            .AggregateProbabilityTrials(Fc([1], Sub(1)), Settings(), Now, runs, stoppedByDeadline: false, newSubmarines);
    }

    [Fact]
    public void ASubmarineThatDoesNotCountCannotTakeTheDateAway()
    {
        // In one run of four the slot opens, and the new submarine stops at the voyage limit.
        var stopped = Run(90, new NewSubmarineForecast(2, Now.AddHours(3), null, 500) { IncompleteReason = "Stopped." }) with
        {
            Status = CalculationStatus.Partial, IncompleteReason = "Stopped.", Warnings = ["Stopped.", "Another one."],
        };
        var result = Aggregate(1, [.. Enumerable.Range(0, 80).Select(run => run % 4 == 0 ? stopped : Run(4))]);
        Assert.Equal((CalculationStatus.Complete, Now.AddHours(4), 1), (result.Status, result.FcCompletionAtUtc, result.NewSubmarinesWithoutSlot));
        Assert.Equal(80, result.Coverage!.Completed);
        Assert.DoesNotContain("Stopped.", result.Warnings);

        // One of its own that does not get there still counts, and so does a new one that is shown.
        var own = stopped with { PerSubResults = [stopped.PerSubResults[0] with { Status = CalculationStatus.Partial, IncompleteReason = "Stopped." }] };
        var unfinished = Aggregate(1, [.. Enumerable.Range(0, 80).Select(run => run % 4 == 0 ? own : Run(4))]);
        Assert.Equal((CalculationStatus.Partial, 60), (unfinished.Status, unfinished.Coverage!.Completed));
        var second = stopped with { NewSubmarines = [stopped.NewSubmarines[0], stopped.NewSubmarines[0] with { Number = 3 }] };
        var whole = Run(10, new NewSubmarineForecast(2, Now.AddHours(2), Now.AddHours(10), 4));
        var some = Aggregate(2, [.. Enumerable.Range(0, 80).Select(run => run % 4 == 0 ? second : whole)]);
        Assert.Equal((CalculationStatus.Partial, 60), (some.Status, some.Coverage!.Completed));
        // Only the lucky runs would give a date that is too early.
        Assert.Null(Assert.Single(some.NewSubmarines).ReadyAtUtc);

        // A run that ran out of time stays unfinished, whoever was the reason.
        var late = Aggregate(1, [.. Enumerable.Range(0, 80).Select(run => run % 4 == 0 ? stopped with { TimedOut = true } : Run(4))]);
        Assert.Equal((CalculationStatus.Partial, 60), (late.Status, late.Coverage!.Completed));
    }

    [Theory]
    [InlineData(80, false, true)]
    [InlineData(80, true, false)]
    [InlineData(20, false, false)]
    public void ANewSubmarineHasNoDateWhenTheOthersHaveNone(int runs, bool timedOut, bool dated)
    {
        var whole = Run(10, new NewSubmarineForecast(2, Now.AddHours(2), Now.AddHours(10), 4));
        var cut = Run(3) with { Status = CalculationStatus.Partial, IncompleteReason = "Out of time.", TimedOut = true };
        var result = Aggregate(1, [.. Enumerable.Repeat(whole, runs), .. timedOut ? [cut] : Array.Empty<EtaResult>()]);
        Assert.Equal(dated, Assert.Single(result.NewSubmarines).ReadyAtUtc is not null);
        Assert.Equal(dated, result.CompletionForecast is not null);
    }

    [Fact]
    public void AFreeSlotIsAskedAgainOnEveryRefresh()
    {
        // The only submarine is away for 40 hours. The new one could be built today, and is not.
        var fc = Fc([1, 2], Sub(1) with { CurrentRoute = [99], CurrentVoyageKnown = true, ReturnAtUtc = Now.AddHours(40) });
        var catalog = new Catalog(Slots);
        var graph = new RouteUnlockGraph(catalog);
        var service = new EtaPlannerService(new Reader(fc), new EtaSimulator(new BuildResolver(catalog), graph, new RouteSelector(catalog, graph), catalog));
        var request = PlannerCalculationRequest.FromGlobalSettings(Settings()) with { PlannedFleetSizeOfNewFcs = 2 };
        var first = service.Calculate(request, Now, CancellationToken.None);
        var later = service.Calculate(request, Now.AddHours(39), CancellationToken.None, previousSnapshot: first, refreshMode: ForecastRefreshMode.Incremental);
        Assert.Equal(Now, Assert.Single(Assert.Single(first.Results).NewSubmarines).BuiltAtUtc);
        Assert.Equal(Now.AddHours(39), Assert.Single(Assert.Single(later.Results).NewSubmarines).BuiltAtUtc);

    }

    [Fact]
    public void AForecastHoldsUntilTheSlotShouldHaveOpened()
    {
        // Tern 2 no longer levels, and opens the third slot with the voyage it is on. Nobody collects it for a while.
        var fc = Fc([1, 2], Sub(1, 4) with { CurrentRoute = [99], CurrentVoyageKnown = true, ReturnAtUtc = Now.AddHours(40) },
            Sub(2, 50) with { CurrentRoute = [3], CurrentVoyageKnown = true, ReturnAtUtc = Now.AddHours(5) });
        var catalog = new Catalog(Slots);
        var graph = new RouteUnlockGraph(catalog);
        var service = new EtaPlannerService(new Reader(fc), new EtaSimulator(new BuildResolver(catalog), graph, new RouteSelector(catalog, graph), catalog));
        var request = PlannerCalculationRequest.FromGlobalSettings(Settings()) with { PlannedFleetSizeOfNewFcs = 3 };
        var first = service.Calculate(request, Now, CancellationToken.None);
        Assert.Equal(Now.AddHours(5), Assert.Single(Assert.Single(first.Results).NewSubmarines).BuiltAtUtc);

        EtaPlannerSnapshot Later(int hours) => service.Calculate(request, Now.AddHours(hours), CancellationToken.None,
            previousSnapshot: first, refreshMode: ForecastRefreshMode.Incremental);
        Assert.Equal(FcCalculationStatus.Reused, Assert.Single(Later(4).FcProgress).Status);
        Assert.Equal(Now.AddHours(39), Assert.Single(Assert.Single(Later(39).Results).NewSubmarines).BuiltAtUtc);
    }

    [Fact]
    public void NoDateIsLaterThanTheOneOfTheFc()
    {
        // Where the slot does not open, the submarine the FC has takes much longer. Those runs do not make the date of the FC.
        var slow = Run(30) with { PerSubResults = [Run(30).PerSubResults[0] with { EtaAtUtc = Now.AddHours(30) }] };
        var built = Run(10, new NewSubmarineForecast(2, Now.AddHours(2), Now.AddHours(10), 4));
        var result = Aggregate(1, [.. Enumerable.Range(0, 80).Select(run => run % 2 == 0 ? slow : built)]);
        Assert.Equal((CalculationStatus.Complete, Now.AddHours(10)), (result.Status, result.FcCompletionAtUtc));
        Assert.Equal(Now.AddHours(4), Assert.Single(result.PerSubResults).EtaAtUtc);
        Assert.Equal(80, Assert.Single(result.PerSubResults).EtaForecast!.SampleCount);
    }

    private sealed class Reader(FcState fc) : ISubmarineTrackerStateReader
    {
        public SubmarineTrackerDataFingerprint GetDataFingerprint(EtaSettings settings) => SubmarineTrackerDataFingerprint.Capture("test.db");

        public IReadOnlyList<FcState> Read(EtaSettings settings, ICollection<string> warnings, IReadOnlySet<string>? hiddenFreeCompanyIds = null,
            CancellationToken cancellationToken = default) => [fc];
    }

    [Fact]
    public void TheDateOfTheFcIsNeverBeforeTheOneOfANewSubmarineThatIsShown()
    {
        // In three of five runs the slot opens. The others finish sooner, and must not pull the date of the FC forward.
        var second = new NewSubmarineForecast(2, Now.AddHours(2), Now.AddHours(10), 4);
        var third = new NewSubmarineForecast(3, Now.AddHours(20), Now.AddHours(40), 4);
        var runs = Enumerable.Range(0, 100).Select(run => (run % 5) switch { < 2 => Run(4), < 4 => Run(10, second), _ => Run(40, second, third) }).ToArray();
        var result = Aggregate(2, runs);

        // The third one is built in one run of five, so neither its date nor its voyages count.
        Assert.Equal(second, Assert.Single(result.NewSubmarines));
        Assert.Equal((Now.AddHours(10), 8, 1), (result.FcCompletionAtUtc, result.VoyageCount, result.NewSubmarinesWithoutSlot));
        Assert.Equal((CalculationStatus.Complete, 100, 100), (result.Status, result.Coverage!.Completed, result.Coverage.Attempted));
        Assert.Equal((Now.AddHours(10), Now.AddHours(10)), (result.CompletionForecast!.P10AtUtc, result.CompletionForecast.P90AtUtc));
    }

    [Theory]
    [InlineData(4, true, 1, 3)]
    [InlineData(3, true, 1, 2)]
    [InlineData(3, true, 3, 0)]
    [InlineData(2, true, 3, 0)]
    [InlineData(9, true, 3, 1)]
    [InlineData(4, true, 0, 0)]
    [InlineData(4, false, 1, 0)]
    public void ThePlanInPartsSaysHowManyAreMissing(int planned, bool unlocksKnown, int submarines, int missing)
    {
        var fc = Fc([1], [.. Enumerable.Range(1, submarines).Select(id => Sub(id))]) with { UnlockDataKnown = unlocksKnown };
        var request = PlannerCalculationRequest.FromGlobalSettings(Settings());
        Assert.Equal(0, request.NewSubmarines(fc));
        Assert.Equal(missing, (request with { PlannedFleetSizes = new Dictionary<string, int> { [fc.FcIdKey] = planned } }).NewSubmarines(fc));
        Assert.Equal(missing, (request with { PlannedFleetSizeOfNewFcs = planned }).NewSubmarines(fc));
        Assert.Equal(0, (request with { PlannedFleetSizes = new Dictionary<string, int> { [fc.FcIdKey] = 0 }, PlannedFleetSizeOfNewFcs = planned }).NewSubmarines(fc));
    }

    [Fact]
    public void SlotsAreCountedFromTheSectorsThatWereVisited()
    {
        var graph = new RouteUnlockGraph(new Catalog(Slots));
        Assert.Equal(1, graph.CountOpenSlots(new HashSet<uint> { 1 }));
        Assert.Equal(2, graph.CountOpenSlots(new HashSet<uint> { 1, 2 }));
        Assert.Equal(3, graph.CountOpenSlots(new HashSet<uint> { 1, 2, 3 }));
    }

    [Theory]
    [InlineData(0, true, 40, false)]
    [InlineData(24, false, 0, false)]
    [InlineData(24, true, 30, true)]
    public void AVoyageThatUnlocksMayTakeLongerThanTheLimitButNoLongerThanItHasTo(int limit, bool allow, int hours, bool longer)
    {
        // The best way to sector 2 takes 40 hours, another one 30. Everything else takes 10.
        var catalog = new Catalog(Slots) { WaysTo1 = [40, 30] };
        var settings = Settings(edit =>
        {
            edit.DurationLimitHours = edit.PracticalMaxVoyageHours = limit;
            edit.AllowLongerUnlockVoyages = allow;
        });
        var result = Simulate(Fc([1], Sub(1)), 0, settings, catalog);
        var unlocking = result.PlannedRoutes.Where(plan => plan.Route.Contains(1u)).ToArray();

        Assert.True(result.IsComplete);
        if (hours == 0) Assert.Empty(unlocking);
        else Assert.All(unlocking, plan => Assert.Equal((TimeSpan.FromHours(hours), longer), (plan.PerVoyageDuration, plan.LongerThanLimit)));
        Assert.Equal(hours > 0, result.UnlockMilestones.Any(item => item.UnlockedPoint == 2));
        Assert.All(result.PlannedRoutes.Except(unlocking), plan => Assert.False(plan.LongerThanLimit));

        // Also when the best way of all is only a little too long.
        var near = Simulate(Fc([1], Sub(1)), 0, settings, new Catalog(Slots) { WaysTo1 = [30] }).PlannedRoutes.Where(plan => plan.Route.Contains(1u)).ToArray();
        Assert.Equal(hours > 0, near.Length > 0);
        Assert.All(near, plan => Assert.Equal(longer && limit < 30, plan.LongerThanLimit));
    }

    [Fact]
    public void LevelingAloneKeepsTheLimit()
    {
        var catalog = new Catalog([]) { LevelingHours = 30 };
        var result = Simulate(Fc([1], Sub(1)), 0, Settings(edit => edit.DurationLimitHours = edit.PracticalMaxVoyageHours = 24), catalog);
        Assert.False(result.IsComplete);
        Assert.Empty(result.PlannedRoutes);
        Assert.Contains("within the 24-hour limit", result.IncompleteReason);
    }

    [Fact]
    public void TheSectorsOnTheWayFollowTheStrategyAndTheTargetRank()
    {
        var graph = new RouteUnlockGraph(new Catalog(
        [
            new(1, 2, 1, 1, UnlocksSubSlot: true, IsMainProgression: true),
            new(2, 4, 1, 1, IsMainProgression: true),
            new(4, 5, 1, 50, IsMainProgression: true),
            new(2, 6, 1, 1),
            new(6, 7, 1, 1),
        ]));
        Assert.Equal([1u, 2u], graph.GetSectorsToVisit(Settings()));
        Assert.Equal([1u, 2u, 4u], graph.GetSectorsToVisit(Settings(edit => edit.TargetRank = 50)));
        // Sector 4 leads to one that is only of use from rank 50, and everything means that one too.
        Assert.Equal([1u, 2u, 4u, 6u], graph.GetSectorsToVisit(Settings(edit => (edit.EtaModel, edit.RouteGoal) = (EtaModel.ExactRouteSearch, RouteGoal.UnlockEverythingThenLevel))));
        Assert.Equal([1u, 2u], graph.GetSectorsToVisit(Settings(edit => (edit.EtaModel, edit.RouteGoal) = (EtaModel.ExactRouteSearch, RouteGoal.UnlockSubSlotsThenLevel))));
        Assert.Empty(graph.GetSectorsToVisit(Settings(edit => (edit.EtaModel, edit.RouteGoal) = (EtaModel.ExactRouteSearch, RouteGoal.FastestLevelingOnly))));

        // Nobody who still levels has the rank for the sector that leads on, or for the sector whose slot this is.
        var late = new RouteUnlockGraph(new Catalog([new(1, 2, 1, 1), new(2, 3, 5, 5), new(1, 4, 1, 1), new(4, 5, 50, 50)]));
        Assert.Equal([1u], late.GetSectorsToVisit(Settings(edit => (edit.EtaModel, edit.RouteGoal) = (EtaModel.ExactRouteSearch, RouteGoal.UnlockEverythingThenLevel))));
        Assert.Empty(new RouteUnlockGraph(new Catalog([new(1, 2, 1, 50, UnlocksSubSlot: true)])).GetSectorsToVisit(Settings()));
        var atTarget = new RouteUnlockGraph(new Catalog([new(1, 2, 1, 5, UnlocksSubSlot: true)]));
        Assert.Equal([1u], atTarget.GetSectorsToVisit(Settings()));
        Assert.Equal([1u, 2u], atTarget.GetSectorsToVisit(Settings(edit => edit.TargetRank = 6)));
        // Without priority a slot is not on the way, only the sector that leads to it.
        var slot = new RouteUnlockGraph(new Catalog([new(1, 2, 1, 1, UnlocksSubSlot: true, IsMainProgression: true)]));
        Assert.Equal([1u], slot.GetSectorsToVisit(Settings(edit => edit.PrioritizeSubSlots = false)));
    }

    [Theory]
    // Sector 1 opens at rank 1 and sector 2 at rank 10. A voyage takes 40 hours at rank 1 and one less with each rank.
    [InlineData(20, 40, false, null, null)]
    [InlineData(20, 35, false, "1 sector on the way takes longer than 35h to visit until rank 6. What comes after it stays closed until then.", "Point 1: over 35h until rank 6")]
    [InlineData(20, 30, true, "2 sectors on the way take longer than 30h to visit, the last of them until rank 11. Only voyages that unlock something may take longer.", "Point 1: over 30h until rank 11\nPoint 2: over 30h until rank 11")]
    [InlineData(20, 30, false, "2 sectors on the way take longer than 30h to visit, the last of them until rank 11. What comes after them stays closed until they fit.", "Point 1: over 30h until rank 11\nPoint 2: over 30h until rank 11")]
    [InlineData(20, 22, false, "2 sectors on the way take longer than 22h to visit, 1 of them all the way to rank 20. What comes after them stays closed until they fit.", "Point 1: over 22h until rank 19\nPoint 2: over 22h all the way to rank 20")]
    [InlineData(20, 21, false, "2 sectors on the way take longer than 21h to visit, all the way to rank 20. What comes after them stays closed.", "Point 1: over 21h all the way to rank 20\nPoint 2: over 21h all the way to rank 20")]
    public void TheCostOfALimitIsAskedAtTheRankASectorOpens(int target, int limit, bool longer, string? text, string? sectors)
    {
        var settings = Settings(edit =>
        {
            edit.TargetRank = target;
            edit.PracticalMaxVoyageHours = edit.DurationLimitHours = limit;
            edit.AllowLongerUnlockVoyages = longer;
        });
        var catalog = new Catalog([new(1, 2, 1, 10, UnlocksSubSlot: true)]) { HoursByRank = (point, rank) => 41 - rank + (point == 2 && limit == 22 ? 1 : 0) };
        var over = LimitReach.Find(catalog, settings);
        Assert.Equal(text, LimitReach.Text(over, settings));
        Assert.Equal(sectors ?? "", LimitReach.Details(over, settings, catalog.PointName));
        Assert.Empty(LimitReach.Find(catalog, Settings(edit => edit.TargetRank = target)));
    }

    [Fact]
    public void ALimitAlsoCostsWhenABuildOfYourOwnIsSlower()
    {
        static EtaSettings Limited(int target) => Settings(edit => (edit.TargetRank, edit.PracticalMaxVoyageHours, edit.DurationLimitHours) = (target, 24, 24));
        // In time when it opens at rank 10, too far from rank 12 on, and in time again from rank 15.
        var catalog = new Catalog([new(1, 2, 1, 10, UnlocksSubSlot: true)]) { HoursByRank = (point, rank) => point == 2 && rank is >= 12 and < 15 ? 30 : 20 };
        Assert.Equal([new SectorOverLimit(2, 15)], LimitReach.Find(catalog, Limited(20)));
        Assert.Equal([new SectorOverLimit(2, null)], LimitReach.Find(catalog, Limited(14)));
        Assert.Empty(LimitReach.Find(catalog, Limited(12)));
        // A target beyond the last rank of the game, which only a file edited by hand can have.
        Assert.Equal([new SectorOverLimit(2, 15)], LimitReach.Find(catalog, Limited(999)));
    }

    [Fact]
    public void TheForecastIsCalculatedAgainWhenThePlanOrTheChoiceChanges()
    {
        CalculationSettingsFingerprint Print(int newSubmarines, Action<EtaSettings> edit)
            => CalculationSettingsFingerprint.Create(Settings(edit), new Dictionary<long, SubmarineAssignment>(), newSubmarines);
        static void Limit(EtaSettings edit) => edit.PracticalMaxVoyageHours = edit.DurationLimitHours = 24;
        var before = Print(0, _ => { });
        Assert.Equal(before, Print(0, _ => { }));
        Assert.NotEqual(before, Print(1, _ => { }));
        Assert.NotEqual(Print(0, Limit), Print(0, edit => { Limit(edit); edit.AllowLongerUnlockVoyages = false; }));
        // Without a limit the choice changes nothing, and must not throw away a forecast.
        Assert.Equal(before, Print(0, edit => edit.AllowLongerUnlockVoyages = false));
    }

    /// <summary>Every voyage is worth one rank and goes to a single sector: the one to unlock from, or 99.</summary>
    private sealed class Catalog(IReadOnlyList<UnlockRule> rules) : ISubmarineCatalog
    {
        /// <summary>How long the ways to sector 1 take, best EXP per hour first.</summary>
        public int[] WaysTo1 { get; init; } = [1];
        public int LevelingHours { get; init; } = 1;
        /// <summary>For tests about reach: how long a voyage to a sector takes at a rank.</summary>
        public Func<uint, int, int>? HoursByRank { get; init; }
        public IReadOnlyList<UnlockRule> UnlockRules => rules;
        public int MaximumRank => 149;

        public SubmarineBuild ResolveBuild(string buildCode, int rank)
            => rank <= MaximumRank ? new(buildCode, rank, 100, 100, 100, 999, 100) : throw new ArgumentOutOfRangeException(nameof(rank));
        public SubmarineBuild? ResolveBuild(SubmarineBuildParts buildParts, int rank) => null;

        public RouteSearchResult FindBestRoute(RouteSearchRequest request)
        {
            var point = Enumerable.Range(0, 100).Select(item => (uint)item).Where(request.MustIncludeMask.Contains).FirstOrDefault(99u);
            var limit = request.Settings.GetEffectiveDurationLimitHours();
            var hours = (point == 1 ? WaysTo1 : [LevelingHours]).FirstOrDefault(item => limit == 0 || item <= limit);
            return new(hours == 0 || request.ExcludedSectorMask.Contains(point) ? null : new RouteCandidate([point], 100, TimeSpan.FromHours(hours), 100d / hours,
                [.. rules.Where(rule => rule.SourcePoint == point).Select(rule => rule.UnlocksPoint)], request.Settings.EtaModel, limit > 0), 1, CacheHit: false);
        }

        public uint CalculateExp(IReadOnlyList<uint> route, SubmarineBuild build, ExpMode expMode) => 100;
        public TimeSpan CalculateDuration(IReadOnlyList<uint> route, SubmarineBuild build)
            => TimeSpan.FromHours(HoursByRank?.Invoke(route[0], build.Rank) ?? LevelingHours);

        public (int Rank, uint CurrentExp, uint NextLevelExp) ApplyExp(int rank, uint currentExp, uint gainedExp, int targetRank)
        {
            var reached = Math.Min(targetRank, rank + (int)((currentExp + gainedExp) / 100));
            return (reached, 0, reached >= targetRank ? 0u : 100u);
        }

        public string PointName(uint point) => $"Point {point}";
        public int GetPointRequiredRank(uint point) => rules.FirstOrDefault(rule => rule.UnlocksPoint == point)?.TargetRequiredRank ?? 1;
    }
}
