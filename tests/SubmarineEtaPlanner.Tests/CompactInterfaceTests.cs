using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class CompactInterfaceTests
{
    internal static readonly DateTimeOffset Now = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);
    internal static readonly TimeSpan ReturnWindow = TimeSpan.FromHours(4);

    [Fact]
    public void SimultaneousPausedAndUnknownVoyagesAllCountAsReturns()
    {
        var first = Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Syncing),
                Sub(3, OperationalState.Underway, EffectiveSubmarineRole.Paused), Sub(4, OperationalState.ReadyToCollect)],
            [Now.AddHours(3), Now.AddHours(1), Now.AddHours(3), Now.AddMinutes(-10)]);
        var second = Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Underway),
                Sub(3, OperationalState.Underway), Sub(4, OperationalState.Syncing)],
            [Now.AddHours(2), Now.AddHours(4), Now.AddHours(5), DateTimeOffset.MinValue], 2);

        Assert.Equal(3, Visit(first).ReturningWithin(Now, ReturnWindow));
        Assert.Equal(2, Visit(second).ReturningWithin(Now, ReturnWindow));
        Assert.Equal([4L, 2L, 1L, 3L], Visit(first).Slots.Select(slot => slot.Submarine.SubmarineId));
        // The one already back, then the same returns: the Timeline and the list agree at the end of the window.
        var round = ReturnTimeline.At([Visit(second), Visit(first)], Now + ReturnWindow);
        Assert.Equal((6, 2, 1), (round.Submarines, round.Companies, round.Complete));
    }

    [Theory]
    [InlineData(SubmarineAssignment.Leveling)]
    [InlineData(SubmarineAssignment.Farming)]
    [InlineData(SubmarineAssignment.Paused)]
    public void UnknownRouteMovesFromUpcomingToWorkshopCheckUntilTrackerSyncs(SubmarineAssignment assignment)
    {
        var tracked = Tracked(1, Now) with { CurrentRoute = [], CurrentVoyageKnown = false };
        var fleet = new FcState([1], "Test", "World", new HashSet<uint>(), new HashSet<uint>(), [tracked]);
        var settings = EtaSettings.CreateDefault() with { TargetRank = 100 };
        var catalog = new CompatSubmarineCatalog();
        var assignments = new Dictionary<long, SubmarineAssignment> { [1] = assignment };
        var fuel = Fuel(FuelRunwayStatus.Healthy);

        var before = Now.AddTicks(-1);
        var underway = FleetPresentationBuilder.Create(fleet, null, settings, catalog, before, assignments);
        Assert.Equal(OperationalState.Syncing, Assert.Single(underway.Submarines).State);
        var outbound = Visit(underway, fuel, before);
        Assert.Equal(VisitSlotKind.Underway, Assert.Single(outbound.Slots).Kind);
        Assert.Equal((0, 1), (outbound.ReadyCount, outbound.ReturningWithin(before, ReturnWindow)));
        Assert.Equal(FleetVisitGroup.Soon, outbound.Group(before, ReturnWindow));

        foreach (var now in new[] { Now, Now.AddTicks(1) })
        {
            var due = FleetPresentationBuilder.Create(fleet, null, settings, catalog, now, assignments);
            var sub = Assert.Single(due.Submarines);
            Assert.Equal(OperationalState.ReturnDue, sub.State);
            Assert.True(sub.NeedsImmediateAction);
            Assert.Equal(now, sub.NextActionAtUtc);
            Assert.Null(due.EarliestFutureReturnAtUtc);
            Assert.Equal(RecommendedAction.CheckWorkshop, sub.Action);
            var visit = Visit(due, fuel, now);
            Assert.True(visit.Matches(OperationsAttentionFilter.Collect, now, ReturnWindow));
            Assert.Equal((1, 0), (visit.ReadyCount, visit.ReturningWithin(now, ReturnWindow)));
            Assert.Equal((sub, VisitSlotKind.Check), (Assert.Single(visit.Slots).Submarine, visit.Slots[0].Kind));
            Assert.Equal("Log in: check 1 in the workshop.", visit.Instruction(now));
            var row = CompactSubmarinePresentation.Create(sub, tracked, Plan());
            Assert.StartsWith("Return due", row.Status);
            if (assignment == SubmarineAssignment.Paused) Assert.Contains("Paused", row.Status);
            Assert.Equal("Check workshop", row.ActionLabel);
            Assert.Empty(row.NextRoute);
        }

        var collected = fleet with { Submarines = [tracked with { ReturnAtUtc = DateTimeOffset.MinValue }] };
        var idle = FleetPresentationBuilder.Create(collected, null, settings, catalog, Now, assignments);
        Assert.Equal(OperationalState.Idle, Assert.Single(idle.Submarines).State);
        Assert.Equal(assignment != SubmarineAssignment.Paused, idle.Submarines[0].NeedsImmediateAction);
        // Sending an idle submarine is work for this visit too, but not a return.
        Assert.Equal(assignment != SubmarineAssignment.Paused, Visit(idle, fuel).ReadyCount == 1);
        Assert.NotEqual(VisitSlotKind.Ready, Assert.Single(Visit(idle, fuel).Slots).Kind);
    }

    [Theory]
    [InlineData(SubmarineAssignment.Leveling, RecommendedAction.TargetReached)]
    [InlineData(SubmarineAssignment.Paused, RecommendedAction.Paused)]
    public void FinishedAndPausedAssignmentsKeepRealReturnsWithoutResending(
        SubmarineAssignment assignment, RecommendedAction beforeReturn)
    {
        var tracked = Tracked(1, Now);
        var fleet = new FcState([1], "Test", "World", new HashSet<uint>(), new HashSet<uint>(), [tracked]);
        var catalog = new CompatSubmarineCatalog();
        var settings = EtaSettings.CreateDefault() with { TargetRank = tracked.Rank };
        var assignments = new Dictionary<long, SubmarineAssignment> { [1] = assignment };
        var before = Now.AddMinutes(-1);
        var underway = FleetPresentationBuilder.Create(fleet, null, settings, catalog, before, assignments);
        var outbound = Assert.Single(Visit(underway, now: before).Slots, slot => slot.Kind == VisitSlotKind.Underway).Submarine;
        Assert.Equal(beforeReturn, outbound.Action);
        Assert.False(outbound.NeedsImmediateAction);
        Assert.Equal(Now, outbound.NextActionAtUtc);
        Assert.Equal(tracked.CurrentRoute, outbound.DisplayedRoute);
        Assert.Empty(outbound.RecommendedNextRoute);

        var returned = FleetPresentationBuilder.Create(fleet, null, settings, catalog, Now, assignments);
        var due = Assert.Single(Visit(returned).Slots, slot => slot.Kind == VisitSlotKind.Ready).Submarine;
        Assert.True(due.NeedsImmediateAction);
        Assert.Equal(RecommendedAction.CollectOnly, due.Action);
        var row = CompactSubmarinePresentation.Create(due, tracked, Plan());
        Assert.Equal("Collect only", row.ActionLabel);
        if (assignment == SubmarineAssignment.Paused) Assert.Contains("Paused", row.Status);
        Assert.Equal(tracked.CurrentRoute, row.CurrentRoute);
        Assert.Empty(row.NextRoute);
        Assert.Contains("Collect this return", RecommendedActionFormatter.Format(due.Action));

        var unknown = fleet with { Submarines = [tracked with { CurrentRoute = [], CurrentVoyageKnown = false }] };
        var check = FleetPresentationBuilder.Create(unknown, null, settings, catalog, Now, assignments);
        Assert.Equal(RecommendedAction.CheckWorkshop, Assert.Single(check.Submarines).Action);
    }

    [Fact]
    public void AttentionCountsUseDisplayedFleetsAndPreservePausedVoyages()
    {
        var paused = Sub(1, OperationalState.ReadyToCollect, EffectiveSubmarineRole.Paused);
        var syncing = Sub(2, OperationalState.Syncing);
        var future = Sub(3, OperationalState.Underway);
        var fleet = Fleet([paused, syncing, future], [Now.AddHours(-1), Now.AddHours(-2), Now.AddHours(2)]);
        var fuel = Fuel(FuelRunwayStatus.Low);
        var visit = Visit(fleet, fuel);
        Assert.Equal([VisitSlotKind.Ready, VisitSlotKind.Underway, VisitSlotKind.Syncing], visit.Slots.Select(slot => slot.Kind));
        Assert.Equal((1, 1), (visit.ReadyCount, visit.ReturningWithin(Now, ReturnWindow)));
        Assert.True(visit.Matches(OperationsAttentionFilter.Collect, Now, ReturnWindow));
        Assert.True(visit.Matches(OperationsAttentionFilter.LowFuel, Now, ReturnWindow));
        Assert.False(visit.Matches(OperationsAttentionFilter.NeedsSetup, Now, ReturnWindow));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(24)]
    public void ReturningSoonUsesActualReturnAndInclusiveWindowBoundary(int hours)
    {
        var window = TimeSpan.FromHours(hours);
        var sub = Sub(1, OperationalState.Syncing) with { NextActionAtUtc = Now };
        bool Matches(DateTimeOffset returned) => Visit(Fleet([sub], [returned]))
            .Matches(OperationsAttentionFilter.ReturningSoon, Now, window);
        Assert.True(Matches(Now.AddTicks(1)));
        Assert.True(Matches((Now + window).AddTicks(-1)));
        Assert.True(Matches(Now + window));
        Assert.False(Matches((Now + window).AddTicks(1)));
        Assert.False(Matches(Now));
        Assert.False(Matches(Now.AddTicks(-1)));
        Assert.False(Matches(DateTimeOffset.MinValue));
    }

    [Theory]
    [InlineData(3, 29, 0, 5)] // Four elapsed hours span five local hours at the spring clock change.
    [InlineData(10, 25, 0, 3)] // Four elapsed hours span three local hours at the autumn clock change.
    [InlineData(9, 6, 21, 4)] // 23:00 local to 03:00 the following day.
    public void ReturningSoonUsesElapsedHoursAcrossClockChangesAndMidnight(int month, int day, int utcHour, int localHours)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");
        var now = TimeZoneInfo.ConvertTime(new DateTimeOffset(2026, month, day, utcHour, 0, 0, TimeSpan.Zero), zone);
        var boundary = TimeZoneInfo.ConvertTime(now + ReturnWindow, zone);
        Assert.Equal(TimeSpan.FromHours(localHours), boundary.DateTime - now.DateTime);
        var sub = Sub(1, OperationalState.Underway);
        Assert.Equal(FleetVisitGroup.Soon, Visit(Fleet([sub], [boundary]), now: now).Group(now, ReturnWindow));
        Assert.Equal(FleetVisitGroup.Later, Visit(Fleet([sub], [boundary.AddTicks(1)]), now: now).Group(now, ReturnWindow));
    }

    [Fact]
    public void ReturningSoonPreservesPausedAndSyncingVoyagesAndExcludesCollectibleOrMissingReturns()
    {
        var paused = Sub(1, OperationalState.Underway, EffectiveSubmarineRole.Paused);
        var syncing = Sub(2, OperationalState.Syncing);
        var collectible = Sub(3, OperationalState.ReadyToCollect);
        var unknown = Sub(4, OperationalState.Syncing);
        // Even inconsistent tracker data must not count a collectible submarine in both counters.
        var fleet = Fleet([paused, syncing, collectible, unknown],
            [Now.AddHours(1), Now.AddHours(2), Now.AddHours(3), DateTimeOffset.MinValue]);
        var visit = Visit(fleet);
        Assert.Equal([(3L, VisitSlotKind.Ready), (1L, VisitSlotKind.Underway), (2L, VisitSlotKind.Underway), (4L, VisitSlotKind.Syncing)],
            visit.Slots.Select(slot => (slot.Submarine.SubmarineId, slot.Kind)));
        Assert.Equal(2, visit.ReturningWithin(Now, ReturnWindow));
        Assert.Equal(1, visit.ReadyCount);
    }

    [Fact]
    public void DailyRoutesDoNotAllNeedAttentionInTheDefaultWindow()
    {
        var fleet = Fleet(Enumerable.Range(1, 4).Select(id => Sub(id, OperationalState.Underway)).ToArray(),
            [Now.AddHours(5), Now.AddHours(12), Now.AddHours(23), Now.AddHours(24)]);
        var visit = Visit(fleet);
        Assert.Equal(0, visit.ReturningWithin(Now, TimeSpan.FromHours(OperationsReturnWindowPreferences.DefaultHours)));
        Assert.Equal(4, visit.ReturningWithin(Now, TimeSpan.FromHours(24)));
    }

    [Fact]
    public void ReturnCountsAndFleetFilteringAgreeAsWindowAndTimeChange()
    {
        var mixed = Fleet([Sub(1, OperationalState.Underway, EffectiveSubmarineRole.Leveling), Sub(2, OperationalState.Underway)],
            [Now.AddHours(3), Now.AddHours(6)]) with { RoleSummary = new(1, 1, 0) };
        var farming = Fleet([Sub(3, OperationalState.Underway)], [Now.AddHours(12)], 2) with { RoleSummary = new(0, 1, 0) };
        var leveling = Fleet([Sub(4, OperationalState.Underway, EffectiveSubmarineRole.Leveling)],
            [Now.AddHours(1)], 3) with { RoleSummary = new(1, 0, 0) };
        var fleets = new[] { mixed, farming, leveling };
        var eligible = FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Farming, "").ToArray();
        var searched = FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Farming, "sub 3").ToArray();
        Assert.Equal(["01", "02"], eligible.Select(fc => fc.State.FcIdKey));
        Assert.Equal("02", Assert.Single(searched).State.FcIdKey);

        void Check(FcOperationalProjection[] displayed, DateTimeOffset now, int hours, int expectedSubs, int expectedFleets)
        {
            var window = TimeSpan.FromHours(hours);
            var visits = displayed.Select(fc => Visit(fc, now: now)).ToArray();
            var filtered = visits.Where(visit => visit.Matches(OperationsAttentionFilter.ReturningSoon, now, window)).ToArray();
            Assert.Equal(expectedSubs, visits.Sum(visit => visit.ReturningWithin(now, window)));
            Assert.Equal(expectedSubs, filtered.Sum(visit => visit.ReturningWithin(now, window)));
            Assert.Equal(expectedFleets, filtered.Length);
        }

        Check(eligible, Now, 4, 1, 1);
        Check(eligible, Now, 8, 2, 1);
        Check(eligible, Now, 24, 3, 2);
        Check(searched, Now, 4, 0, 0);
        Check(searched, Now, 24, 1, 1);
        Check(eligible, Now.AddHours(2), 4, 2, 1); // The six-hour return enters the window.
        Check(eligible, Now.AddHours(3), 4, 1, 1); // The first voyage reaches its return time.
        Check(eligible, Now.AddHours(12), 4, 0, 0);
        Assert.Equal(2, mixed.Submarines.Count); // Nonmatching companions remain in the FC.
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(8, 8)]
    [InlineData(24, 24)]
    [InlineData(0, 4)]
    [InlineData(-1, 4)]
    [InlineData(3, 4)]
    [InlineData(12, 4)]
    [InlineData(int.MaxValue, 4)]
    public void ReturnWindowPreferencesKeepSupportedValuesAndRepairInvalidValues(int savedHours, int expectedHours)
    {
        Assert.Equal(expectedHours, OperationsReturnWindowPreferences.Normalize(savedHours));
    }

    [Fact]
    public void MixedRoleFiltersPrecedeAttentionCounts()
    {
        var catalog = new CompatSubmarineCatalog();
        var settings = EtaSettings.CreateDefault() with { TargetRank = 100 };
        var mixed = new FcState([1], "MIX", "Cerberus", new HashSet<uint>(), new HashSet<uint>(),
            [Tracked(1, Now), Tracked(2, Now.AddMinutes(-5))]);
        var leveling = new FcState([2], "LVL", "Odin", new HashSet<uint>(), new HashSet<uint>(),
            [Tracked(3, Now) with { FcId = [2] }]);
        FcOperationalProjection[] fleets =
        [
            FleetPresentationBuilder.Create(leveling, null, settings, catalog, Now),
            FleetPresentationBuilder.Create(mixed, null, settings, catalog, Now,
                new Dictionary<long, SubmarineAssignment> { [2] = SubmarineAssignment.Farming }),
        ];

        var farming = FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Farming, "").ToArray();
        var selected = Assert.Single(farming);
        Assert.Equal("01", selected.State.FcIdKey);
        Assert.Equal(new FcRoleSummary(1, 1, 0), selected.RoleSummary);
        Assert.Equal(2, farming.Sum(fc => Visit(fc).ReadyCount));

        var both = FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Leveling, "").ToArray();
        Assert.Equal(["02", "01"], both.Select(fc => fc.State.FcIdKey));
        Assert.Equal(3, both.Sum(fc => Visit(fc).ReadyCount));
        var searched = FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Leveling, "odin").ToArray();
        Assert.Equal("02", Assert.Single(searched).State.FcIdKey);
        Assert.Equal(1, searched.Sum(fc => Visit(fc).ReadyCount));
        Assert.Empty(FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Farming, "odin"));
    }

    [Fact]
    public void WhatTheTimelinePromisesIsWhatIsReadyWhenTheTimeComes()
    {
        var catalog = new CompatSubmarineCatalog();
        var settings = EtaSettings.CreateDefault();
        var first = Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Underway)],
            [Now, Now], 1).State;
        var second = Fleet([Sub(1, OperationalState.Syncing)], [Now], 2).State;
        second = second with { Submarines = [second.Submarines[0] with { CurrentRoute = [], CurrentVoyageKnown = false }] };
        var assignments = new Dictionary<long, SubmarineAssignment> { [2] = SubmarineAssignment.Paused };
        var before = Now.AddTicks(-1);
        FcOperationalProjection[] Project(DateTimeOffset at) =>
        [
            FleetPresentationBuilder.Create(second, null, settings, catalog, at),
            FleetPresentationBuilder.Create(first, null, settings, catalog, at, assignments),
        ];
        FleetVisit[] Visits(DateTimeOffset at) => Project(at).Select(fleet => Visit(fleet, now: at)).ToArray();
        var promised = ReturnTimeline.At(Visits(before), before);
        Assert.Equal((0, 0, Now, 3), (promised.Submarines, promised.Companies, promised.NextAt, promised.NextCount));

        var due = Visits(Now);
        var round = ReturnTimeline.At(due, Now);
        Assert.Equal((3, 2, 2, null), (round.Submarines, round.Companies, round.Complete, round.NextAt));
        Assert.Equal(round, ReturnTimeline.At(Visits(before), Now));
        Assert.Equal([VisitSlotKind.Check], due[0].Slots.Select(slot => slot.Kind));
        Assert.Equal([VisitSlotKind.Ready, VisitSlotKind.Ready], due[1].Slots.Select(slot => slot.Kind));
        Assert.Equal(EffectiveSubmarineRole.Paused, due[1].Slots[1].Submarine.EffectiveRole);
    }

    [Fact]
    public void ARoundAddsUpOnlyTheFleetsThatMatchTheRole()
    {
        var matched = Fleet([Sub(1, OperationalState.ReadyToCollect), Sub(2, OperationalState.Underway),
            Sub(3, OperationalState.Underway), Sub(4, OperationalState.Idle)],
            [Now.AddDays(-1), Now + ReturnWindow, (Now + ReturnWindow).AddTicks(1), DateTimeOffset.MinValue])
            with { RoleSummary = new(0, 4, 0) };
        var excluded = Fleet([Sub(1, OperationalState.ReadyToCollect)], [Now], 2) with { RoleSummary = new(1, 0, 0) };
        var scope = FleetPresentationFiltering.MatchingFleets([excluded, matched], FleetMode.Farming, "");
        var visits = scope.Select(fleet => Visit(fleet)).ToArray();
        Assert.Equal(matched.State.FcIdKey, Assert.Single(visits).Id);
        Assert.Equal((1, 1), (visits[0].ReadyCount, visits[0].ReturningWithin(Now, ReturnWindow)));
        // The end of the window counts, a tick later does not.
        var round = ReturnTimeline.At(visits, Now + ReturnWindow);
        Assert.Equal((2, 1, 0), (round.Submarines, round.Companies, round.Complete));
    }

    [Fact]
    public void ReassignmentSeparatesLevelingTargetsFromTheTripAlreadyAtSea()
    {
        var fc = Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Underway)],
            [Now.AddHours(1), Now.AddHours(2)]).State;
        fc = fc with { Submarines = fc.Submarines.Select(sub => sub with { Rank = 73 }).ToArray() };
        var previous = new PerSubEtaResult(1, "Sub 1", 73, 90, Now.AddDays(1), TimeSpan.FromDays(1), 1, "SSSS",
            [3], [], [], [], CalculationStatus.Complete, null);
        var forecast = new EtaResult(fc.FcId, fc.DisplayName, Now, 90, SimulationMode.Fleet, [previous],
            Now.AddDays(1), 1, [], [], [], CalculationStatus.Complete, null);
        FcOperationalProjection Project(SubmarineAssignment assignment) => FleetPresentationBuilder.Create(
            fc, forecast, EtaSettings.CreateDefault(), new CompatSubmarineCatalog(), Now,
            new Dictionary<long, SubmarineAssignment> { [1] = assignment });

        var leveling = Project(SubmarineAssignment.Leveling).Submarines[0];
        Assert.Equal(RoutePurpose.Leveling, leveling.RoutePurpose);
        Assert.Equal([3u], leveling.RecommendedNextRoute);
        var farming = Project(SubmarineAssignment.Farming);
        Assert.Equal(new FcRoleSummary(1, 1, 0), farming.RoleSummary);
        Assert.Equal("Farming", farming.Submarines[0].AssignmentLabel);
        Assert.Equal(RoutePurpose.Farming, farming.Submarines[0].RoutePurpose);
        var split = LevelingFleet.Create(Visit(farming))!;
        Assert.Equal((2, 1), (Assert.Single(split.Leveling).Submarine.SubmarineId, Assert.Single(split.Others).Submarine.SubmarineId));
        var paused = Project(SubmarineAssignment.Paused);
        Assert.Equal("Paused", paused.Submarines[0].AssignmentLabel);
        foreach (var sub in new[] { farming.Submarines[0], paused.Submarines[0] })
        {
            Assert.Equal(OperationalState.Underway, sub.State);
            Assert.Equal(leveling.NextActionAtUtc, sub.NextActionAtUtc);
            Assert.Equal(leveling.DisplayedRoute, sub.DisplayedRoute);
            Assert.Empty(sub.RecommendedNextRoute);
            Assert.Null(sub.TargetEtaAtUtc);
        }
    }

    [Fact]
    public void MissingFuelAndStaleFuelRemainDifferentFromLowStock()
    {
        var missing = Fuel(FuelRunwayStatus.Unavailable) with { Stock = Stock() with { CeruleumTanks = null, UnavailableReason = "Choose fuel holder" } };
        Assert.True(missing.NeedsSetup);
        Assert.False(missing.LowFuel);
        var stale = Fuel(FuelRunwayStatus.Unavailable) with { Forecast = Forecast(FuelRunwayStatus.Unavailable) with { StockUsability = FuelStockUsability.StaleAfterKnownDeparture } };
        Assert.False(stale.NeedsSetup);
        Assert.False(stale.LowFuel);
        Assert.True(stale.NeedsStockCheck);
        Assert.False(missing.NeedsStockCheck);
        Assert.False((stale with { Routes = [] }).NeedsStockCheck);
        var fleet = Fleet([Sub(1, OperationalState.Underway)], [Now.AddHours(1)]);
        Assert.True(Visit(fleet, stale).Matches(OperationsAttentionFilter.CheckStock, Now, ReturnWindow));
        Assert.False(Visit(fleet, Fuel(FuelRunwayStatus.Healthy)).Matches(OperationsAttentionFilter.CheckStock, Now, ReturnWindow));
        Assert.True(Visit(fleet, missing).Matches(OperationsAttentionFilter.NeedsSetup, Now, ReturnWindow));
        Assert.True(Fuel(FuelRunwayStatus.Critical).LowFuel);
        Assert.False((missing with { Routes = [] }).NeedsSetup);
        Assert.False((Fuel(FuelRunwayStatus.Critical) with { Routes = [] }).LowFuel);
    }

    [Fact]
    public void UnusableFarmingRouteNeedsSetupEvenWithKnownStock()
    {
        var fuel = Fuel(FuelRunwayStatus.Unavailable) with { Routes = [Plan() with { VoyageDuration = null }] };
        Assert.True(fuel.NeedsSetup);
    }

    [Fact]
    public void PinnedFarmingRouteIsOnlyTheNextRouteAndDoesNotReplaceCurrentVoyage()
    {
        var sub = Sub(1, OperationalState.Underway);
        var tracked = Tracked(1, Now.AddHours(2)) with { CurrentRoute = [1, 2] };
        var pinned = Plan() with { Source = FarmingRouteSource.Pinned, Route = [4, 3] };
        var row = CompactSubmarinePresentation.Create(sub, tracked, pinned);
        Assert.Equal([1u, 2u], row.CurrentRoute);
        Assert.Equal([4u, 3u], row.NextRoute);
        Assert.Equal("Pinned next", row.NextRouteLabel);
        Assert.Equal(RecommendedAction.ResendFarmingRouteAfterCollection, row.Action);
        var idle = CompactSubmarinePresentation.Create(sub with { State = OperationalState.Idle }, tracked with { ReturnAtUtc = DateTimeOffset.MinValue }, pinned);
        Assert.Empty(idle.CurrentRoute);
        Assert.Equal(RecommendedAction.SendFarmingRouteNow, idle.Action);
    }

    [Fact]
    public void UnknownRouteAndPausedAssignmentsNeverRecommendSending()
    {
        var tracked = Tracked(1, Now) with { CurrentVoyageKnown = false };
        var sync = CompactSubmarinePresentation.Create(Sub(1, OperationalState.Syncing), tracked, Plan());
        Assert.Empty(sync.CurrentRoute);
        Assert.Equal(RecommendedAction.WaitForTracker, sync.Action);
        var paused = CompactSubmarinePresentation.Create(Sub(1, OperationalState.Idle, EffectiveSubmarineRole.Paused), tracked, Plan());
        Assert.Equal(RecommendedAction.Paused, paused.Action);
        Assert.Empty(paused.NextRoute);
        var broken = CompactSubmarinePresentation.Create(Sub(1, OperationalState.Idle), tracked, Plan() with { VoyageDuration = null });
        Assert.Equal(RecommendedAction.ChooseFarmingRoute, broken.Action);
    }

    [Fact]
    public void ConditionalLevelingRouteRetainsItsQualification()
    {
        var sub = Sub(1, OperationalState.Underway, EffectiveSubmarineRole.Leveling) with { AlternativeRoutes = [new([2, 3], .5, [3]), new([1, 2], .5, [])] };
        // Existing simulation outcomes are not flattened into a guaranteed route.
        var row = CompactSubmarinePresentation.Create(sub, Tracked(1, Now.AddHours(1)), null);
        Assert.Equal("Conditional next", row.NextRouteLabel);
        Assert.Equal(sub.RecommendedNextRoute, row.NextRoute);
    }

    [Fact]
    public void CacheExpiresOnBoundaryMinuteInputChangeAndClockRollback()
    {
        var cache = new PresentationCache<int>();
        var calls = 0;
        int Get(DateTimeOffset now, string key = "a") => cache.Get("fc", key, now, () => (++calls, now.AddSeconds(30)));
        Assert.Equal(1, Get(Now));
        Assert.Equal(1, Get(Now.AddSeconds(29)));
        Assert.Equal(2, Get(Now.AddSeconds(30)));
        Assert.Equal(3, Get(Now.AddSeconds(31), "b"));
        Assert.Equal(4, Get(Now.AddSeconds(1), "b"));
        var minuteCache = new PresentationCache<int>();
        Assert.Equal(5, minuteCache.Get("fc", "a", Now, () => (++calls, null)));
        Assert.Equal(5, minuteCache.Get("fc", "a", Now.AddSeconds(59), () => (++calls, null)));
        Assert.Equal(6, minuteCache.Get("fc", "a", Now.AddMinutes(1), () => (++calls, null)));
    }

    [Fact]
    public void FuelFingerprintTracksRelevantInputsButIgnoresFavorite()
    {
        var fc = Fleet([Sub(1, OperationalState.Idle)], [DateTimeOffset.MinValue]).State;
        var prefs = new FcPreferences { Submarines = new() { [1] = new() { Assignment = SubmarineAssignment.Farming, PinnedFarmingRoute = [1, 2] } } };
        string Key(ResolvedFuelStock? stock = null, int delay = 120, int target = 90, FcState? state = null)
            => FuelPresentationFingerprint.Create(state ?? fc, prefs, target, delay, stock ?? Stock());
        var initial = Key();
        prefs.Favorite = true;
        Assert.Equal(initial, Key());
        Assert.NotEqual(initial, Key(Stock() with { CeruleumTanks = 500 }));
        Assert.NotEqual(initial, Key(Stock() with { ObservedAtUtc = Now.AddMinutes(1) }));
        Assert.NotEqual(initial, Key(delay: 10));
        Assert.NotEqual(initial, Key(target: 100));
        Assert.NotEqual(initial, Key(state: fc with { Submarines = [fc.Submarines[0] with { ReturnAtUtc = Now }] }));
        prefs.Submarines[1].PinnedFarmingRoute = [2, 1];
        Assert.NotEqual(initial, Key());
        var reordered = Key();
        prefs.Submarines[1].CollectionDelayMinutes = 10;
        Assert.NotEqual(reordered, Key());
        var delayed = Key();
        prefs.Submarines[1].Assignment = SubmarineAssignment.Paused;
        Assert.NotEqual(delayed, Key());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void DraftNavigationRetainsDestinationAndSavesOnlyOnSave(int choiceValue)
    {
        var choice = (DraftNavigationChoice)choiceValue;
        var guard = new FcNavigationGuard<string>();
        var target = new FcNavigationRequest<string>("b", "setup", true);
        Assert.False(guard.Request(target, "a", dirty: true, replacesDraft: true));
        var saves = 0;
        var destination = guard.Resolve(choice, () => saves++);
        Assert.Equal(choice == DraftNavigationChoice.Save ? 1 : 0, saves);
        Assert.Equal(choice == DraftNavigationChoice.Cancel ? null : target, destination);
        Assert.Null(guard.Pending);
    }

    [Fact]
    public void OrdinaryNavigationAndSameFcShortcutsDoNotReplaceDrafts()
    {
        var guard = new FcNavigationGuard<string>();
        Assert.True(guard.Request(new("b", "income"), "a", true, false));
        Assert.True(guard.Request(new("A", "setup"), "a", true, true));
        Assert.Null(guard.Pending);
    }

    [Fact]
    public void FavoriteSurvivesDiscardingOrSavingUnrelatedDraft()
    {
        var preferences = new FcPreferences { Hidden = true, TargetRankOverride = 90 };
        var staged = FcSetupDraft.Capture(preferences, []) with { TargetRankOverride = 100 };
        preferences.Favorite = true;
        var discarded = FcSetupDraft.Capture(preferences, []);
        Assert.Equal(90, discarded.TargetRankOverride);
        Assert.True(preferences.Favorite);
        Assert.True(preferences.Hidden);
        staged.ApplyTo(preferences);
        Assert.True(preferences.Favorite);
        Assert.True(preferences.Hidden);
        Assert.Equal(100, preferences.TargetRankOverride);
    }

    internal static FleetVisit Visit(FcOperationalProjection fleet, FleetFuelPresentation? fuel = null, DateTimeOffset? now = null,
        FleetCharacter? character = null)
        => FleetVisit.Create(fleet, fuel ?? Fuel(FuelRunwayStatus.Healthy), character, now ?? Now);

    internal static SubmarineOperationalProjection Sub(long id, OperationalState state,
        EffectiveSubmarineRole role = EffectiveSubmarineRole.Farming)
        => new(id, $"Sub {id}", 90, 90, state, state.ToString(), RecommendedAction.None, false,
            Now, [1, 2], [2, 3], RoutePurpose.Farming, 100, 90, null, 0, null, []) { EffectiveRole = role };

    internal static SubmarineState Tracked(long id, DateTimeOffset returned)
        => new([1], id, $"Sub {id}", 90, 0, 100, SubmarineBuildParts.Empty, returned, [1, 2], true, []);

    internal static FcOperationalProjection Fleet(SubmarineOperationalProjection[] subs, DateTimeOffset[] returns, byte id = 1)
        => new(new FcState([id], "TEST", "World", new HashSet<uint>(), new HashSet<uint>(),
            subs.Select((sub, i) => Tracked(sub.SubmarineId, returns[i])).ToArray()), null, 90, FleetMode.Farming, subs, null, null, null);

    internal static ResolvedFuelStock Stock() => new(1000, FuelStockSourceKind.Manual, null, null, null, null, false, null);
    internal static FarmingRoutePlan Plan() => new(1, "Sub 1", FarmingRouteSource.CurrentTrackerRoute, [1, 2],
        new("SSSS", null), new(10, true, []), TimeSpan.FromDays(1), []);
    internal static FuelRunwayForecast Forecast(FuelRunwayStatus status) => new(1000, null, FuelStockSourceKind.Manual,
        FuelStockUsability.Current, 10, 10, 40, 99, Now.AddDays(20), TimeSpan.FromDays(20), status, []);
    internal static FleetFuelPresentation Fuel(FuelRunwayStatus status) => new(Stock(), [Plan()], [], Forecast(status));
}
