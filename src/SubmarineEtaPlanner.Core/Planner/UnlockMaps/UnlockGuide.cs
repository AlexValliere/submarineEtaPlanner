namespace SubmarineEtaPlanner.Planner;

internal enum UnlockRowKind { Visit, Discover, NeedsRank, Locked, NotVisited, Explored, Unknown }

/// <summary>One sector as a thing to do: where to go, what that can reveal, and what comes after it.</summary>
internal sealed record UnlockRow(UnlockRowKind Kind, UnlockMapDestinationPresentation Target, UnlockMapDestinationPresentation? From,
    IReadOnlyList<UnlockMapActiveAttempt> Attempts, string LeadsTo)
{
    public uint Id => Target.Destination.SectorId;
    public bool IsNext => Kind is UnlockRowKind.Visit or UnlockRowKind.Discover or UnlockRowKind.NeedsRank;

    /// <summary>Nobody is on the way there, or the one that was is waiting to be collected.</summary>
    public bool CanAct => Kind is UnlockRowKind.Visit or UnlockRowKind.Discover && (Attempts.Count == 0 || Attempts.Any(attempt => attempt.IsBack));
}

/// <summary>What an FC can do next to open more sectors, and what any one sector still needs, in words.</summary>
internal sealed class UnlockGuide
{
    private readonly double chance;
    private readonly int highestRank;
    private readonly Dictionary<uint, Goal> goals = [];

    private readonly record struct Goal(int Slot, int Map, string MapName, int Sectors);

    public UnlockGuide(FcState fc, FcUnlockMapsPresentation presentation, double discoveryChance)
    {
        Presentation = presentation;
        Selection = new UnlockMapSelection(presentation);
        this.chance = Math.Clamp(discoveryChance, 0, 1);
        this.highestRank = fc.Submarines.Count == 0 ? 0 : fc.Submarines.Max(submarine => submarine.Rank);
        MeasureGoals();
        Rows = Selection.Destinations.Values.ToDictionary(item => item.Destination.SectorId, item => CreateRow(item, fc, presentation.GeneratedAtUtc));
        Next = Rows.Values.Where(row => row.IsNext)
            .OrderBy(row => row.Kind)
            .ThenBy(row => row.Kind == UnlockRowKind.NeedsRank ? row.Target.IncomingRule!.SourceRequiredRank : 0)
            .ThenBy(row => this.goals.GetValueOrDefault(row.Id) switch { { Slot: >= 0 } => 0, { Map: >= 0 } => 1, _ => 2 })
            .ThenBy(row => this.goals.GetValueOrDefault(row.Id) is var goal && goal.Slot >= 0 ? goal.Slot : goal.Map)
            .ThenByDescending(row => this.goals.GetValueOrDefault(row.Id).Sectors)
            .ThenBy(row => row.Id)
            .ToArray();
    }

    public FcUnlockMapsPresentation Presentation { get; }
    public UnlockMapSelection Selection { get; }
    public IReadOnlyDictionary<uint, UnlockRow> Rows { get; }

    /// <summary>What to do next, the way to a submarine slot first, then to a new map, then what opens the most sectors.</summary>
    public IReadOnlyList<UnlockRow> Next { get; }

    /// <summary>The game writes "the Ivory Shoals (A)". The code has a place of its own here.</summary>
    public static string Name(RouteDestination sector)
    {
        var name = sector.Name.Trim();
        var suffix = $"({sector.Code})";
        if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) name = name[..^suffix.Length].TrimEnd();
        if (name.Length == 0 || name.Equals(sector.Code, StringComparison.OrdinalIgnoreCase)) return $"Sector {sector.Code}";
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    public static IReadOnlyList<(string Title, UnlockRow[] Rows)> Group(IEnumerable<UnlockRow> rows)
        => rows.GroupBy(row => row.Kind == UnlockRowKind.Visit ? UnlockRowKind.Discover : row.Kind)
            .OrderBy(group => group.Key)
            .Select(group => (group.Key switch
            {
                UnlockRowKind.Discover => "Can be discovered now",
                UnlockRowKind.NeedsRank => "Needs a higher rank",
                UnlockRowKind.Locked => "Locked",
                UnlockRowKind.NotVisited => "Open, not visited yet",
                UnlockRowKind.Explored => "Visited",
                _ => "Sectors",
            }, group.OrderBy(row => Discoveries(row.Target)).ThenBy(row => row.Id).ToArray())).ToArray();

