using SubmarineEtaPlanner.Planner;
using Xunit;
using static SubmarineEtaPlanner.Tests.CompactInterfaceTests;

namespace SubmarineEtaPlanner.Tests;

public sealed class FleetVisitTests
{
    private static readonly DateTimeOffset InPort = DateTimeOffset.MinValue;

    private static SubmarineOperationalProjection Idle(long id) => Sub(id, OperationalState.Idle) with { NeedsImmediateAction = true };

    // Every submarine gets a usable farming route unless a test leaves it out.
    private static FleetFuelPresentation Routes(params long[] ids)
        => CompactInterfaceTests.Fuel(FuelRunwayStatus.Healthy) with { Routes = ids.Select(id => Plan() with { SubmarineId = id }).ToArray() };

    [Fact]
    public void SlotsPutWorkFirstThenTheNextReturnThenTheRest()
    {
        var visit = Visit(Fleet(
            [Sub(1, OperationalState.Idle, EffectiveSubmarineRole.Paused), Sub(2, OperationalState.Underway), Sub(3, OperationalState.Underway),
                Idle(4), Sub(5, OperationalState.ReadyToCollect), Sub(6, OperationalState.Syncing)],
            [InPort, Now.AddHours(9), Now.AddHours(2), InPort, Now.AddMinutes(-5), Now.AddMinutes(-1)]), Routes(4, 5));

        Assert.Equal([VisitSlotKind.Ready, VisitSlotKind.Send, VisitSlotKind.Underway, VisitSlotKind.Underway, VisitSlotKind.Syncing, VisitSlotKind.Paused],
            visit.Slots.Select(slot => slot.Kind));
        Assert.Equal([5L, 4L, 3L, 2L, 6L, 1L], visit.Slots.Select(slot => slot.Submarine.SubmarineId));
        Assert.Equal(2, visit.ReadyCount);
        Assert.Equal((Now.AddHours(2), Now.AddHours(9)), (visit.NextReturnAtUtc, visit.LastReturnAtUtc));
    }

    [Fact]
    public void GroupsFollowTheNextActionAndPinsNeverLeaveTheirGroup()
    {
        FleetVisit Of(string tag, byte id, params double[] hours)
        {
            var fleet = Fleet(hours.Select((hour, index) => Sub(index + 1, hour <= 0 ? OperationalState.ReadyToCollect : OperationalState.Underway)).ToArray(),
                hours.Select(hour => Now.AddHours(hour)).ToArray(), id);
            return Visit(fleet with { State = fleet.State with { FreeCompanyTag = tag } });
        }
        var idle = Visit(Fleet([Sub(1, OperationalState.Idle, EffectiveSubmarineRole.Paused)], [InPort], 9));
        FleetVisit[] visits = [Of("PIN", 1, 12), Of("LATE", 2, 6), Of("ONE", 3, -1, 8), Of("TWO", 4, -1, 0, 9), Of("SOON", 5, 3), Of("NEXT", 6, 1), idle];

        var groups = FleetVisit.GroupByAction(visits, Now, ReturnWindow, visit => visit.Fleet.State.FreeCompanyTag == "PIN");

        Assert.Equal([FleetVisitGroup.ReadyNow, FleetVisitGroup.Soon, FleetVisitGroup.Later, FleetVisitGroup.NothingUnderway], groups.Select(group => group.Group));
        // Two submarines are worth more than one, then the next one back.
        Assert.Equal(["TWO", "ONE"], groups[0].Visits.Select(visit => visit.Fleet.State.FreeCompanyTag));
        Assert.Equal(["NEXT", "SOON"], groups[1].Visits.Select(visit => visit.Fleet.State.FreeCompanyTag));
        // The pin outranks an earlier return, but only among the later ones.
        Assert.Equal(["PIN", "LATE"], groups[2].Visits.Select(visit => visit.Fleet.State.FreeCompanyTag));
        Assert.Equal(visits.Length, groups.Sum(group => group.Visits.Length));
    }

