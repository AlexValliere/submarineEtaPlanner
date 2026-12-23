namespace SubmarineEtaPlanner.Planner;

internal sealed record PartBalance(int PartId, int Needed, int Reused, long? Chest, long? Characters, long? Retainers)
{
    public long Stored => Chest.GetValueOrDefault() + Characters.GetValueOrDefault() + Retainers.GetValueOrDefault();
    public long Missing => Math.Max(0, Needed - Reused - Stored);
}

internal sealed record PartChange(int Rank, string Build, int[] Added, int[] Removed);

internal sealed record SubmarineRefits(SubmarineState Submarine, bool Paused, IReadOnlyList<PartChange> Changes,
    string? Warning = null, bool IsPlanned = false)
{
    /// <summary>A farmer without a farming build to change to. What it has fitted is right.</summary>
    public bool KeepsParts { get; init; }
}

internal sealed record PartPlan(FcState Fleet, PartObservation[] Sources, PartBalance[] Parts, SubmarineRefits[] Refits)
{
    private readonly Dictionary<PartSourceKind, long> totals = Sources.GroupBy(source => source.Kind)
        .ToDictionary(group => group.Key, group => group.Sum(source => source.Counts.Values.Sum(count => (long)count)));

    public long? StoredTotal(PartSourceKind kind) => this.totals.TryGetValue(kind, out var value) ? value : null;
    public long Missing => Parts.Sum(part => part.Missing);
    public bool IgnoreForCrafting { get; init; }
    public bool WaitingForTracker { get; init; }
    public bool Incomplete => !IgnoreForCrafting && (WaitingForTracker || Refits.Any(sub => sub.Warning is not null));

    /// <summary>How many submarines could change today: the change is due, and its parts are stored or come off one that changes with it.</summary>
    public int CountReady()
    {
        var spare = new Dictionary<int, long>();
        foreach (var (id, count) in Sources.SelectMany(source => source.Counts)) spare[id] = spare.GetValueOrDefault(id) + count;
        var due = Refits.Where(sub => sub.Changes.Count > 0 && sub.Changes[0].Rank <= sub.Submarine.Rank).Select(sub => sub.Changes[0])
            .OrderBy(change => change.Added.Length).ToList();
        var total = due.Count;
        // Refitting one submarine can free a part for another, so look again until nothing more fits.
        while (due.FirstOrDefault(change => change.Added.All(id => spare.GetValueOrDefault(id) > 0)) is { } ready)
        {
            foreach (var id in ready.Added) spare[id]--;
            foreach (var id in ready.Removed) spare[id] = spare.GetValueOrDefault(id) + 1;
            due.Remove(ready);
        }
        return total - due.Count;
    }

    /// <summary>Ranks until the first change that still needs a part, or until the first change if nothing is missing.</summary>
    public int? RanksAway()
    {
        var missing = Parts.Where(part => part.Missing > 0).Select(part => part.PartId).ToHashSet();
        return Refits.SelectMany(sub => sub.Changes.Where(change => missing.Count == 0 || change.Added.Any(missing.Contains))
            .Select(change => (int?)Math.Max(0, change.Rank - sub.Submarine.Rank))).Min();
    }
}

/// <summary>One saved profile and set of observed sources, independent of the ETA simulation preset.</summary>
internal sealed class PartInventoryPlanner
{
    private sealed record BuildStep(int Rank, string Code, int[]? Slots);
    private readonly List<BuildStep> builds = [];
    private readonly ILookup<ulong, PartObservation> sources;
    private readonly int maximumRank;
    private readonly EtaSettings settings;
    private readonly bool levelingOnly;