    /// <summary>A few words for a column.</summary>
    public string Status(UnlockRow row, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        switch (row.Kind)
        {
            case UnlockRowKind.Visit or UnlockRowKind.Discover:
                if (row.Attempts.Count == 0) return "No submarine yet";
                var back = row.Attempts.Where(attempt => attempt.IsBack).ToArray();
                if (back.Length > 0) return back.Length == 1 ? $"Collect {back[0].SubmarineName}" : $"Collect {back.Length} submarines";
                var first = PlannerTime.When(row.Attempts[0].ReturnAtUtc, now, zone);
                return row.Attempts.Count == 1 ? $"{row.Attempts[0].SubmarineName}, back {first}" : $"{row.Attempts.Count} submarines, first {first}";
            case UnlockRowKind.NeedsRank:
                return $"Needs rank {row.Target.IncomingRule!.SourceRequiredRank}, now {this.highestRank}";
            case UnlockRowKind.Locked:
                var others = Before(row);
                return others.Length switch { 0 => "Locked", 1 => $"{Label(others[0], row.Target)} first", _ => $"{others.Length} others first" };
            case UnlockRowKind.NotVisited: return "Not visited yet";
            case UnlockRowKind.Explored: return "Visited";
            default: return "";
        }
    }

    /// <summary>What it takes to get this sector, in one or two sentences.</summary>
    public string Explain(UnlockRow row, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        var target = row.Target;
        var from = target.IncomingRule is { } rule ? Label(rule.SourcePoint, target) : "";
        switch (row.Kind)
        {
            case UnlockRowKind.Visit:
                return row.Attempts.Count == 0 ? "Open. The first visit adds a submarine slot." : $"{Trying(row, "it", now, zone)} The first visit adds a submarine slot.";
            case UnlockRowKind.Discover:
                if (row.Attempts.Count == 0) return $"Visit {from} to discover it. Each visit has about a {Percent(1)} chance.";
                var odds = row.Attempts.Count == 1 ? $"The chance is about {Percent(1)}." : $"Together they have about a {Percent(row.Attempts.Count)} chance.";
                return $"{Trying(row, from, now, zone)} {odds}";
            case UnlockRowKind.NeedsRank:
                return $"Visit {from} to discover it. That takes rank {target.IncomingRule!.SourceRequiredRank}, and the highest submarine here is rank {this.highestRank}.";
            case UnlockRowKind.Locked:
                if (target.IncomingRule is null) return "SubmarineTracker does not list this starting sector as open.";
                if (target.BlockReason == UnlockDestinationBlockReason.EarlierSibling && target.BlockingPoint is { } sibling)
                    return $"Visits to {from} reveal {Label(sibling, target)} first, then this one.";
                var before = Before(row);
                return before.Length < 2 ? $"Found from {from}, which is not open yet itself."
                    : $"Found from {from}. {before.Length} other sectors have to be discovered first, starting with {Label(before[0], target)}.";
            case UnlockRowKind.NotVisited: return "Open, but no submarine has been there yet.";
            case UnlockRowKind.Explored: return "Open and visited.";
            default: return "SubmarineTracker has no sector progress for this FC yet.";
        }
    }

    /// <summary>What an open sector can still reveal, in the order the game does it.</summary>
    public IReadOnlyList<UnlockRow> StillHiddenFrom(uint sector)
        => Rows.Values.Where(row => row.Target.IsRemaining && row.Target.IncomingRule?.SourcePoint == sector).OrderBy(row => row.Id).ToArray();

    public bool RevealsAnything(uint sector) => Rows.Values.Any(row => row.Target.IncomingRule?.SourcePoint == sector);

    /// <summary>The sector code, with its map when that is another one.</summary>
    public string Label(uint sector, UnlockMapDestinationPresentation seenFrom)
        => Find(sector)?.Destination is not { } found ? sector.ToString()
            : found.MapId == seenFrom.Destination.MapId ? found.Code : $"{found.MapName} {found.Code}";

    private uint[] Before(UnlockRow row) => row.Target.RemainingUnlockPath.Where(id => id != row.Id && Find(id) is { IsRemaining: true }).ToArray();

