namespace SubmarineEtaPlanner.Planner;

public static class RecordedVoyageMetricsCalculator
{
    public static RecordedVoyageMetrics Calculate(
        VoyageObservation observation,
        IRouteOperationalCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(catalog);

        var signature = SectorSetSignature.Create(observation.SectorIds);
        var fuel = catalog.CalculateFuel(observation.SectorIds);
        return new RecordedVoyageMetrics(
            observation,
            signature,
            fuel.IsComplete ? fuel.CeruleumTanks : null,
            fuel.IsComplete);
    }
}

public static class IncomeMetricsCalculator
{
    public static IncomeFcMetrics Calculate(FcState fc, DateTimeOffset now, TimeSpan? period)
        => CalculateCore(fc, now, period, catalog: null, operationalCatalog: null, out _);

    public static IncomeFcMetrics Calculate(
        FcState fc,
        DateTimeOffset now,
        TimeSpan? period,
        ISubmarineCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return CalculateCore(fc, now, period, catalog, catalog as IRouteOperationalCatalog, out _);
    }

    public static IncomeFcMetrics Calculate(
        FcState fc,
        DateTimeOffset now,
        TimeSpan? period,
        ISubmarineCatalog catalog,
        IRouteOperationalCatalog operationalCatalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(operationalCatalog);
        return CalculateCore(fc, now, period, catalog, operationalCatalog, out _);
    }

    // History displays salvage and current builds. Only the full calculator needs per-route fuel data.
    internal static IncomeFcMetrics CalculateForHistory(
        FcState fc, DateTimeOffset now, TimeSpan? period, ISubmarineCatalog catalog, out DateTimeOffset? nextChange)
        => CalculateCore(fc, now, period, catalog, null, out nextChange, includeResources: false);

    private static IncomeFcMetrics CalculateCore(
        FcState fc,
        DateTimeOffset now,
        TimeSpan? period,
        ISubmarineCatalog? catalog,
        IRouteOperationalCatalog? operationalCatalog,
        out DateTimeOffset? nextChange,
        bool includeResources = true)
    {
        var windowStart = period is null ? (DateTimeOffset?)null : now - period.Value;
        DateTimeOffset? nextReturn = null, firstRecorded = null;
        var submarines = fc.Submarines.Select(submarine =>
        {
            var currentBuild = catalog is null
                ? CurrentBuildPresentation.NotResolved
                : CurrentBuildPresentation.Create(catalog.ResolveBuild(submarine.BuildParts, submarine.Rank));
            DateTimeOffset? first = null, last = null;
            long gil = 0;
            var count = 0;
            var recorded = 0;
            foreach (var voyage in submarine.Salvage.Voyages)
            {
                var returned = voyage.ReturnAtUtc;
                if (returned > now)
                {
                    if (nextReturn is null || returned < nextReturn) nextReturn = returned;
                    continue;
                }
                if (returned < windowStart) continue;
                recorded++;
                if (firstRecorded is null || returned < firstRecorded) firstRecorded = returned;
                if (voyage.Items.Count == 0) continue;
                if (first is null || returned < first) first = returned;
                if (last is null || returned > last) last = returned;
                gil = checked(gil + voyage.GrossNpcGil);
                count++;
            }
            RecordedVoyageMetrics[] recordedVoyages = !includeResources ? [] : submarine.VoyageHistory
                .Where(observation => observation.ReturnAtUtc <= now &&
                                      (windowStart is null || observation.ReturnAtUtc >= windowStart))
                .OrderBy(observation => observation.ReturnAtUtc)
                .Select(observation => operationalCatalog is null
                    ? new RecordedVoyageMetrics(
                        observation,
                        SectorSetSignature.Create(observation.SectorIds),
                        CeruleumTanks: null,
                        FuelKnown: false)
                    : RecordedVoyageMetricsCalculator.Calculate(observation, operationalCatalog))
                .ToArray();
            var recordedResources = AggregateRecordedResources(recordedVoyages);
            var coveredDays = CalculateAveragingDays(first, now, windowStart);
            var recordedAverageGilPerDay = coveredDays <= 0 ? 0 : gil / coveredDays;
            return new IncomeSubmarineMetrics(
                submarine.SubmarineId,
                submarine.Name,
                gil,
                count,
                count == 0 ? 0 : gil / (double)count,
                coveredDays,
                recordedAverageGilPerDay,
                first,
                last)
            {
                RecordedReturnCount = recorded,
                Rank = submarine.Rank,
                CurrentBuild = currentBuild,
                RecordedVoyages = recordedVoyages,
                KnownFuelVoyageCount = recordedResources.KnownFuelVoyageCount,
                UnknownFuelVoyageCount = recordedResources.UnknownFuelVoyageCount,
                TotalRecordedTanks = recordedResources.TotalRecordedTanks,
                AverageTanksPerVoyage = recordedResources.AverageTanksPerVoyage,
                GrossGilPerTank = recordedResources.GrossGilPerTank,
                GrossGilByRouteSignature = recordedResources.GrossGilByRouteSignature,
            };
        }).ToArray();
        // A zero-value return can change the display from "No returns" to 0 gil and back.
        // Keep the inclusive lower boundary until one tick after the first return expires.
        nextChange = nextReturn;
        if (period is { } duration && firstRecorded is { } earliest && earliest < DateTimeOffset.MaxValue - duration)
        {
            var expires = (earliest + duration).AddTicks(1);
            if (nextChange is null || expires < nextChange) nextChange = expires;
        }
        var fcFirst = submarines.Where(item => item.FirstReturnAtUtc is not null).Select(item => item.FirstReturnAtUtc).Min();
        var fcLast = submarines.Where(item => item.LastReturnAtUtc is not null).Select(item => item.LastReturnAtUtc).Max();
        var fcCoveredDays = CalculateAveragingDays(fcFirst, now, windowStart);
        var gross = submarines.Sum(item => item.GrossGil);
        var voyageCount = submarines.Sum(item => item.VoyageCount);
        var recordedResources = AggregateRecordedResources(
            submarines.SelectMany(submarine => submarine.RecordedVoyages));
        return new IncomeFcMetrics(
            fc.FcIdKey,
            fc.DisplayName,
            gross,
            voyageCount,
            voyageCount == 0 ? 0 : gross / (double)voyageCount,
            fcCoveredDays,
            fcCoveredDays <= 0 ? 0 : gross / fcCoveredDays,
            fcFirst,
            fcLast,
            submarines)
        {
            History = fc.IncomeHistory,
            RecordedReturnCount = submarines.Sum(item => item.RecordedReturnCount),
            KnownFuelVoyageCount = recordedResources.KnownFuelVoyageCount,
            UnknownFuelVoyageCount = recordedResources.UnknownFuelVoyageCount,
            TotalRecordedTanks = recordedResources.TotalRecordedTanks,
            AverageTanksPerVoyage = recordedResources.AverageTanksPerVoyage,
            GrossGilPerTank = recordedResources.GrossGilPerTank,
            GrossGilByRouteSignature = recordedResources.GrossGilByRouteSignature,
        };
    }