    public PartInventoryPlanner(EtaSettings settings, int maximumRank,
        IReadOnlyList<PartObservation> observations)
    {
        this.settings = settings;
        this.maximumRank = maximumRank;
        this.levelingOnly = BuildSteps.IsDefault(settings.BuildProfile);
        this.sources = observations.ToLookup(source => source.FreeCompanyId);
        // Resolve gaps and overlaps exactly as the custom strategy does. Keep only change points.
        for (var rank = 1; rank <= maximumRank; rank++)
        {
            var code = BuildResolver.ProfileCode(rank, settings.BuildProfile).ToUpperInvariant();
            if (this.builds.Count > 0 && this.builds[^1].Code == code) continue;
            var parts = SubmarineParts.IsProfileCode(code) ? SubmarineParts.Slots(SubmarineParts.FromCode(code)) : null;
            this.builds.Add(new(rank, code, parts));
        }
    }

    public PartInventoryPlanner(IReadOnlyList<BuildProfileStep> profile, int maximumRank,
        IReadOnlyList<PartObservation> observations)
        : this(new EtaSettings { BuildProfile = [.. profile] }, maximumRank, observations) { }

    public PartPlan Plan(FcState fleet, FcPreferences preferences, bool fullProfile, int plannedFleetSize = 0)
    {
        PartObservation[] stock = fleet.GameFreeCompanyId is > 0
            ? this.sources[fleet.GameFreeCompanyId.Value]
                .OrderBy(source => source.Kind).ThenBy(source => source.ChestTab)
                .ThenBy(source => source.CharacterName).ThenBy(source => source.RetainerName).ToArray()
            : [];
        var chest = stock.Where(source => source.IsChest).ToArray();
        var characters = stock.Where(source => source.IsCharacter).ToArray();
        var retainers = stock.Where(source => source.IsRetainer).ToArray();

        // Stock remains available even when the FC keeps its current mix of fitted builds.
        SubmarineRefits[] refits = preferences.IgnoreForCrafting
            ? [] : PlanRefits(fleet, preferences, fullProfile, plannedFleetSize);
        var needed = new Dictionary<int, int>();
        foreach (var sub in refits)
        {
            if (sub.Changes.Count == 0) continue;
            // Count each replacement once per submarine, even if the build switches back.
            var replacements = sub.Changes.SelectMany(change => change.Added);
            foreach (var id in replacements.Except(SubmarineParts.Slots(sub.Submarine.BuildParts)))
                needed[id] = needed.GetValueOrDefault(id) + 1;
        }

        var peak = PeakAdditionalParts(refits);
        var parts = needed.Keys.Union(stock.SelectMany(source => source.Counts.Keys))
            .Select(id => new PartBalance(id, needed.GetValueOrDefault(id), needed.GetValueOrDefault(id) - peak.GetValueOrDefault(id),
                Count(chest, id), Count(characters, id), Count(retainers, id)))
            .OrderByDescending(part => part.Missing > 0)
            .ThenBy(part => part.PartId).ToArray();
        return new(fleet, stock, parts, refits) { IgnoreForCrafting = preferences.IgnoreForCrafting };
    }