    [Fact]
    public void InstructionNamesTheCharacterAndEveryStepInOrder()
    {
        var mira = new FleetCharacter("Mira Saltmere", FleetCharacterSource.FuelHolder);
        var fleet = Fleet([Sub(1, OperationalState.ReadyToCollect), Sub(2, OperationalState.ReadyToCollect), Sub(3, OperationalState.Underway)],
            [Now.AddHours(-1), Now.AddMinutes(-1), Now.AddHours(2).AddMinutes(11)]);
        Assert.Equal("Log in as Mira Saltmere: collect and resend 2. The next one is back in 2h 11m.",
            Visit(fleet, Routes(1, 2, 3), character: mira).Instruction(Now, TimeZoneInfo.Utc));

        var mixed = Fleet(
            [Sub(1, OperationalState.ReadyToCollect), Sub(2, OperationalState.ReadyToCollect) with { Action = RecommendedAction.CollectOnly },
                Idle(3), Idle(4), Sub(5, OperationalState.ReturnDue) with { NeedsImmediateAction = true }],
            [Now.AddHours(-1), Now.AddHours(-1), InPort, InPort, Now.AddHours(-1)]);
        Assert.Equal("Log in: collect and resend 1, collect 1, send 1, choose a route for 1 and check 1 in the workshop.",
            Visit(mixed, Routes(1, 2, 3, 5)).Instruction(Now, TimeZoneInfo.Utc));
    }

    [Fact]
    public void InstructionSaysHowLongToWaitWhenThereIsNothingToDo()
    {
        var fleet = Fleet([Sub(1, OperationalState.Underway), Sub(2, OperationalState.Underway)], [Now.AddHours(5), Now.AddHours(20)]);
        Assert.Equal("Nothing to do until 17:00. The last one is back Mon 08:00.", Visit(fleet).Instruction(Now, TimeZoneInfo.Utc));
        Assert.Equal("Nothing to do until 17:00.", Visit(Fleet([Sub(1, OperationalState.Underway)], [Now.AddHours(5)])).Instruction(Now, TimeZoneInfo.Utc));
        Assert.Equal("Nothing is under way.", Visit(Fleet([Sub(1, OperationalState.Idle, EffectiveSubmarineRole.Paused)], [InPort])).Instruction(Now, TimeZoneInfo.Utc));
        var all = Fleet([Sub(1, OperationalState.ReadyToCollect), Sub(2, OperationalState.ReadyToCollect)], [Now, Now]);
        Assert.Equal("Log in: collect and resend all 2.", Visit(all, Routes(1, 2)).Instruction(Now, TimeZoneInfo.Utc));
    }

    [Fact]
    public void AReturnWithoutAUsableRouteIsStillReadyToCollect()
    {
        var fleet = Fleet([Sub(1, OperationalState.ReadyToCollect), Idle(2)], [Now.AddHours(-1), InPort]);
        var visit = Visit(fleet, Routes());
        Assert.Equal([VisitSlotKind.Ready, VisitSlotKind.ChooseRoute], visit.Slots.Select(slot => slot.Kind));
        Assert.False(visit.Slots[0].Resends);
        Assert.Equal("Log in: collect 1 and choose a route for 1.", visit.Instruction(Now, TimeZoneInfo.Utc));
    }

    [Fact]
    public void CharacterIsTheFuelHolderThenTheOneWithTheSubmarinesThenTheMostRecentlySeen()
    {
        CharacterFuelObservation Tanks(string name, ulong fc, int hour) => new(1, fc, name, "World", 100, Now.AddHours(hour), false);
        CharacterGilObservation Wallet(string name, ulong fc, int hour) => new(1, fc, name, "World", 100, Now.AddHours(hour), false);
        CharacterFuelObservation[] tanks = [Tanks("Old", 7, -9), Tanks("Recent", 7, -1), Tanks("Other FC", 8, 0), Tanks("No FC", 0, 0)];
        CharacterGilObservation[] wallets = [Wallet("Wallet", 7, 0), Wallet("Only wallet", 9, -5)];
        var holder = Stock() with { CharacterName = "Holder" };

        FcState Fc(ulong? id, string? seen = null) => new([1], "TEST", "World", new HashSet<uint>(), new HashSet<uint>(), []) { GameFreeCompanyId = id, LastCharacterName = seen };
        Assert.Equal(new FleetCharacter("Holder", FleetCharacterSource.FuelHolder), FleetCharacter.Resolve(Fc(7, "Tracked"), holder, tanks, wallets));
        Assert.Equal(new FleetCharacter("Tracked", FleetCharacterSource.SubmarineTracker), FleetCharacter.Resolve(Fc(7, "Tracked"), Stock(), tanks, wallets));
        Assert.Equal(new FleetCharacter("Recent", FleetCharacterSource.LastSeen), FleetCharacter.Resolve(Fc(7), Stock(), tanks, wallets));
        Assert.Equal(new FleetCharacter("Only wallet", FleetCharacterSource.LastSeen), FleetCharacter.Resolve(Fc(9), Stock(), tanks, wallets));
        Assert.Null(FleetCharacter.Resolve(Fc(10), Stock(), tanks, wallets));
        // An FC the tracker has not matched to the game must not borrow a character without an FC. Its own name is fine.
        Assert.Null(FleetCharacter.Resolve(Fc(null), Stock(), tanks, wallets));
        Assert.Null(FleetCharacter.Resolve(Fc(0), Stock(), tanks, wallets));
        Assert.Equal("Recent", FleetCharacter.Resolve(Fc(null, "Recent"), Stock(), tanks, wallets)?.Name);
    }