    private UnlockMapDestinationPresentation? Find(uint sector) => Selection.Destinations.GetValueOrDefault(sector);

    private string Percent(int visits) => $"{Math.Round((1 - Math.Pow(1 - this.chance, visits)) * 100)}%";

    private static string Trying(UnlockRow row, string place, DateTimeOffset now, TimeZoneInfo? zone)
    {
        var names = row.Attempts.Select(attempt => attempt.SubmarineName).ToArray();
        var who = names.Length == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
        var back = row.Attempts.Where(attempt => attempt.IsBack).Select(attempt => attempt.SubmarineName).ToArray();
        if (back.Length > 0)
            return names.Length == 1 ? $"{who} is back from {place}. Collect it to find out." : $"{who} went to {place}. Collect {string.Join(" and ", back)} to find out.";
        var first = PlannerTime.When(row.Attempts[0].ReturnAtUtc, now, zone);
        return names.Length == 1 ? $"{who} is visiting {place}, back {first}." : $"{who} are visiting {place}, the first is back {first}.";
    }

    private UnlockRow CreateRow(UnlockMapDestinationPresentation item, FcState fc, DateTimeOffset now)
    {
        var from = item.IncomingRule is { } rule ? Find(rule.SourcePoint) : null;
        var kind = item.State switch
        {
            UnlockDestinationState.Explored => UnlockRowKind.Explored,
            // Discovering the sector is only half of it: the slot comes with the first visit.
            UnlockDestinationState.Unlocked when item.IncomingRule?.UnlocksSubSlot == true => UnlockRowKind.Visit,
            UnlockDestinationState.Unlocked => UnlockRowKind.NotVisited,
            UnlockDestinationState.Discoverable => UnlockRowKind.Discover,
            UnlockDestinationState.Locked when item.BlockReason == UnlockDestinationBlockReason.FleetRank => UnlockRowKind.NeedsRank,
            UnlockDestinationState.Locked => UnlockRowKind.Locked,
            _ => UnlockRowKind.Unknown,
        };
        if (kind == UnlockRowKind.Visit)
            return new(kind, item, item, UnlockMapPresentationBuilder.Visits(fc, item.Destination.SectorId, now, Presentation.ToCollect), "Submarine slot");
        // A route may pass a closed sector's source too, but it cannot reveal that sector yet.
        return new(kind, item, from, kind == UnlockRowKind.Discover ? item.ActiveAttempts : [], item.IsRemaining ? LeadsTo(this.goals.GetValueOrDefault(item.Destination.SectorId)) : "");
    }

    private static string LeadsTo(Goal goal)
    {
        if (goal.Slot >= 0) return $"Submarine slot{After(goal.Slot)}";
        if (goal.Map >= 0) return $"{goal.MapName}{After(goal.Map)}";
        return goal.Sectors switch { <= 1 => "", 2 => "1 more sector", _ => $"{goal.Sectors - 1} more sectors" };

        static string After(int more) => more == 0 ? "" : $" after {more} more";
    }

    /// <summary>For every locked sector, what waits behind it. Each path already lists everything that has to come before its end.</summary>
    private void MeasureGoals()
    {
        foreach (var item in Selection.Destinations.Values.Where(item => item.IsRemaining))
        {
            var steps = item.RemainingUnlockPath.Where(id => Find(id) is { IsRemaining: true }).ToArray();
            var opensSlot = item.IncomingRule?.UnlocksSubSlot == true;
            var opensMap = item.IncomingRule is { } rule && Find(rule.SourcePoint) is { } from && from.Destination.MapId != item.Destination.MapId;
            for (var index = 0; index < steps.Length; index++)
            {
                var goal = this.goals.TryGetValue(steps[index], out var known) ? known : new Goal(-1, -1, "", 0);
                var later = steps.Length - 1 - index;
                if (opensSlot && (goal.Slot < 0 || later < goal.Slot)) goal = goal with { Slot = later };
                if (opensMap && (goal.Map < 0 || later < goal.Map)) goal = goal with { Map = later, MapName = item.Destination.MapName };
                this.goals[steps[index]] = goal with { Sectors = goal.Sectors + 1 };
            }
        }
    }

    private static int Discoveries(UnlockMapDestinationPresentation item) => item.RemainingUnlockPath.Count;
}
