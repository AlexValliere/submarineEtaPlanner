using System.Globalization;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class CompactInterfaceTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ReturnWindow = TimeSpan.FromHours(4);

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void ReturnLabelsWrapAsWholeSlotsAtBothUiScales(float scale)
    {
        var compact = ReturnSlotLayout.Measure(4, 225 * scale, 47 * scale, scale);
        Assert.Equal((4, 1), (compact.Columns, compact.Rows));
        Assert.True(compact.Width >= 47 * scale);
        var mixed = ReturnSlotLayout.Measure(4, 306 * scale, 90 * scale, scale);
        Assert.Equal((2, 2), (mixed.Columns, mixed.Rows));
        Assert.True(mixed.Width >= 90 * scale);
        Assert.Equal(306 * scale, 2 * mixed.Width + 3 * mixed.Gap);
        var narrow = ReturnSlotLayout.Measure(4, 140 * scale, 90 * scale, scale);
        Assert.Equal((1, 4), (narrow.Columns, narrow.Rows));
        Assert.Equal(1, ReturnSlotLayout.Measure(0, 0, 0, scale).Rows);
    }

    [Fact]
    public void HeaderSharesOnlyTheLocalDayAndKeepsStaggeredAndSimultaneousTimes()
    {
        var now = new DateTimeOffset(2026, 12, 13, 3, 20, 30, TimeSpan.Zero);
        var slots = OperationsReturn.ForHeader(Fleet(
            Enumerable.Range(1, 4).Select(id => Sub(id, OperationalState.Underway)).ToArray(),
            [now.AddHours(23).AddMinutes(23).AddSeconds(45), now.AddHours(24).AddMinutes(25),
                now.AddHours(24).AddMinutes(41).AddSeconds(45), now.AddHours(24).AddMinutes(41).AddSeconds(45)]));
        var remaining = OperationsReturn.HeaderLabels(slots, OperationsTimeMode.TimeLeft, now, TimeZoneInfo.Utc);
        Assert.Empty(remaining.Day);
        Assert.Equal(["23h 23m", "24h 25m", "24h 41m", "24h 41m"], remaining.Slots);
        var local = OperationsReturn.HeaderLabels(slots, OperationsTimeMode.LocalReturn, now, TimeZoneInfo.Utc);
        Assert.Equal("Tomorrow", local.Day);
        Assert.Equal(["02:44", "03:45", "04:02", "04:02"], local.Slots);
        Assert.Equal("Today", OperationsReturn.HeaderLabels(slots, OperationsTimeMode.LocalReturn,
            now.AddHours(21), TimeZoneInfo.Utc).Day);
    }

    [Fact]
    public void MixedDatesOrStatesNeverShareADayLabel()
    {
        var slots = OperationsReturn.ForHeader(Fleet([Sub(1, OperationalState.Underway),
            Sub(2, OperationalState.Underway), Sub(3, OperationalState.Idle)],
            [Now.AddHours(2), Now.AddDays(1), DateTimeOffset.MinValue]));
        var mixed = OperationsReturn.HeaderLabels(slots[..2], OperationsTimeMode.LocalReturn, Now, TimeZoneInfo.Utc);
        Assert.Empty(mixed.Day);
        Assert.Equal(["Today 14:00", "Tomorrow 12:00"], mixed.Slots);
        var idle = OperationsReturn.HeaderLabels(slots[1..], OperationsTimeMode.LocalReturn, Now, TimeZoneInfo.Utc);
        Assert.Empty(idle.Day);
        Assert.Equal(["Tomorrow 12:00", "Idle"], idle.Slots);
    }

    [Fact]
    public void HeaderKeepsRankOrderAndDistinguishesReadyIdlePausedAndNextDayReturns()
    {
        var fleet = Fleet(
            [Sub(3, OperationalState.Idle, EffectiveSubmarineRole.Paused), Sub(4, OperationalState.Underway),
                Sub(1, OperationalState.ReadyToCollect), Sub(2, OperationalState.Idle)],
            [DateTimeOffset.MinValue, Now.AddHours(13), Now.AddMinutes(-2), DateTimeOffset.MinValue]);
        var slots = OperationsReturn.ForHeader(fleet);
        Assert.Equal(["Ready", "Idle", "Paused", "13h 0m"], slots.Select(s => s.TimeLeftLabel(Now)));
        Assert.Equal(["Ready", "Idle", "Paused", "Tomorrow 01:00"], OperationsReturn.ForHeader(
            fleet with { Submarines = fleet.Submarines.Reverse().ToArray() }).Select(s => s.LocalReturnLabel(Now, TimeZoneInfo.Utc)));
    }

    [Theory]
    [InlineData(0, 0, 1, "<1m")]
    [InlineData(0, 0, 59, "<1m")]
    [InlineData(0, 1, 0, "1m")]
    [InlineData(0, 45, 59, "45m")]
    [InlineData(0, 59, 59, "59m")]
    [InlineData(1, 0, 0, "1h 0m")]
    [InlineData(23, 23, 0, "23h 23m")]
    [InlineData(24, 0, 0, "24h 0m")]
    [InlineData(30, 45, 59, "30h 45m")]
    public void TimeLeftUsesTotalHoursAndWholeRemainingMinutes(int hours, int minutes, int seconds, string expected)
    {
        var fleet = Fleet([Sub(1, OperationalState.Underway)], [Now.AddHours(hours).AddMinutes(minutes).AddSeconds(seconds)]);
        Assert.Equal(expected, Assert.Single(OperationsReturn.ForHeader(fleet)).TimeLeftLabel(Now));
    }

    [Fact]
    public void ReturnClockUsesTheSelectedLocalCalendarDay()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");
        var now = new DateTimeOffset(2026, 9, 5, 16, 0, 0, TimeSpan.Zero); // Saturday, 18:00 in Paris.
        var fleet = Fleet(Enumerable.Range(1, 4).Select(id => Sub(id, OperationalState.Underway)).ToArray(),
            [now.AddMinutes(20), now.AddHours(6).AddMinutes(44), now.AddHours(8).AddMinutes(44),
                now.AddHours(32).AddMinutes(44)]);
        Assert.Equal(["Today 18:20", "Tomorrow 00:44", "Tomorrow 02:44", "Mon 02:44"],
            OperationsReturn.ForHeader(fleet).Select(row => row.LocalReturnLabel(now, zone)));
    }

    [Fact]
    public void SpringClockChangeSkipsAnHourWithoutAddingTimeToTheCountdown()
    {
        var now = new DateTimeOffset(2026, 3, 29, 0, 30, 0, TimeSpan.Zero);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");
        var fleet = Fleet([Sub(1, OperationalState.Underway)], [now.AddMinutes(45)]);
        var row = Assert.Single(OperationsReturn.ForHeader(fleet));
        Assert.Equal("Today 03:15", row.LocalReturnLabel(now, zone));
        Assert.Equal("45m", row.TimeLeftLabel(now));
    }

    [Fact]
    public void ReturnLabelsShowActivePausedVoyagesButNeverInventTimesForReadyOrSyncingSubs()
    {
        var fleet = Fleet(
            [Sub(1, OperationalState.Underway, EffectiveSubmarineRole.Paused), Sub(2, OperationalState.ReadyToCollect),
                Sub(3, OperationalState.Syncing), Sub(4, OperationalState.Syncing)],
            [Now.AddMinutes(45), Now.AddHours(1), Now.AddMinutes(-1), DateTimeOffset.MinValue]);
        var slots = OperationsReturn.ForHeader(fleet);
        Assert.Equal(["45m", "Ready", "Syncing", "Syncing"], slots.Select(s => s.TimeLeftLabel(Now)));
        Assert.Equal(["Today 12:45", "Ready", "Syncing", "Syncing"], slots.Select(s => s.LocalReturnLabel(Now, TimeZoneInfo.Utc)));
    }

    [Fact]
    public void KnownSyncingReturnShowsADateBeyondTheCurrentWeekAndExpiresAtTheExactInstant()
    {
        var at = Now.AddDays(7);
        var fleet = Fleet([Sub(1, OperationalState.Syncing)], [at]);
        var row = Assert.Single(OperationsReturn.ForHeader(fleet));
        Assert.Equal("13 Sep 12:00", row.LocalReturnLabel(Now, TimeZoneInfo.Utc));
        Assert.Equal("<1m", row.TimeLeftLabel(at.AddTicks(-1)));
        Assert.Equal("Syncing", row.TimeLeftLabel(at));
        Assert.Equal("Syncing", row.LocalReturnLabel(at, TimeZoneInfo.Utc));
    }

    [Fact]
    public void AgendaInterleavesFleetsWithoutMergingSimultaneousOrPausedArrivals()
    {
        var first = Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Syncing),
                Sub(3, OperationalState.Underway, EffectiveSubmarineRole.Paused), Sub(4, OperationalState.ReadyToCollect)],
            [Now.AddHours(3), Now.AddHours(1), Now.AddHours(3), Now.AddMinutes(-10)]);
        var second = Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Underway),
                Sub(3, OperationalState.Underway), Sub(4, OperationalState.Syncing)],
            [Now.AddHours(2), Now.AddHours(4), Now.AddHours(5), DateTimeOffset.MinValue], 2);

        var rows = OperationsReturn.Agenda([second, first], Now, ReturnWindow).Upcoming;
        Assert.Equal([2L, 1L, 1L, 3L, 2L], rows.Select(r => r.Submarine.SubmarineId));
        Assert.Equal([first.State, second.State, first.State, first.State, second.State], rows.Select(r => r.Fleet));
        Assert.Equal([1d, 2d, 3d, 3d, 4d], rows.Select(r => (r.ReturnAtUtc!.Value - Now).TotalHours));
        Assert.All(rows, row => Assert.True(OperationsAttentionSummary.MatchesSubmarine(
            row.Submarine, row.Fleet, OperationsAttentionFilter.ReturningSoon, Now, ReturnWindow)));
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
        var fuelByFc = new Dictionary<string, FleetFuelPresentation> { [fleet.FcIdKey] = fuel };

        var before = Now.AddTicks(-1);
        var underway = FleetPresentationBuilder.Create(fleet, null, settings, catalog, before, assignments);
        Assert.Equal(OperationalState.Syncing, Assert.Single(underway.Submarines).State);
        Assert.Single(OperationsReturn.Agenda([underway], before, ReturnWindow).Upcoming);
        Assert.Equal(new OperationsAttentionSummary(0, 1, 0, 0),
            OperationsAttentionSummary.Create([underway], fuelByFc, before, ReturnWindow));

        foreach (var now in new[] { Now, Now.AddTicks(1) })
        {
            var due = FleetPresentationBuilder.Create(fleet, null, settings, catalog, now, assignments);
            var sub = Assert.Single(due.Submarines);
            Assert.Equal(OperationalState.ReturnDue, sub.State);
            Assert.True(sub.NeedsImmediateAction);
            Assert.Equal(now, sub.NextActionAtUtc);
            Assert.Null(due.EarliestFutureReturnAtUtc);
            Assert.Equal(RecommendedAction.CheckWorkshop, sub.Action);
            var agenda = OperationsReturn.Agenda([due], now, ReturnWindow);
            Assert.Empty(agenda.Upcoming);
            Assert.Equal(sub, Assert.Single(agenda.Ready).Submarine);
            Assert.True(OperationsAttentionSummary.MatchesFleet(due, fuel, OperationsAttentionFilter.Collect, now, ReturnWindow));
            var counts = OperationsAttentionSummary.Create([due], fuelByFc, now, ReturnWindow);
            Assert.Equal((1, 1, 0), (counts.Collect, counts.CheckWorkshopCount, counts.ReturningSoon));
            var summary = CurrentVoyageProgressFormatter.CreateForFc(due.Submarines);
            Assert.Equal("1 due · check workshop", summary.HeaderLabel);
            var slot = Assert.Single(OperationsReturn.ForHeader(due));
            Assert.Equal("Check workshop", slot.TimeLeftLabel(now));
            Assert.Equal("Check workshop", slot.LocalReturnLabel(now, TimeZoneInfo.Utc));
            Assert.Equal("Check workshop", OperationsFcHeaderPresentation.Create(due, now).Attention);
            Assert.Equal("Check workshop", CompactOperationalStatePresentation.Create(sub, now).Label);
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
        Assert.Equal(0, OperationsAttentionSummary.Create([idle], fuelByFc, Now, ReturnWindow).Collect);
    }

    [Fact]
    public void AgendaKeepsRepeatedLocalTimesInRealReturnOrder()
    {
        var now = new DateTimeOffset(2026, 10, 25, 0, 0, 0, TimeSpan.Zero);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris");
        var fleet = Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Underway)],
            [now.AddMinutes(90), now.AddMinutes(30)]);
        var rows = OperationsReturn.Agenda([fleet], now, ReturnWindow).Upcoming;
        Assert.Equal(["Today 02:30", "Today 02:30"], rows.Select(row => row.LocalReturnLabel(now, zone)));
        Assert.Equal(["30m", "1h 30m"], rows.Select(row => row.TimeLeftLabel(now)));
        Assert.Equal([2L, 1L], rows.Select(row => row.Submarine.SubmarineId));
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
        var outbound = Assert.Single(OperationsReturn.Agenda([underway], before, ReturnWindow).Upcoming).Submarine;
        Assert.Equal(beforeReturn, outbound.Action);
        Assert.False(outbound.NeedsImmediateAction);
        Assert.Equal(Now, outbound.NextActionAtUtc);
        Assert.Equal(tracked.CurrentRoute, outbound.DisplayedRoute);
        Assert.Empty(outbound.RecommendedNextRoute);

        var returned = FleetPresentationBuilder.Create(fleet, null, settings, catalog, Now, assignments);
        var due = Assert.Single(OperationsReturn.Agenda([returned], Now, ReturnWindow).Ready).Submarine;
        Assert.Equal(1, returned.ImmediateActionCount);
        Assert.Equal(RecommendedAction.CollectOnly, due.Action);
        var row = CompactSubmarinePresentation.Create(due, tracked, Plan());
        Assert.Equal("Collect only", row.ActionLabel);
        if (assignment == SubmarineAssignment.Paused) Assert.Contains("Paused", row.Status);
        Assert.Equal(tracked.CurrentRoute, row.CurrentRoute);
        Assert.Empty(row.NextRoute);
        Assert.Contains("Collect this return", CompactOperationalStatePresentation.Create(due, Now).Tooltip);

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
        var summary = OperationsAttentionSummary.Create([fleet], new Dictionary<string, FleetFuelPresentation> { [fleet.State.FcIdKey] = fuel }, Now, ReturnWindow);
        Assert.Equal(new OperationsAttentionSummary(1, 1, 1, 0), summary);
        Assert.True(OperationsAttentionSummary.MatchesFleet(fleet, fuel, OperationsAttentionFilter.Collect, Now, ReturnWindow));
        Assert.Equal(3, fleet.Submarines.Count);
        Assert.False(OperationsAttentionSummary.MatchesSubmarine(syncing, fleet.State, OperationsAttentionFilter.Collect, Now, ReturnWindow));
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
        bool Matches(DateTimeOffset returned) => OperationsAttentionSummary.MatchesSubmarine(
            sub, Fleet([sub], [returned]).State, OperationsAttentionFilter.ReturningSoon, Now, window);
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
        Assert.True(OperationsAttentionSummary.MatchesSubmarine(sub, Fleet([sub], [boundary]).State,
            OperationsAttentionFilter.ReturningSoon, now, ReturnWindow));
        Assert.False(OperationsAttentionSummary.MatchesSubmarine(sub, Fleet([sub], [boundary.AddTicks(1)]).State,
            OperationsAttentionFilter.ReturningSoon, now, ReturnWindow));
    }

    [Fact]
    public void ReturningSoonPreservesPausedAndSyncingVoyagesAndExcludesCollectibleOrMissingReturns()
    {
        var paused = Sub(1, OperationalState.Underway, EffectiveSubmarineRole.Paused);
        var syncing = Sub(2, OperationalState.Syncing);
        var collectible = Sub(3, OperationalState.ReadyToCollect);
        var unknown = Sub(4, OperationalState.Syncing);
        var missing = Sub(5, OperationalState.Syncing);
        // Even inconsistent tracker data must not count a collectible submarine in both counters.
        var fleet = Fleet([paused, syncing, collectible, unknown],
            [Now.AddHours(1), Now.AddHours(2), Now.AddHours(3), DateTimeOffset.MinValue]);
        fleet = fleet with { Submarines = [paused, syncing, collectible, unknown, missing] };
        Assert.Equal([true, true, false, false, false], fleet.Submarines.Select(sub =>
            OperationsAttentionSummary.MatchesSubmarine(sub, fleet.State, OperationsAttentionFilter.ReturningSoon, Now, ReturnWindow)));
        var fuel = new Dictionary<string, FleetFuelPresentation> { [fleet.State.FcIdKey] = Fuel(FuelRunwayStatus.Healthy) };
        var summary = OperationsAttentionSummary.Create([fleet], fuel, Now, ReturnWindow);
        Assert.Equal(2, summary.ReturningSoon);
        Assert.Equal(1, summary.Collect);
    }

    [Fact]
    public void DailyRoutesDoNotAllNeedAttentionInTheDefaultWindow()
    {
        var fleet = Fleet(Enumerable.Range(1, 4).Select(id => Sub(id, OperationalState.Underway)).ToArray(),
            [Now.AddHours(5), Now.AddHours(12), Now.AddHours(23), Now.AddHours(24)]);
        var fuel = new Dictionary<string, FleetFuelPresentation> { [fleet.State.FcIdKey] = Fuel(FuelRunwayStatus.Healthy) };
        Assert.Equal(0, OperationsAttentionSummary.Create([fleet], fuel, Now,
            TimeSpan.FromHours(OperationsReturnWindowPreferences.DefaultHours)).ReturningSoon);
        Assert.Equal(4, OperationsAttentionSummary.Create([fleet], fuel, Now, TimeSpan.FromHours(24)).ReturningSoon);
    }

    [Fact]
    public void ReturnCountsFleetFilteringAndHighlightsAgreeAsWindowAndTimeChange()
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
        var fuel = fleets.ToDictionary(fc => fc.State.FcIdKey, _ => Fuel(FuelRunwayStatus.Healthy));

        void Check(FcOperationalProjection[] displayed, DateTimeOffset now, int hours, int expectedSubs, int expectedFleets)
        {
            var window = TimeSpan.FromHours(hours);
            var summary = OperationsAttentionSummary.Create(displayed, fuel, now, window);
            var filtered = displayed.Where(fc => OperationsAttentionSummary.MatchesFleet(fc, fuel[fc.State.FcIdKey],
                OperationsAttentionFilter.ReturningSoon, now, window)).ToArray();
            var highlighted = filtered.Sum(fc => fc.Submarines.Count(sub => OperationsAttentionSummary.MatchesSubmarine(
                sub, fc.State, OperationsAttentionFilter.ReturningSoon, now, window)));
            Assert.Equal(expectedSubs, summary.ReturningSoon);
            Assert.Equal(expectedSubs, highlighted);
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
        var fuel = fleets.ToDictionary(fc => fc.State.FcIdKey, _ => Fuel(FuelRunwayStatus.Healthy));

        var farming = FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Farming, "").ToArray();
        var selected = Assert.Single(farming);
        Assert.Equal("01", selected.State.FcIdKey);
        Assert.Equal(new FcRoleSummary(1, 1, 0), selected.RoleSummary);
        Assert.Equal(2, OperationsAttentionSummary.Create(farming, fuel, Now, ReturnWindow).Collect);

        var both = FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Leveling, "").ToArray();
        Assert.Equal(["02", "01"], both.Select(fc => fc.State.FcIdKey));
        Assert.Equal(3, OperationsAttentionSummary.Create(both, fuel, Now, ReturnWindow).Collect);
        var searched = FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Leveling, "odin").ToArray();
        Assert.Equal("02", Assert.Single(searched).State.FcIdKey);
        Assert.Equal(1, OperationsAttentionSummary.Create(searched, fuel, Now, ReturnWindow).Collect);
        Assert.Empty(FleetPresentationFiltering.MatchingFleets(fleets, FleetMode.Farming, "odin"));
    }

    [Fact]
    public void AgendaCanShowOnlyReadyReturnsAndCarriesSimultaneousArrivalsAcrossTheDeadline()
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
        var upcoming = OperationsReturn.Agenda(Project(before), before, ReturnWindow);
        Assert.Empty(upcoming.Ready);
        Assert.Equal([("01", 1L), ("01", 2L), ("02", 1L)],
            upcoming.Upcoming.Select(row => (row.Fleet.FcIdKey, row.Submarine.SubmarineId)));
        Assert.Equal(("Soon · <1m", "Today 12:00"),
            upcoming.Upcoming[0].AgendaTimes(OperationsTimeMode.TimeLeft, before, TimeZoneInfo.Utc));
        Assert.Equal(("Today 12:00", "Soon · <1m"),
            upcoming.Upcoming[0].AgendaTimes(OperationsTimeMode.LocalReturn, before, TimeZoneInfo.Utc));

        var ready = OperationsReturn.Agenda(Project(Now), Now, ReturnWindow);
        Assert.Empty(ready.Upcoming);
        Assert.Equal(upcoming.Upcoming.Select(row => (row.Fleet.FcIdKey, row.Submarine.SubmarineId)),
            ready.Ready.Select(row => (row.Fleet.FcIdKey, row.Submarine.SubmarineId)));
        Assert.Equal(EffectiveSubmarineRole.Paused, ready.Ready[1].Submarine.EffectiveRole);
        Assert.Equal("Ready", ready.Ready[0].AgendaTimes(OperationsTimeMode.TimeLeft, Now, TimeZoneInfo.Utc).Primary);
        Assert.Equal("Check workshop", ready.Ready[2].AgendaTimes(OperationsTimeMode.TimeLeft, Now, TimeZoneInfo.Utc).Primary);
        Assert.Equal("Check workshop", ready.Ready[2].AgendaTimes(OperationsTimeMode.LocalReturn, Now, TimeZoneInfo.Utc).Secondary);
    }

    [Fact]
    public void AgendaUsesOnlyMatchingFleetsWithCollectibleOrUpcomingTrips()
    {
        var matched = Fleet([Sub(1, OperationalState.ReadyToCollect), Sub(2, OperationalState.Underway),
            Sub(3, OperationalState.Underway), Sub(4, OperationalState.Idle)],
            [Now.AddDays(-1), Now + ReturnWindow, (Now + ReturnWindow).AddTicks(1), DateTimeOffset.MinValue])
            with { RoleSummary = new(0, 4, 0) };
        var excluded = Fleet([Sub(1, OperationalState.ReadyToCollect)], [Now], 2) with { RoleSummary = new(1, 0, 0) };
        var scope = FleetPresentationFiltering.MatchingFleets([excluded, matched], FleetMode.Farming, "");
        var agenda = OperationsReturn.Agenda(scope, Now, ReturnWindow);
        Assert.Equal(matched.State.FcIdKey, Assert.Single(agenda.Ready).Fleet.FcIdKey);
        Assert.Equal(2, Assert.Single(agenda.Upcoming).Submarine.SubmarineId);
    }

    [Theory]
    [InlineData(1530, 1.5f, 1)]
    [InlineData(1270, 1f, 1)]
    [InlineData(780, 1f, 1)]
    [InlineData(780, 1.5f, 2)]
    [InlineData(530, 1f, 2)]
    [InlineData(340, 1f, 3)]
    [InlineData(340, 1.5f, 3)]
    public void AgendaKeepsEveryFieldInTheSameGridForBothDensities(float width, float scale, int lines)
    {
        var lineHeight = 17.5f * scale;
        var compact = AgendaRowLayout.Measure(width, lineHeight, 2f * scale, scale);
        var regular = AgendaRowLayout.Measure(width, lineHeight, 4f * scale, scale);
        Assert.Equal(lines, compact.Lines);
        Assert.True(compact.Height >= lines * lineHeight);
        Assert.True(regular.Height > compact.Height);
        var cells = Enumerable.Range(0, 6).Select(compact.Cell).ToArray();
        Assert.Equal(cells, Enumerable.Range(0, 6).Select(regular.Cell).ToArray());
        for (var line = 0; line < lines; line++)
        {
            var row = cells.Where(cell => cell.Line == line).ToArray();
            Assert.Equal(6 / lines, row.Length);
            var x = compact.Gutter;
            foreach (var cell in row)
            {
                Assert.Equal(x, cell.Offset);
                Assert.True(cell.Width > 0);
                x += cell.Width;
            }
            Assert.InRange(x, width - 1f, width);
        }
    }

    [Fact]
    public void AgendaSeparatesBothClocksAndOnlyMarksReturnsWithinOneHourAsSoon()
    {
        var now = new DateTimeOffset(2026, 12, 13, 13, 35, 0, TimeSpan.Zero);
        var sub = Sub(1, OperationalState.Underway);
        var fc = Fleet([sub], [now.AddHours(1)]).State;
        (string, string) Times(int minutes) => new OperationsReturn(fc, sub, now.AddMinutes(minutes))
            .AgendaTimes(OperationsTimeMode.TimeLeft, now, TimeZoneInfo.Utc);
        Assert.Equal(("Soon · 1h 0m", "Today 14:35"), Times(60));
        Assert.Equal(("1h 1m", "Today 14:36"), Times(61));
        Assert.Equal(("14h 56m", "Tomorrow 04:31"), Times(14 * 60 + 56));
        Assert.Equal(("14h 58m", "Tomorrow 04:33"), Times(14 * 60 + 58));
        Assert.Equal(("15h 2m", "Tomorrow 04:37"), Times(15 * 60 + 2));
        Assert.Equal(("15h 4m", "Tomorrow 04:39"), Times(15 * 60 + 4));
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
        Assert.Equal("1d", leveling.TargetLabel("1d"));
        var farming = Project(SubmarineAssignment.Farming);
        Assert.Equal(new FcRoleSummary(1, 1, 0), farming.RoleSummary);
        Assert.Equal("Farming", farming.Submarines[0].AssignmentLabel);
        Assert.Equal(RoutePurpose.Farming, farming.Submarines[0].RoutePurpose);
        Assert.Contains("0/1 leveling", OperationsCompletionPresentation.Create(farming).Label);
        var paused = Project(SubmarineAssignment.Paused);
        Assert.Equal("Paused", paused.Submarines[0].AssignmentLabel);
        foreach (var sub in new[] { farming.Submarines[0], paused.Submarines[0] })
        {
            Assert.Equal(OperationalState.Underway, sub.State);
            Assert.Equal(leveling.NextActionAtUtc, sub.NextActionAtUtc);
            Assert.Equal(leveling.DisplayedRoute, sub.DisplayedRoute);
            Assert.Empty(sub.RecommendedNextRoute);
            Assert.Null(sub.TargetEtaAtUtc);
            Assert.Equal("Excluded from leveling", sub.TargetLabel("1d"));
            Assert.Equal("Excluded from leveling", (sub with { Rank = 100 }).TargetLabel(null));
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
        var fuel = new Dictionary<string, FleetFuelPresentation> { [fleet.State.FcIdKey] = stale };
        Assert.Equal(1, OperationsAttentionSummary.Create([fleet], fuel, Now, ReturnWindow).CheckStock);
        Assert.True(OperationsAttentionSummary.MatchesFleet(fleet, stale, OperationsAttentionFilter.CheckStock, Now, ReturnWindow));
        var fresh = Fuel(FuelRunwayStatus.Healthy);
        fuel[fleet.State.FcIdKey] = fresh;
        Assert.Equal(0, OperationsAttentionSummary.Create([fleet], fuel, Now, ReturnWindow).CheckStock);
        Assert.False(OperationsAttentionSummary.MatchesFleet(fleet, fresh, OperationsAttentionFilter.CheckStock, Now, ReturnWindow));
        Assert.True(Fuel(FuelRunwayStatus.Critical).LowFuel);
        Assert.False((missing with { Routes = [] }).NeedsSetup);
        Assert.False((Fuel(FuelRunwayStatus.Critical) with { Routes = [] }).LowFuel);
    }

    [Fact]
    public void CompactFuelDeadlineIncludesYearWithWeekdayMonthAndTime()
    {
        var localDeadline = new DateTime(2027, 12, 24, 18, 14, 0, DateTimeKind.Unspecified);
        var deadline = new DateTimeOffset(localDeadline, TimeZoneInfo.Local.GetUtcOffset(localDeadline));

        var formatted = FuelDeadlinePresentation.FormatCompact(deadline, CultureInfo.InvariantCulture);

        Assert.Equal("Fri 24 Dec 2027 18:14", formatted);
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

    private static SubmarineOperationalProjection Sub(long id, OperationalState state,
        EffectiveSubmarineRole role = EffectiveSubmarineRole.Farming)
        => new(id, $"Sub {id}", 90, 90, state, state.ToString(), RecommendedAction.None, false,
            Now, [1, 2], [2, 3], RoutePurpose.Farming, 100, 90, null, 0, null, []) { EffectiveRole = role };

    private static SubmarineState Tracked(long id, DateTimeOffset returned)
        => new([1], id, $"Sub {id}", 90, 0, 100, SubmarineBuildParts.Empty, returned, [1, 2], true, []);

    private static FcOperationalProjection Fleet(SubmarineOperationalProjection[] subs, DateTimeOffset[] returns, byte id = 1)
        => new(new FcState([id], "TEST", "World", new HashSet<uint>(), new HashSet<uint>(),
            subs.Select((sub, i) => Tracked(sub.SubmarineId, returns[i])).ToArray()), null, 90, FleetMode.Farming, subs, null, null, null);

    private static ResolvedFuelStock Stock() => new(1000, FuelStockSourceKind.Manual, null, null, null, null, false, null);
    private static FarmingRoutePlan Plan() => new(1, "Sub 1", FarmingRouteSource.CurrentTrackerRoute, [1, 2],
        new("SSSS", null), new(10, true, []), TimeSpan.FromDays(1), []);
    private static FuelRunwayForecast Forecast(FuelRunwayStatus status) => new(1000, null, FuelStockSourceKind.Manual,
        FuelStockUsability.Current, 10, 10, 40, 99, Now.AddDays(20), TimeSpan.FromDays(20), status, []);
    private static FleetFuelPresentation Fuel(FuelRunwayStatus status) => new(Stock(), [Plan()], [], Forecast(status));
}
