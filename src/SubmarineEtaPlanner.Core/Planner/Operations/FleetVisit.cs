namespace SubmarineEtaPlanner.Planner;

internal enum VisitSlotKind { Ready, Send, ChooseRoute, Check, Underway, Paused, Idle, Syncing }

/// <summary>One submarine as a player sees it: something to do now, or the time it is back.</summary>
internal readonly record struct VisitSlot(OperationsReturn Return, VisitSlotKind Kind, CompactSubmarinePresentation Row)
{
    public SubmarineOperationalProjection Submarine => Return.Submarine;

    public bool CanAct => Kind is VisitSlotKind.Ready or VisitSlotKind.Send or VisitSlotKind.ChooseRoute or VisitSlotKind.Check;

    /// <summary>A return that goes straight back out, rather than one that is only collected.</summary>
    public bool Resends => Kind == VisitSlotKind.Ready &&
        Row.Action is RecommendedAction.CollectAndResendFarmingRouteNow or RecommendedAction.CollectThenWaitForTracker;

    public static VisitSlot Create(FcState fleet, SubmarineOperationalProjection sub, FarmingRoutePlan? farming, DateTimeOffset now)
    {
        var tracked = fleet.Submarines.First(item => item.SubmarineId == sub.SubmarineId);
        var arrival = OperationsReturn.Create(fleet, sub);
        var row = CompactSubmarinePresentation.Create(sub, tracked, farming);
        var kind = sub.State switch
        {
            OperationalState.ReturnDue => VisitSlotKind.Check,
            OperationalState.ReadyToCollect => VisitSlotKind.Ready,
            _ when arrival.IsUpcoming(now) => VisitSlotKind.Underway,
            OperationalState.Idle when sub.NeedsImmediateAction => row.Action == RecommendedAction.ChooseFarmingRoute
                ? VisitSlotKind.ChooseRoute : VisitSlotKind.Send,
            OperationalState.Idle => sub.EffectiveRole == EffectiveSubmarineRole.Paused ? VisitSlotKind.Paused : VisitSlotKind.Idle,
            _ => VisitSlotKind.Syncing,
        };
        return new(arrival, kind, row);
    }
}

internal enum FleetVisitGroup { ReadyNow, Soon, Later, NothingUnderway }

internal enum FleetCharacterSource { FuelHolder, SubmarineTracker, LastSeen }

/// <summary>The character to log in with. A best guess unless it is the one that carries the fuel.</summary>
internal sealed record FleetCharacter(string Name, FleetCharacterSource Source)
{
    /// <summary>Why this one, for whoever points at the name.</summary>
    public string Reason => Source switch
    {
        FleetCharacterSource.FuelHolder => $"{Name} carries this FC's fuel",
        FleetCharacterSource.SubmarineTracker => $"Submarine Tracker last saw {Name} with these submarines",
        _ => $"{Name} was last seen in this FC. Choose the fuel holder in FC setup if someone else runs the submarines.",
    };

    public static FleetCharacter? Resolve(FcState fleet, ResolvedFuelStock stock,
        IReadOnlyList<CharacterFuelObservation> fuel, IReadOnlyList<CharacterGilObservation> wallets)
    {
        if (!string.IsNullOrWhiteSpace(stock.CharacterName)) return new(stock.CharacterName, FleetCharacterSource.FuelHolder);
        // Whoever was with the submarines is a better guess than whoever logged in last, maybe only to read mail.
        if (FromTracker(fleet, fuel, wallets) is { } tracked) return new(tracked, FleetCharacterSource.SubmarineTracker);
        if (fleet.GameFreeCompanyId is not > 0) return null;
        var name = fuel.Where(item => item.FreeCompanyId == fleet.GameFreeCompanyId && !string.IsNullOrWhiteSpace(item.CharacterName) && !HasLeft(item))
                .MaxBy(item => item.ObservedAtUtc)?.CharacterName
            ?? wallets.Where(item => item.FreeCompanyId == fleet.GameFreeCompanyId && !string.IsNullOrWhiteSpace(item.CharacterName))
                .MaxBy(item => item.ObservedAtUtc)?.CharacterName;
        return name is null ? null : new(name, FleetCharacterSource.LastSeen);

        // Tanks are only recorded inside an FC, so the wallet is the first to tell that someone is in none.
        bool HasLeft(CharacterFuelObservation tanks) => wallets.Any(item => item.CharacterId == tanks.CharacterId &&
            item.ObservedAtUtc > tanks.ObservedAtUtc && item.FreeCompanyId is { } now && now != tanks.FreeCompanyId);
    }

