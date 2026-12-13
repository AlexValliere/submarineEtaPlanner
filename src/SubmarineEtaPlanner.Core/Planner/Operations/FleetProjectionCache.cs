namespace SubmarineEtaPlanner.Planner;

/// <summary>Reuse the catalog work within one immutable tracker snapshot. Visible FCs and filters stay live.</summary>
internal sealed class FleetProjectionCache
{
    private EtaPlannerSnapshot? snapshot;
    private ISubmarineCatalog? catalog;
    private Dictionary<string, EtaResult> results = [];
    private Dictionary<string, FcCalculationProgress> progress = [];
    private readonly Dictionary<string, Entry> entries = [];
    internal int BuildCount { get; private set; }

    private readonly record struct Inputs(int Target, int? TargetOverride, FcStrategyPreset? Strategy,
        EtaModel Model, ExpMode Exp, int MaximumRank);

    private sealed record Entry(Inputs Inputs, Dictionary<long, SubmarineAssignment> Assignments,
        DateTimeOffset Created, DateTimeOffset? NextReturn, FcOperationalProjection Projection)
    {
        public bool Matches(Inputs inputs, FcPreferences preferences, DateTimeOffset now)
        {
            if (inputs != Inputs || now < Created || now >= NextReturn ||
                Assignments.Count != preferences.Submarines.Count) return false;
            foreach (var (id, preferencesForSub) in preferences.Submarines)
                if (!Assignments.TryGetValue(id, out var saved) || saved != preferencesForSub.Assignment) return false;
            return true;
        }
    }

    public FcOperationalProjection Get(EtaPlannerSnapshot source, FcState fleet, FcPreferences preferences,
        EtaSettings settings, ISubmarineCatalog submarineCatalog, DateTimeOffset now)
    {
        if (!ReferenceEquals(snapshot, source) || !ReferenceEquals(catalog, submarineCatalog))
        {
            results = source.Results.ToDictionary(result => Convert.ToHexString(result.FcId));
            progress = source.FcProgress.ToDictionary(item => item.FcIdKey);
            entries.Clear();
            snapshot = source;
            catalog = submarineCatalog;
        }

        var id = fleet.FcIdKey;
        var inputs = new Inputs(settings.TargetRank, preferences.TargetRankOverride, preferences.StrategyOverride,
            settings.EtaModel, settings.ExpMode, submarineCatalog.MaximumRank);
        if (entries.TryGetValue(id, out var saved) && ReferenceEquals(saved.Projection.State, fleet) &&
            saved.Matches(inputs, preferences, now))
            return now == saved.Created ? saved.Projection : AdvanceClock(saved.Projection, now);

        var effective = EffectiveEtaSettingsResolver.Resolve(settings,
            new FcSimulationOverride(preferences.TargetRankOverride, preferences.StrategyOverride), inputs.MaximumRank);
        var assignments = preferences.Submarines.ToDictionary(pair => pair.Key, pair => pair.Value.Assignment);
        var result = results.GetValueOrDefault(id);
        var projection = FleetPresentationBuilder.Create(fleet, result, effective, submarineCatalog, now, assignments) with
        {
            Notice = ForecastNotice.Create(progress.GetValueOrDefault(id), result, source.Status == CalculationStatus.Failed),
        };
        entries[id] = new(inputs, assignments, now, projection.EarliestFutureReturnAtUtc, projection);
        BuildCount++;
        return projection;
    }

    // Before the next return, status and order are stable. Refresh relative times and progress
    // without mutating projections retained by other views or repeating build, EXP and route lookups.
    private static FcOperationalProjection AdvanceClock(FcOperationalProjection fleet, DateTimeOffset now)
    {
        var submarines = new SubmarineOperationalProjection[fleet.Submarines.Count];
        for (var i = 0; i < submarines.Length; i++)
        {
            var sub = fleet.Submarines[i];
            var voyage = CurrentVoyageProgressFormatter.Advance(sub.CurrentVoyage!, now);
            submarines[i] = sub with
            {
                CurrentVoyage = voyage,
                StateLabel = sub.State == OperationalState.Underway ? $"Returns {voyage.Countdown}" : sub.StateLabel,
                NextActionAtUtc = sub.NeedsImmediateAction ? now : sub.NextActionAtUtc,
                TargetEtaAtUtc = sub.IsTargetComplete && sub.TargetEtaAtUtc.HasValue ? now : sub.TargetEtaAtUtc,
            };
        }
        return fleet with { Submarines = submarines };
    }
}
