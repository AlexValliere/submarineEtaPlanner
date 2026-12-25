namespace SubmarineEtaPlanner.Planner;

public enum ExpMode
{
    Guaranteed,
    Average,
}

public enum SimulationMode
{
    Fleet,
    OptimisticPerSub,
}

public enum UnknownCurrentVoyagePolicy
{
    WarnAndIgnore,
    BlockSimulation,
    ManualOverride,
}

public enum RouteGoal
{
    FastestLevelingOnly,
    UnlockSubSlotsThenLevel,
    UnlockEverythingThenLevel,
    UnlockLevelingRoutesThenLevel,
}

public enum EtaModel
{
    PracticalLeveling,
    ExactRouteSearch,
}

public enum FcStrategyPreset
{
    Recommended,
    ImmediateExpOnly,
    SlotsFirstThenImmediateExp,
    UnlockEverythingThenLevel,
}

public sealed record EtaSimulationScope(
    IReadOnlySet<long> TargetSubmarineIds)
{
    /// <summary>How many more submarines the FC is going to build. Each joins on the visit that finds its slot open.</summary>
    public int NewSubmarines { get; init; }

    public static EtaSimulationScope CreateDefault(FcState fc, int effectiveTargetRank)
        => new(fc.Submarines
            .Where(submarine => submarine.Rank < effectiveTargetRank)
            .Select(submarine => submarine.SubmarineId)
            .ToHashSet());
}

public sealed record FcSimulationOverride(
    int? TargetRank = null,
    FcStrategyPreset? Strategy = null)
{
    private static IReadOnlyDictionary<long, SubmarineAssignment> EmptyAssignments { get; }
        = new System.Collections.ObjectModel.ReadOnlyDictionary<long, SubmarineAssignment>(
            new Dictionary<long, SubmarineAssignment>());

    public IReadOnlyDictionary<long, SubmarineAssignment> SubmarineAssignments { get; init; }
        = EmptyAssignments;

    public static FcSimulationOverride? FromPreferences(FcPreferences preferences)
    {
        var assignments = preferences.Submarines
            .Where(pair => pair.Value.Assignment != SubmarineAssignment.Auto)
            .ToDictionary(pair => pair.Key, pair => pair.Value.Assignment);
        return preferences.TargetRankOverride is null &&
               preferences.StrategyOverride is null &&
               assignments.Count == 0
            ? null
            : new FcSimulationOverride(
                preferences.TargetRankOverride,
                preferences.StrategyOverride)
            {
                SubmarineAssignments = assignments,
            };
    }
}