    /// <summary>SubmarineTracker keeps a name until someone else is with the submarines, so it can be of someone who left.</summary>
    /// <returns>Null without a name, or when this plugin has seen the character in another FC since, or in none.</returns>
    public static string? FromTracker(FcState fleet, IReadOnlyList<CharacterFuelObservation> fuel, IReadOnlyList<CharacterGilObservation> wallets)
    {
        if (fleet.LastCharacterName is not { } name) return null;
        if (fleet.GameFreeCompanyId is not > 0) return name;
        var tanks = fuel.Where(item => item.FreeCompanyId > 0 && Same(item.CharacterName, item.World)).MaxBy(item => item.ObservedAtUtc);
        // A wallet says 0 for a character that is in no FC, and nothing at all while that is unknown.
        var wallet = wallets.Where(item => item.FreeCompanyId is not null && Same(item.CharacterName, item.World)).MaxBy(item => item.ObservedAtUtc);
        var seenIn = wallet is null || tanks?.ObservedAtUtc >= wallet.ObservedAtUtc ? tanks?.FreeCompanyId : wallet.FreeCompanyId;
        return seenIn is { } other && other != fleet.GameFreeCompanyId ? null : name;

        bool Same(string character, string world) => string.Equals(character, name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(world, fleet.World, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>One FC as a trip to one character: what to do there now, and when the rest is back.</summary>
internal sealed record FleetVisit(FcOperationalProjection Fleet, FleetFuelPresentation Fuel,
    IReadOnlyList<VisitSlot> Slots, FleetCharacter? Character)
{
    public string Id => Fleet.State.FcIdKey;
    public int ReadyCount { get; } = Slots.Count(slot => slot.CanAct);
    public DateTimeOffset? NextReturnAtUtc { get; } = Underway(Slots).Min();
    public DateTimeOffset? LastReturnAtUtc { get; } = Underway(Slots).Max();

    public static FleetVisit Create(FcOperationalProjection fleet, FleetFuelPresentation fuel, FleetCharacter? character, DateTimeOffset now)
        => new(fleet, fuel, fleet.Submarines
            .Select(sub => VisitSlot.Create(fleet.State, sub, fuel.Routes.FirstOrDefault(plan => plan.SubmarineId == sub.SubmarineId), now))
            .OrderBy(slot => slot.CanAct ? 0 : slot.Kind == VisitSlotKind.Underway ? 1 : 2)
            .ThenBy(slot => slot.Return.ReturnAtUtc ?? DateTimeOffset.MaxValue)
            .ThenBy(slot => slot.Submarine.SubmarineId)
            .ToArray(), character);

    public int ReturningWithin(DateTimeOffset now, TimeSpan window)
        => Slots.Count(slot => slot.Kind == VisitSlotKind.Underway && slot.Return.IsWithin(now, window));

    public FleetVisitGroup Group(DateTimeOffset now, TimeSpan window)
        => ReadyCount > 0 ? FleetVisitGroup.ReadyNow
            : NextReturnAtUtc is not { } next ? FleetVisitGroup.NothingUnderway
            : next - now <= window ? FleetVisitGroup.Soon : FleetVisitGroup.Later;

    /// <summary>Every filter answers for the whole FC, so its count is the number of rows it leaves.</summary>
    public bool Matches(OperationsAttentionFilter filter, DateTimeOffset now, TimeSpan window) => filter switch
    {
        OperationsAttentionFilter.Collect => ReadyCount > 0,
        OperationsAttentionFilter.ReturningSoon => ReturningWithin(now, window) > 0,
        OperationsAttentionFilter.LowFuel => Fuel.LowFuel,
        OperationsAttentionFilter.CheckStock => Fuel.NeedsStockCheck,
        OperationsAttentionFilter.NeedsSetup => Fuel.NeedsSetup,
        _ => true,
    };

    /// <summary>The next action decides the group. A pin only reorders inside it, so it can never bury work.</summary>
    public static IReadOnlyList<(FleetVisitGroup Group, FleetVisit[] Visits)> GroupByAction(
        IEnumerable<FleetVisit> visits, DateTimeOffset now, TimeSpan window, Func<FleetVisit, bool> isPinned)
        => visits.GroupBy(visit => visit.Group(now, window)).OrderBy(group => group.Key)
            .Select(group => (group.Key, group
                .OrderByDescending(isPinned)
                .ThenByDescending(visit => visit.ReadyCount)
                .ThenBy(visit => visit.NextReturnAtUtc ?? DateTimeOffset.MaxValue)
                .ThenBy(visit => visit.Fleet.State.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToArray())).ToArray();

    /// <summary>The whole visit in one or two sentences, in the order the work is done.</summary>
    public string Instruction(DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        var steps = new List<string>();
        Step(Slots.Count(slot => slot.Resends), "collect and resend {0}");
        Step(Slots.Count(slot => slot.Kind == VisitSlotKind.Ready && !slot.Resends), "collect {0}");
        Step(Slots.Count(slot => slot.Kind == VisitSlotKind.Send), "send {0}");
        Step(Slots.Count(slot => slot.Kind == VisitSlotKind.ChooseRoute), "choose a route for {0}");
        Step(Slots.Count(slot => slot.Kind == VisitSlotKind.Check), "check {0} in the workshop");
        if (steps.Count == 0)
        {
            if (NextReturnAtUtc is not { } first) return "Nothing is under way.";
            var last = LastReturnAtUtc is { } all && all != first ? $" The last one is back {PlannerTime.When(all, now, zone)}." : "";
            return $"Nothing to do until {PlannerTime.When(first, now, zone)}.{last}";
        }
        var who = Character is { } character ? $"Log in as {character.Name}" : "Log in";
        var work = steps.Count == 1 ? steps[0] : $"{string.Join(", ", steps[..^1])} and {steps[^1]}";
        var next = NextReturnAtUtc is { } at ? $" The next one is back in {PlannerTime.Left(at - now)}." : "";
        return $"{who}: {work}.{next}";

        void Step(int count, string text)
        {
            if (count > 0) steps.Add(string.Format(text, count == Slots.Count && count > 1 ? $"all {count}" : count));
        }
    }

    /// <summary>Null when nobody in the FC is leveling.</summary>
    public string? LevelingSummary(DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        if (!Fleet.RoleSummary.HasLeveling) return null;
        var done = Fleet.Submarines.Count(sub => sub.IsLeveling && sub.IsTargetComplete);
        if (done == Fleet.RoleSummary.LevelingCount) return $"Rank {Fleet.EffectiveTargetRank} reached.";
        var there = done > 0 ? $" {done} of {Fleet.RoleSummary.LevelingCount} are there already." : "";
        if (Fleet.CompletionP50AtUtc is not { } expected) return $"No date for rank {Fleet.EffectiveTargetRank} yet.{there}";
        var range = Fleet is { CompletionP10AtUtc: { } early, CompletionP90AtUtc: { } late } &&
            PlannerTime.Range(early, late, now, zone) is { } span ? $", likely {span}" : "";
        var build = Fleet.NewSubmarines.Count is > 0 and var count ? $" That counts {(count == 1 ? "1 submarine" : $"{count} submarines")} still to be built." : "";
        return $"Rank {Fleet.EffectiveTargetRank} around {PlannerTime.When(expected, now, zone)}{range}.{there}{build}";
    }

    private static IEnumerable<DateTimeOffset?> Underway(IReadOnlyList<VisitSlot> slots)
        => slots.Where(slot => slot.Kind == VisitSlotKind.Underway).Select(slot => slot.Return.ReturnAtUtc);
}