    [Fact]
    public void TrackerNameOfSomeoneWhoLeftIsNotUsed()
    {
        var fc = new FcState([1], "TEST", "Cactuar", new HashSet<uint>(), new HashSet<uint>(), []) { GameFreeCompanyId = 7, LastCharacterName = "Mira Saltmere" };
        CharacterFuelObservation Tanks(ulong seenIn, int hour, string world = "Cactuar", string name = "Mira Saltmere") => new(1, seenIn, name, world, 100, Now.AddHours(hour), false);
        CharacterGilObservation Wallet(ulong? seenIn, int hour, string world = "Cactuar") => new(1, seenIn, "Mira Saltmere", world, 100, Now.AddHours(hour), false);
        string? Name(CharacterFuelObservation[] tanks, params CharacterGilObservation[] wallets) => FleetCharacter.FromTracker(fc, tanks, wallets);

        Assert.Equal("Mira Saltmere", Name([]));
        Assert.Equal("Mira Saltmere", Name([Tanks(7, -1)]));
        Assert.Null(Name([Tanks(8, -1)]));
        Assert.Null(Name([], Wallet(8, -1)));
        // A wallet with 0 was seen without any FC. Tanks are not recorded then, so theirs still name the old one.
        Assert.Null(Name([], Wallet(0, -1)));
        Assert.Null(Name([Tanks(7, -5)], Wallet(0, -1)));
        Assert.Equal("Mira Saltmere", Name([Tanks(7, -1)], Wallet(0, -5)));
        // The latest record decides, from whichever of the two.
        Assert.Equal("Mira Saltmere", Name([Tanks(8, -5)], Wallet(7, -1)));
        Assert.Null(Name([Tanks(7, -5)], Wallet(8, -1)));
        Assert.Equal("Mira Saltmere", Name([Tanks(7, -1)], Wallet(8, -5)));
        // Without an FC in the record, or with a namesake on another world, nothing says that they left.
        Assert.Equal("Mira Saltmere", Name([], Wallet(null, -1)));
        Assert.Equal("Mira Saltmere", Name([Tanks(8, -1, world: "Siren")], Wallet(8, -1, world: "Siren")));
        Assert.Equal("Mira Saltmere", Name([Tanks(8, -1, name: "Otto Brinefoot")]));

        // Then the next best guess takes over.
        Assert.Equal(new FleetCharacter("Otto Brinefoot", FleetCharacterSource.LastSeen),
            FleetCharacter.Resolve(fc, Stock(), [Tanks(8, -1), Tanks(7, -9, name: "Otto Brinefoot")], []));
        // An older tank record does not bring the name back, whichever way it was found.
        var otto = Tanks(7, -9, name: "Otto Brinefoot") with { CharacterId = 2 };
        Assert.Equal(new FleetCharacter("Otto Brinefoot", FleetCharacterSource.LastSeen), FleetCharacter.Resolve(fc, Stock(), [Tanks(7, -5), otto], [Wallet(0, -1)]));
        Assert.Null(FleetCharacter.Resolve(fc, Stock(), [Tanks(7, -5)], [Wallet(0, -1)]));
        Assert.Equal("Mira Saltmere", FleetCharacter.Resolve(fc, Stock(), [Tanks(7, -5)], [Wallet(null, -1)])?.Name);
    }

    [Fact]
    public void EveryCharacterSaysWhereItsNameComesFrom()
    {
        var reasons = Enum.GetValues<FleetCharacterSource>().Select(source => new FleetCharacter("Mira", source).Reason).ToArray();
        Assert.Equal(3, reasons.Distinct().Count());
        Assert.All(reasons, reason => Assert.Contains("Mira", reason));
        Assert.Equal("Submarine Tracker last saw Mira with these submarines", reasons[(int)FleetCharacterSource.SubmarineTracker]);
    }