public sealed record PlannerCalculationRequest(
    EtaSettings GlobalSettings,
    IReadOnlyDictionary<string, FcSimulationOverride> FreeCompanyOverrides)
{
    private IReadOnlySet<string> hiddenFreeCompanyIds
        = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlySet<string> HiddenFreeCompanyIds
    {
        get => this.hiddenFreeCompanyIds;
        init => this.hiddenFreeCompanyIds = new HashSet<string>(
            (IEnumerable<string>?)value ?? Array.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>How many submarines an FC is meant to have in the end, as planned in Parts.</summary>
    public IReadOnlyDictionary<string, int> PlannedFleetSizes { get; init; }
        = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The same for an FC that Parts has not seen yet.</summary>
    public int PlannedFleetSizeOfNewFcs { get; init; }

    /// <summary>What an FC still has to build. An FC without any submarine has no forecast to add them to.</summary>
    internal int NewSubmarines(FcState fc)
        => !fc.UnlockDataKnown || fc.Submarines.Count == 0 ? 0 : Math.Max(0,
            Math.Min(FcState.MaximumSubmarines, PlannedFleetSizes.GetValueOrDefault(fc.FcIdKey, PlannedFleetSizeOfNewFcs)) - fc.Submarines.Count);

    public static PlannerCalculationRequest FromGlobalSettings(EtaSettings settings)
        => new(settings, new Dictionary<string, FcSimulationOverride>(StringComparer.OrdinalIgnoreCase));
}

public enum CalculationStatus
{
    Complete,
    Partial,
    Failed,
}

public enum UnlockMilestoneKind
{
    SectorUnlocked,
    SectorExplored,
    SubmarineSlotUnlocked,
    MapUnlocked,
}

public enum TimeoutResultBehavior
{
    KeepLastComplete,
    ShowPartial,
}

public sealed record FcState(
    byte[] FcId,
    string FreeCompanyTag,
    string World,
    IReadOnlySet<uint> UnlockedPoints,
    IReadOnlySet<uint> ExploredPoints,
    IReadOnlyList<SubmarineState> Submarines)
{
    public const int MaximumSubmarines = 4;

    public string DisplayName => string.IsNullOrWhiteSpace(World) ? FreeCompanyTag : $"{FreeCompanyTag} - {World}";

    public string FcIdKey => Convert.ToHexString(FcId);

    public ulong? GameFreeCompanyId { get; init; }

    /// <summary>The character SubmarineTracker last saw with these submarines. Null when it has no name.</summary>
    public string? LastCharacterName { get; init; }

    public bool UnlockDataKnown { get; init; } = true;

    internal IncomeHistoryReadState IncomeHistory { get; init; } = IncomeHistoryReadState.Unknown;

    public FcDataFingerprint DataFingerprint { get; init; }

    public long RecordedSalvageGil => Submarines.Sum(submarine => submarine.Salvage.TotalGil);
}

public sealed record SubmarineState(
    byte[] FcId,
    long SubmarineId,
    string Name,
    int Rank,
    uint CurrentExp,
    uint NextLevelExp,
    SubmarineBuildParts BuildParts,
    DateTimeOffset ReturnAtUtc,
    IReadOnlyList<uint> CurrentRoute,
    bool CurrentVoyageKnown,
    IReadOnlyList<uint> ManualCurrentRouteOverride)
{
    public bool IsAvailable(DateTimeOffset now) => ReturnAtUtc <= now;

    internal bool HasUnconfirmedVoyage => ReturnAtUtc != DateTimeOffset.MinValue && !CurrentVoyageKnown;

    internal bool HasReturnedSince(DateTimeOffset since, DateTimeOffset now)
        => ReturnAtUtc > since && ReturnAtUtc <= now && (CurrentRoute.Count > 0 || HasUnconfirmedVoyage);

    public SubmarineSalvageSummary Salvage { get; init; } = SubmarineSalvageSummary.Empty;

    public IReadOnlyList<VoyageObservation> VoyageHistory { get; init; } = [];

    /// <summary>What the tracker still has for a submarine in port. It is not a voyage any more, so it is not the current route.</summary>
    public IReadOnlyList<uint> RouteBeforePort { get; init; } = [];

    /// <summary>
    /// The route it is on, or the one it last came back from while it waits in port. Its stops are only in the order they
    /// were sailed when the tracker still had the route. The voyage history does not keep the order.
    /// </summary>
    internal IReadOnlyList<uint> LastRoute
        => ReturnAtUtc != DateTimeOffset.MinValue ? CurrentRoute
            : RouteBeforePort.Count > 0 ? RouteBeforePort
            : VoyageHistory.Count > 0 ? VoyageHistory[^1].SectorIds : [];
}

/// <summary>
/// A canonical observation of one completed submarine voyage.
/// </summary>
/// <param name="SectorIds">
/// The distinct, sorted representation of the voyage's unordered historical sector set.
/// The ordering does not imply the route in which the sectors were visited.
/// </param>
public sealed record VoyageObservation(
    string FcIdKey,
    ulong? GameFreeCompanyId,
    long SubmarineId,
    DateTimeOffset ReturnAtUtc,
    IReadOnlyList<uint> SectorIds,
    int Rank,
    int Surveillance,
    int Retrieval,
    int Favor,
    IReadOnlyList<SalvageItemTotal> Items)
{
    public long GrossNpcGil => Items.Sum(item => item.TotalGil);
}

/// <summary>
/// Identifies an unordered historical set of voyage sectors.
/// The historical sector sequence is unknown and is not encoded in this signature.
/// </summary>
public readonly record struct SectorSetSignature(string Value)
{
    /// <summary>
    /// Creates a deterministic signature from the sorted, distinct sector IDs.
    /// The historical sector sequence is unknown, so input order is intentionally discarded.
    /// </summary>
    public static SectorSetSignature Create(IEnumerable<uint> sectorIds)
    {
        ArgumentNullException.ThrowIfNull(sectorIds);
        return new SectorSetSignature(string.Join(
            "-",
            sectorIds
                .Distinct()
                .Order()
                .Select(sectorId => sectorId.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    public override string ToString() => Value;
}

/// <summary>
/// Resource metrics for one historical voyage observation.
/// Historical rows describe an unordered sector set; the historical sector sequence is unknown.
/// </summary>
public sealed record RecordedVoyageMetrics(
    VoyageObservation Observation,
    SectorSetSignature SectorSignature,
    int? CeruleumTanks,
    bool FuelKnown);

public sealed record SalvageItemTotal(
    uint ItemId,
    string Name,
    uint NpcSalePrice,
    long Quantity)
{
    public long TotalGil => checked(Quantity * NpcSalePrice);
}

public sealed record SubmarineSalvageSummary(
    int VoyageCount,
    DateTimeOffset? FirstReturnAtUtc,
    DateTimeOffset? LastReturnAtUtc,
    IReadOnlyList<SalvageItemTotal> Items)
{
    public static SubmarineSalvageSummary Empty { get; } = new(0, null, null, []);

    public long ItemCount => Items.Sum(item => item.Quantity);

    public long TotalGil => Items.Sum(item => item.TotalGil);

    public IReadOnlyList<SalvageVoyageRecord> Voyages { get; init; } = [];
}

public sealed record SalvageVoyageRecord(
    string FcIdKey,
    long SubmarineId,
    DateTimeOffset ReturnAtUtc,
    IReadOnlyList<SalvageItemTotal> Items)
{
    public long GrossNpcGil => Items.Sum(item => item.TotalGil);
}

public sealed record SubmarineBuildParts(ushort Hull, ushort Stern, ushort Bow, ushort Bridge)
{
    public static SubmarineBuildParts Empty { get; } = new(0, 0, 0, 0);
}

public sealed record UnlockState(
    HashSet<uint> UnlockedPoints,
    HashSet<uint> ExploredPoints,
    HashSet<uint> PendingUnlockPoints,
    List<UnlockMilestone> UnlockMilestones)
{
    public HashSet<uint> PendingExplorePoints { get; init; } = [];

    public Dictionary<uint, int> PendingUnlockAttempts { get; init; } = [];

    public int KnownSubmarineSlots { get; set; } = 1;

    public UnlockState DeepClone() => new(
        new HashSet<uint>(UnlockedPoints),
        new HashSet<uint>(ExploredPoints),
        new HashSet<uint>(PendingUnlockPoints),
        new List<UnlockMilestone>(UnlockMilestones))
    {
        PendingExplorePoints = new HashSet<uint>(PendingExplorePoints),
        PendingUnlockAttempts = new Dictionary<uint, int>(PendingUnlockAttempts),
        KnownSubmarineSlots = KnownSubmarineSlots,
    };
}

public sealed record EtaPercentiles(
    DateTimeOffset P10AtUtc,
    DateTimeOffset P50AtUtc,
    DateTimeOffset P90AtUtc,
    int SampleCount);

public sealed record SimulationStop(string Reason, int Count);

/// <summary>One primary stop reason per unfinished trial. Unstarted trials are never counted.</summary>
public sealed record SimulationCoverage(
    int Attempted,
    int Completed,
    IReadOnlyList<SimulationStop> Stops,
    EtaPercentiles? ConditionalRange)
{
    public string Summary => $"{Completed} of {Attempted} simulations reached the target within limits.";

    public string Detail
    {
        get
        {
            var detail = Summary;
            foreach (var stop in Stops)
                detail += $" {stop.Count} × {stop.Reason}";
            if (ConditionalRange is { } range)
                detail += range.P10AtUtc == range.P90AtUtc
                    ? $" Conditional estimate (completed simulations only) {PlannerTime.Stamp(range.P50AtUtc)}."
                    : $" Conditional range (completed simulations only) {PlannerTime.Stamp(range.P10AtUtc)} – {PlannerTime.Stamp(range.P90AtUtc)}.";
            return detail;
        }
    }
}

public sealed record RouteOutcome(
    IReadOnlyList<uint> Route,
    double Probability,
    IReadOnlyList<uint> RequiredProjectedUnlocks);

public sealed record UnlockAttemptForecast(
    uint SourcePoint,
    uint TargetPoint,
    IReadOnlyList<long> SubmarineIds,
    IReadOnlyList<string> SubmarineNames,
    DateTimeOffset EarliestReturnAtUtc,
    DateTimeOffset LatestReturnAtUtc,
    double CombinedSuccessProbability);

public sealed record UnlockMilestone(
    long SubmarineId,
    uint SourcePoint,
    uint UnlockedPoint,
    DateTimeOffset ReturnAtUtc,
    UnlockMilestoneKind Kind = UnlockMilestoneKind.SectorUnlocked);

public sealed record BuildProfileStep(int MinRank, int MaxRank, string BuildCode)
{
    public bool Contains(int rank) => rank >= MinRank && rank <= MaxRank;
}

public sealed record VoyagePlan(
    long SubmarineId,
    string SubmarineName,
    DateTimeOffset DepartAtUtc,
    DateTimeOffset ReturnAtUtc,
    string BuildCode,
    IReadOnlyList<uint> Route,
    uint ExpGain,
    int RankBefore,
    int RankAfter,
    uint ExpBefore,
    uint ExpAfter,
    IReadOnlyList<uint> UnlocksApplied,
    IReadOnlyList<string> Warnings,
    TimeSpan Duration,
    double ExpPerHour,
    EtaModel EtaModel,
    bool DurationCapApplied,
    int RepeatCount = 1,
    uint ExpPerVoyage = 0,
    TimeSpan PerVoyageDuration = default)
{
    public bool DependsOnProjectedUnlocks { get; init; }

    public IReadOnlyList<uint> RequiredProjectedUnlocks { get; init; } = [];

    public UnlockObjective? UnlockObjective { get; init; }

    /// <summary>Longer than the limit in Settings, because no voyage within it reaches the sector it is sent to.</summary>
    public bool LongerThanLimit { get; init; }
}

/// <summary>A submarine the FC plans to have and has not built yet.</summary>
/// <param name="Number">Its place in the FC: 4 for the fourth submarine.</param>
/// <param name="BuiltAtUtc">The visit that finds its slot open.</param>
/// <param name="ReadyAtUtc">When it reaches the target rank. Null when the forecast does not get that far.</param>
public sealed record NewSubmarineForecast(int Number, DateTimeOffset BuiltAtUtc, DateTimeOffset? ReadyAtUtc, int VoyageCount)
{
    public string? IncompleteReason { get; init; }
}

public sealed record PerSubEtaResult(
    long SubmarineId,
    string SubmarineName,
    int StartingRank,
    int FinalRank,
    DateTimeOffset EtaAtUtc,
    TimeSpan Remaining,
    int VoyageCount,
    string PlannedBuild,
    IReadOnlyList<uint> NextRoute,
    IReadOnlyList<VoyagePlan> VoyagePreview,
    IReadOnlyList<UnlockMilestone> UnlockMilestones,
    IReadOnlyList<string> Warnings,
    CalculationStatus Status,
    string? IncompleteReason)
{
    public bool IsComplete => Status == CalculationStatus.Complete;

    public bool IncludedInLevelingTarget { get; init; } = true;

    public IReadOnlyList<uint> CurrentRoute { get; init; } = [];

    public DateTimeOffset? CurrentReturnAtUtc { get; init; }

    public bool CurrentVoyageUnknown { get; init; }

    public EtaPercentiles? EtaForecast { get; init; }

    public SimulationCoverage? Coverage { get; init; }

    public IReadOnlyList<RouteOutcome> NextRouteOutcomes { get; init; } = [];
}

public sealed record EtaResult(
    byte[] FcId,
    string FcDisplayName,
    DateTimeOffset GeneratedAtUtc,
    int TargetRank,
    SimulationMode Mode,
    IReadOnlyList<PerSubEtaResult> PerSubResults,
    DateTimeOffset FcCompletionAtUtc,
    int VoyageCount,
    IReadOnlyList<VoyagePlan> PlannedRoutes,
    IReadOnlyList<UnlockMilestone> UnlockMilestones,
    IReadOnlyList<string> Warnings,
    CalculationStatus Status,
    string? IncompleteReason)
{
    public bool IsComplete => Status == CalculationStatus.Complete;

    public EtaPercentiles? CompletionForecast { get; init; }

    public IReadOnlyList<UnlockAttemptForecast> ActiveUnlockAttempts { get; init; } = [];

    public SimulationCoverage? Coverage { get; init; }

    public int ProbabilitySampleCount => Coverage?.Completed ?? 0;

    /// <summary>True when the calculation deadline cut this forecast short.</summary>
    public bool TimedOut { get; init; }

    /// <summary>Submarines still to be built that the completion date waits for. They are not among the results of the real ones.</summary>
    public IReadOnlyList<NewSubmarineForecast> NewSubmarines { get; init; } = [];

    /// <summary>Planned submarines the date leaves out, because the forecast does not open a slot for them.</summary>
    public int NewSubmarinesWithoutSlot { get; init; }
}

public sealed record EtaSettings
{
    public int TargetRank { get; set; } = 90;

    public ExpMode ExpMode { get; set; } = ExpMode.Average;

    public int CollectionDelayMinutes { get; set; } = 120;

    public SimulationMode SimulationMode { get; set; } = SimulationMode.Fleet;

    public List<BuildProfileStep> BuildProfile { get; set; } = [];

    public bool PrioritizeSubSlots { get; set; } = true;

    public RouteGoal RouteGoal { get; set; } = RouteGoal.UnlockLevelingRoutesThenLevel;

    public int DurationLimitHours { get; set; } = 0;

    public EtaModel EtaModel { get; set; } = EtaModel.PracticalLeveling;

    public int PracticalMaxVoyageHours { get; set; } = 0;

    /// <summary>
    /// Lets a voyage that unlocks something take longer than the limit when no voyage within it reaches the sector.
    /// Otherwise that sector stays closed, and everything behind it.
    /// </summary>
    public bool AllowLongerUnlockVoyages { get; set; } = true;

    public TimeoutResultBehavior TimeoutResultBehavior { get; set; } = TimeoutResultBehavior.KeepLastComplete;

    public bool ShowRouteDiagnostics { get; set; } = true;

    public bool OptimizeExpPerHour { get; set; } = true;

    public UnknownCurrentVoyagePolicy UnknownCurrentVoyagePolicy { get; set; } = UnknownCurrentVoyagePolicy.WarnAndIgnore;

    public Dictionary<string, List<uint>> ManualCurrentRouteOverrides { get; set; } = [];

    public string? SubmarineTrackerDatabasePathOverride { get; set; }

    public int MaxPreviewVoyagesPerSubmarine { get; set; } = 20;

    public int SimulationSafetyVoyageCapPerSubmarine { get; set; } = 500;

    public int CalculationTimeLimitSeconds { get; set; } = 20;

    public double UnlockSuccessProbability { get; set; } = 0.33;

    public ExpMode GetEffectiveExpMode() => EtaModel == EtaModel.PracticalLeveling ? ExpMode.Average : ExpMode;

    public RouteGoal GetEffectiveRouteGoal() => EtaModel == EtaModel.PracticalLeveling ? RouteGoal.UnlockLevelingRoutesThenLevel : RouteGoal;

    public int GetEffectiveDurationLimitHours() =>
        Math.Max(0, EtaModel == EtaModel.PracticalLeveling ? PracticalMaxVoyageHours : DurationLimitHours);

    public bool GetEffectiveOptimizeExpPerHour() => EtaModel == EtaModel.PracticalLeveling || OptimizeExpPerHour;

    public static EtaSettings CreateDefault() => new()
    {
        BuildProfile =
        [
            new BuildProfileStep(1, 14, "SSSS"),
            new BuildProfileStep(15, 24, "SSUS"),
            new BuildProfileStep(25, 999, "SSUW"),
        ],
    };

    public EtaSettings DeepClone() => new()
    {
        TargetRank = TargetRank,
        ExpMode = ExpMode,
        CollectionDelayMinutes = CollectionDelayMinutes,
        SimulationMode = SimulationMode,
        BuildProfile = BuildProfile.Select(step => new BuildProfileStep(step.MinRank, step.MaxRank, step.BuildCode)).ToList(),
        PrioritizeSubSlots = PrioritizeSubSlots,
        RouteGoal = RouteGoal,
        DurationLimitHours = DurationLimitHours,
        EtaModel = EtaModel,
        PracticalMaxVoyageHours = PracticalMaxVoyageHours,
        AllowLongerUnlockVoyages = AllowLongerUnlockVoyages,
        TimeoutResultBehavior = TimeoutResultBehavior,
        ShowRouteDiagnostics = ShowRouteDiagnostics,
        OptimizeExpPerHour = OptimizeExpPerHour,
        UnknownCurrentVoyagePolicy = UnknownCurrentVoyagePolicy,
        ManualCurrentRouteOverrides = ManualCurrentRouteOverrides.ToDictionary(pair => pair.Key, pair => pair.Value.ToList()),
        SubmarineTrackerDatabasePathOverride = SubmarineTrackerDatabasePathOverride,
        MaxPreviewVoyagesPerSubmarine = MaxPreviewVoyagesPerSubmarine,
        SimulationSafetyVoyageCapPerSubmarine = SimulationSafetyVoyageCapPerSubmarine,
        CalculationTimeLimitSeconds = CalculationTimeLimitSeconds,
        UnlockSuccessProbability = UnlockSuccessProbability,
    };
}

public static class EffectiveEtaSettingsResolver
{
    internal static int ResolveTargetRank(EtaSettings global, int? targetRankOverride, int maximumRank)
        => targetRankOverride is { } rank ? Math.Clamp(rank, 1, Math.Max(1, maximumRank)) : global.TargetRank;

    public static EtaSettings Resolve(EtaSettings global, FcSimulationOverride? simulationOverride, int maximumRank)
    {
        var effective = global.DeepClone();
        effective.TargetRank = ResolveTargetRank(global, simulationOverride?.TargetRank, maximumRank);

        if (simulationOverride?.Strategy is not { } strategy)
            return effective;

        effective.OptimizeExpPerHour = true;
        switch (strategy)
        {
            case FcStrategyPreset.Recommended:
                effective.EtaModel = EtaModel.PracticalLeveling;
                effective.PrioritizeSubSlots = true;
                effective.RouteGoal = RouteGoal.UnlockLevelingRoutesThenLevel;
                break;
            case FcStrategyPreset.ImmediateExpOnly:
                effective.EtaModel = EtaModel.ExactRouteSearch;
                effective.PrioritizeSubSlots = false;
                effective.RouteGoal = RouteGoal.FastestLevelingOnly;
                break;
            case FcStrategyPreset.SlotsFirstThenImmediateExp:
                effective.EtaModel = EtaModel.ExactRouteSearch;
                effective.PrioritizeSubSlots = true;
                effective.RouteGoal = RouteGoal.UnlockSubSlotsThenLevel;
                break;
            case FcStrategyPreset.UnlockEverythingThenLevel:
                effective.EtaModel = EtaModel.ExactRouteSearch;
                effective.PrioritizeSubSlots = true;
                effective.RouteGoal = RouteGoal.UnlockEverythingThenLevel;
                break;
        }

        return effective;
    }
}

public sealed record CalculationMetrics(
    long ElapsedMilliseconds,
    long RouteQueries,
    long RouteCacheHits,
    long RoutesEvaluated,
    int CalculatedFreeCompanies = 0,
    int ReusedFreeCompanies = 0,
    int AwaitingTrackerFreeCompanies = 0,
    long RouteRankingBuilds = 0,
    long RouteRankingCacheHits = 0,
    long RankedRoutesEvaluated = 0,
    long ExhaustiveRoutesEvaluated = 0,
    long RouteRankingBuildMilliseconds = 0,
    long ExactRouteCacheEvictions = 0,
    long RouteRankingCacheEvictions = 0);

public sealed class ResultsViewState
{
    public static string FormatCompactGil(long gil)
        => gil switch
        {
            >= 1_000_000_000 => $"{gil / 1_000_000_000d:0.##}b",
            >= 1_000_000 => $"{gil / 1_000_000d:0.##}m",
            >= 1_000 => $"{gil / 1_000d:0.##}k",
            _ => gil.ToString("N0"),
        };
}