    private static RecordedResourceAggregate AggregateRecordedResources(
        IEnumerable<RecordedVoyageMetrics> voyages)
    {
        var recordedVoyages = voyages.ToArray();
        if (recordedVoyages.Length == 0)
            return RecordedResourceAggregate.Empty;
        var knownFuelVoyages = recordedVoyages
            .Where(voyage => voyage.FuelKnown && voyage.CeruleumTanks is not null)
            .ToArray();
        var totalRecordedTanks = knownFuelVoyages.Aggregate(
            0,
            (total, voyage) => checked(total + voyage.CeruleumTanks!.Value));
        var knownFuelGrossGil = knownFuelVoyages.Sum(voyage => voyage.Observation.GrossNpcGil);
        var grossGilByRouteSignature = new System.Collections.ObjectModel.ReadOnlyDictionary<SectorSetSignature, long>(
            recordedVoyages
                .GroupBy(voyage => voyage.SectorSignature)
                .OrderBy(group => group.Key.Value, StringComparer.Ordinal)
                .ToDictionary(
                    group => group.Key,
                    group => group.Sum(voyage => voyage.Observation.GrossNpcGil)));

        return new RecordedResourceAggregate(
            knownFuelVoyages.Length,
            recordedVoyages.Length - knownFuelVoyages.Length,
            totalRecordedTanks,
            knownFuelVoyages.Length == 0
                ? null
                : totalRecordedTanks / (double)knownFuelVoyages.Length,
            totalRecordedTanks == 0
                ? null
                : knownFuelGrossGil / (double)totalRecordedTanks,
            grossGilByRouteSignature);
    }

    internal static double CalculateAveragingDays(
        DateTimeOffset? firstReturnAtUtc,
        DateTimeOffset now,
        DateTimeOffset? windowStart)
    {
        if (firstReturnAtUtc is null)
            return 0d;

        var start = windowStart is { } boundary && boundary > firstReturnAtUtc.Value
            ? boundary
            : firstReturnAtUtc.Value;
        // A new salvage return must not be extrapolated from a fraction of a day.
        return Math.Max((now - start).TotalDays, 1d);
    }

    public static IncomeSummaryMetrics Summarize(
        IReadOnlyList<IncomeFcMetrics> metrics,
        DateTimeOffset now,
        TimeSpan? period)
    {
        var gross = metrics.Sum(item => item.GrossGil);
        var voyages = metrics.Sum(item => item.VoyageCount);
        var first = metrics
            .Where(item => item.FirstReturnAtUtc is not null)
            .Select(item => item.FirstReturnAtUtc)
            .Min();
        var windowStart = period is null ? (DateTimeOffset?)null : now - period.Value;
        var days = CalculateAveragingDays(first, now, windowStart);
        return new IncomeSummaryMetrics(
            gross,
            voyages,
            voyages == 0 ? 0 : gross / (double)voyages,
            days,
            days == 0 ? 0 : gross / days,
            metrics.Count)
        {
            RecordedReturnCount = metrics.Sum(item => item.RecordedReturnCount),
            AvailableFcCount = metrics.Count(item => item.History.Status == IncomeHistoryReadStatus.Available),
        };
    }

    private sealed record RecordedResourceAggregate(
        int KnownFuelVoyageCount,
        int UnknownFuelVoyageCount,
        int TotalRecordedTanks,
        double? AverageTanksPerVoyage,
        double? GrossGilPerTank,
        IReadOnlyDictionary<SectorSetSignature, long> GrossGilByRouteSignature)
    {
        public static readonly RecordedResourceAggregate Empty = new(
            0, 0, 0, null, null, System.Collections.ObjectModel.ReadOnlyDictionary<SectorSetSignature, long>.Empty);
    }
}