    private SubmarineRefits[] PlanRefits(FcState fleet, FcPreferences preferences, bool fullProfile, int plannedFleetSize)
    {
        var target = EffectiveEtaSettingsResolver.ResolveTargetRank(this.settings, preferences.TargetRankOverride, this.maximumRank);
        var automatic = this.builds;
        // The builds before the target rank are for leveling. Asking a farmer for them would undo the parts it farms with.
        List<BuildStep> farming = this.levelingOnly ? [] : [.. this.builds.Where(build => build.Rank >= target)];
        // The global profile stays intact for other FCs and explicitly leveling submarines.
        // Split a profile range at the farming threshold even if it has no change there.
        if (SubmarineParts.TryParseFarmingBuild(preferences.FarmingBuildOverride, out var partsOverride))
        {
            var step = new BuildStep(1, CurrentBuildCodeFormatter.Format(SubmarineParts.Format(partsOverride)),
                SubmarineParts.Slots(partsOverride));
            farming = [step];
            if (target <= this.maximumRank)
                automatic = [.. this.builds.TakeWhile(build => build.Rank < target), step with { Rank = Math.Max(1, target) }];
        }

        // The target includes every tracked submarine, even paused or incomplete ones.
        // Only inventory planning sees the extra entries. The tracker's fleet stays unchanged.
        var tracked = fleet.Submarines.Count;
        var refits = new SubmarineRefits[Math.Max(tracked, Math.Clamp(plannedFleetSize, 0, 4))];
        for (var index = 0; index < tracked; index++)
        {
            var sub = fleet.Submarines[index];
            refits[index] = preferences.Submarines.GetValueOrDefault(sub.SubmarineId)?.Assignment switch
            {
                SubmarineAssignment.Paused => new SubmarineRefits(sub, true, []),
                SubmarineAssignment.Farming => PlanSubmarine(sub, fullProfile, farming),
                SubmarineAssignment.Leveling => PlanSubmarine(sub, fullProfile, this.builds),
                _ => PlanSubmarine(sub, fullProfile, sub.Rank >= target ? farming : automatic),
            };
        }
        for (var index = tracked; index < refits.Length; index++)
        {
            var number = index - tracked + 1;
            var starter = new SubmarineState(fleet.FcId, -number, $"Planned sub {number}", 1, 0, 0,
                SubmarineBuildParts.Empty, DateTimeOffset.MinValue, [], false, []);
            refits[index] = PlanSubmarine(starter, fullProfile, automatic, isPlanned: true);
        }

        return refits;
    }

    private static long? Count(PartObservation[] sources, int id)
        => sources.Length == 0 ? null : sources.Sum(source => (long)source.Counts.GetValueOrDefault(id));

    // Compare changes by ranks remaining, with overdue changes at zero. Take the peak number
    // fitted beyond today's equipment. A later removal cannot cover an earlier shortage.
    private static Dictionary<int, int> PeakAdditionalParts(SubmarineRefits[] refits)
    {
        var changes = refits.SelectMany(sub => sub.Changes.Select(change =>
            (RanksAway: change.Rank - sub.Submarine.Rank, Change: change)));
        var delta = new Dictionary<int, int>();
        var peak = new Dictionary<int, int>();
        foreach (var group in changes.GroupBy(item => item.RanksAway).OrderBy(group => group.Key))
        {
            // Submarines changing together can exchange parts regardless of tracker order.
            foreach (var id in group.SelectMany(item => item.Change.Removed))
                delta[id] = delta.GetValueOrDefault(id) - 1;
            foreach (var id in group.SelectMany(item => item.Change.Added))
            {
                delta[id] = delta.GetValueOrDefault(id) + 1;
                peak[id] = Math.Max(peak.GetValueOrDefault(id), delta[id]);
            }
        }
        return peak;
    }

    private SubmarineRefits PlanSubmarine(SubmarineState sub, bool fullProfile, List<BuildStep> profile, bool isPlanned = false)
    {
        if (sub.Rank < 1 || sub.Rank > this.maximumRank || (!isPlanned && !SubmarineParts.IsComplete(sub.BuildParts)))
            return new(sub, false, [], "Check the rank and fitted parts in Submarine Tracker.", isPlanned);

        int[] current = isPlanned ? [] : SubmarineParts.Slots(sub.BuildParts);
        var changes = new List<PartChange>();
        // -1 when no build of this profile has started yet.
        var first = profile.FindLastIndex(build => build.Rank <= sub.Rank);
        for (var index = Math.Max(0, first); index < profile.Count; index++)
        {
            var (rank, code, target) = profile[index];
            rank = Math.Max(rank, sub.Rank);
            if (target is null)
                return new(sub, false, [], $"Check the build code at rank {rank} in Settings.", isPlanned);
            if (current.SequenceEqual(target)) continue;
            changes.Add(new(rank, code, target.Except(current).ToArray(), current.Except(target).ToArray()));
            if (!fullProfile) break;
            current = target;
        }
        return new(sub, false, changes, IsPlanned: isPlanned) { KeepsParts = first < 0 && changes.Count == 0 };
    }
}