    [Fact]
    public void LevelingSummaryGivesTheDateItsRangeAndWhoIsDone()
    {
        SubmarineOperationalProjection Leveler(long id, int rank) => Sub(id, OperationalState.Underway, EffectiveSubmarineRole.Leveling) with { Rank = rank, EffectiveTargetRank = 90 };
        var fleet = Fleet([Leveler(1, 90), Leveler(2, 71), Sub(3, OperationalState.Underway)], [Now.AddHours(1), Now.AddHours(2), Now.AddHours(3)]) with
        {
            EffectiveTargetRank = 90, RoleSummary = new(2, 1, 0),
            CompletionP50AtUtc = Now.AddDays(30), CompletionP10AtUtc = Now.AddDays(28), CompletionP90AtUtc = Now.AddDays(35),
        };
        Assert.Equal("Rank 90 around 6 Oct, likely 4 Oct to 11 Oct. 1 of 2 are there already.", Visit(fleet).LevelingSummary(Now, TimeZoneInfo.Utc));
        Assert.EndsWith(" 1 of 2 are there already. That counts 1 submarine still to be built.",
            Visit(fleet with { NewSubmarines = [new(4, Now, Now.AddDays(30), 9)] }).LevelingSummary(Now, TimeZoneInfo.Utc));
        Assert.Equal("No date for rank 90 yet. 1 of 2 are there already.", Visit(fleet with { CompletionP50AtUtc = null }).LevelingSummary(Now, TimeZoneInfo.Utc));
        Assert.Equal("Rank 90 reached.", Visit(fleet with { Submarines = [Leveler(1, 90), Leveler(2, 95), fleet.Submarines[2]] }).LevelingSummary(Now, TimeZoneInfo.Utc));
        Assert.Null(Visit(fleet with { RoleSummary = new(0, 3, 0) }).LevelingSummary(Now, TimeZoneInfo.Utc));
    }

    [Fact]
    public void StockCheckNeverAsksForAnUnknownCharacter()
    {
        var known = CompactInterfaceTests.Fuel(FuelRunwayStatus.Healthy) with { Stock = Stock() with { Source = FuelStockSourceKind.LastObservedCharacter, CharacterName = "Mira", World = "Shiva" } };
        Assert.Contains("Log in as Mira", known.StockCheckMessage);
        Assert.DoesNotContain("Log in as", CompactInterfaceTests.Fuel(FuelRunwayStatus.Healthy).StockCheckMessage);
    }

    [Fact]
    public void SidebarStatusIsShortAndAlwaysExplained()
    {
        var fc = Fleet([Sub(1, OperationalState.Underway)], [Now.AddHours(1)]).State;
        FcCalculationProgress Progress(FcCalculationStatus status) => new("01", "TEST", status);
        EtaPlannerSnapshot Snapshot(CalculationStatus status = CalculationStatus.Complete, string? reason = null, params FcCalculationStatus[] fcs)
            => new(Now, [fc], [], [], status, reason) { FcProgress = fcs.Select(Progress).ToArray() };
        ForecastStatusPresentation Of(EtaPlannerSnapshot? snapshot, bool tracker = true, bool refreshing = false, string? error = null, bool changed = false)
            => ForecastStatusPresentation.Create(snapshot, tracker, refreshing, error, changed, Now.AddMinutes(5));

        var done = Snapshot(fcs: FcCalculationStatus.Complete);
        var running = Snapshot(fcs: [FcCalculationStatus.Complete, FcCalculationStatus.Calculating, FcCalculationStatus.Queued]) with { IsRunning = true };
        (ForecastStatusPresentation Status, string Label, bool Attention)[] cases =
        [
            (Of(done), "Updated 5m ago", false),
            (Of(done, tracker: false), "Tracker is off", true),
            (Of(done, refreshing: true), "Reading fleets…", false),
            (Of(running, refreshing: true), "Calculating 1/3", false),
            (Of(done, error: "Disk is full."), "Updates paused", true),
            (Of(null), "Loading…", false),
            (Of(done, changed: true), "Updating soon", false),
            (Of(Snapshot() with { FreeCompanies = [] }), "No submarines yet", false),
            (Of(Snapshot()), "No visible FCs", false),
            (Of(Snapshot(fcs: [FcCalculationStatus.AwaitingTrackerUpdate, FcCalculationStatus.Complete])), "Waiting for tracker", false),
            (Of(Snapshot(CalculationStatus.Partial, "Time limit reached.", FcCalculationStatus.TimedOut)), "Partial, 5m ago", false),
        ];
        foreach (var (status, label, attention) in cases)
        {
            Assert.Equal((label, attention), (status.Label, status.NeedsAttention));
            // The sidebar has room for about 20 characters beside the refresh button.
            Assert.True(status.Label.Length <= 20, status.Label);
            Assert.EndsWith(".", status.Detail);
        }
        Assert.Contains("Disk is full.", cases[4].Status.Detail);
        Assert.Contains("Time limit reached.", cases[^1].Status.Detail);
        Assert.StartsWith("1 FC needs", cases[^2].Status.Detail);
    }
}
