namespace SubmarineEtaPlanner.Planner;

/// <summary>Cache the salvage totals shown in History. Elapsed-day averages stay live between returns.</summary>
internal sealed class IncomeHistoryCache
{
    private IReadOnlyList<FcState>? source;
    private ISubmarineCatalog? catalog;
    private HashSet<string> scope = new(StringComparer.OrdinalIgnoreCase);
    private TimeSpan? period;
    private DateTimeOffset createdAt;
    private DateTimeOffset? nextRefreshAt;
    private IReadOnlyList<IncomeFcMetrics> totals = [];
    internal int BuildCount { get; private set; }

    public IReadOnlyList<IncomeFcMetrics> Get(IReadOnlyList<FcState> snapshot, IReadOnlySet<string> includedFcIds,
        TimeSpan? selectedPeriod, DateTimeOffset now, ISubmarineCatalog submarineCatalog)
    {
        if (ReferenceEquals(this.source, snapshot) && ReferenceEquals(this.catalog, submarineCatalog)
            && this.period == selectedPeriod && this.scope.SetEquals(includedFcIds)
            && now >= this.createdAt && (this.nextRefreshAt is null || now < this.nextRefreshAt))
        {
            var start = selectedPeriod is { } span ? now - span : (DateTimeOffset?)null;
            return this.totals.Select(fc => UpdateAverages(fc, now, start)).ToArray();
        }

        var membership = new HashSet<string>(includedFcIds, StringComparer.OrdinalIgnoreCase);
        var metrics = new List<IncomeFcMetrics>(membership.Count);
        DateTimeOffset? next = null;
        foreach (var fc in snapshot)
        {
            if (!membership.Contains(fc.FcIdKey)) continue;
            var metric = IncomeMetricsCalculator.CalculateForHistory(fc, now, selectedPeriod, submarineCatalog, out var future);
            metrics.Add(metric);
            if (future is not null && (next is null || future < next)) next = future;
            // A return exactly at the start of the rolling window still counts.
            if (selectedPeriod is { } duration && metric.FirstReturnAtUtc is { } first
                && first < DateTimeOffset.MaxValue - duration)
            {
                var expires = (first + duration).AddTicks(1);
                if (next is null || expires < next) next = expires;
            }
        }

        this.source = snapshot;
        this.catalog = submarineCatalog;
        this.period = selectedPeriod;
        this.scope = membership;
        this.createdAt = now;
        this.nextRefreshAt = next;
        this.totals = metrics;
        this.BuildCount++;
        return metrics;
    }

    private static IncomeFcMetrics UpdateAverages(IncomeFcMetrics fc, DateTimeOffset now, DateTimeOffset? start)
    {
        var days = IncomeMetricsCalculator.CalculateAveragingDays(fc.FirstReturnAtUtc, now, start);
        // While the fleet is within the one-day minimum, all its submarines are too.
        if (days <= 1) return fc;
        var submarines = fc.Submarines.Select(sub =>
        {
            var covered = IncomeMetricsCalculator.CalculateAveragingDays(sub.FirstReturnAtUtc, now, start);
            return covered == sub.CoveredDays ? sub : sub with
            {
                CoveredDays = covered,
                RecordedAverageGilPerDay = sub.GrossGil / covered,
            };
        }).ToArray();
        return fc with
        {
            CoveredDays = days,
            RecordedAverageGilPerDay = fc.GrossGil / days,
            Submarines = submarines,
        };
    }
}
