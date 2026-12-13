namespace SubmarineEtaPlanner.Planner;

public enum IncomeView
{
    AllFleets,
    Leveling,
    Farming,
}

public enum IncomeSort
{
    GrossGil = 0,
    RecordedAverageGilPerDay = 1,
    GilPerVoyage = 2,
    FcName = 3,
}

public sealed record IncomeSubmarineMetrics(
    long SubmarineId,
    string Name,
    long GrossGil,
    int VoyageCount,
    double GilPerVoyage,
    double CoveredDays,
    double RecordedAverageGilPerDay,
    DateTimeOffset? FirstReturnAtUtc,
    DateTimeOffset? LastReturnAtUtc)
{
    // Includes returns without tracked salvage. VoyageCount remains the salvage-only denominator.
    public int RecordedReturnCount { get; init; } = VoyageCount;
    public int ValidVoyages => VoyageCount;
    public double GilPerDay => RecordedAverageGilPerDay;
    public int Rank { get; init; }
    public CurrentBuildPresentation CurrentBuild { get; init; } = CurrentBuildPresentation.Unavailable;
    public IReadOnlyList<RecordedVoyageMetrics> RecordedVoyages { get; init; } = [];
    public int KnownFuelVoyageCount { get; init; }
    public int UnknownFuelVoyageCount { get; init; }
    public int TotalRecordedTanks { get; init; }
    public double? AverageTanksPerVoyage { get; init; }
    public double? GrossGilPerTank { get; init; }
    public IReadOnlyDictionary<SectorSetSignature, long> GrossGilByRouteSignature { get; init; }
        = new System.Collections.ObjectModel.ReadOnlyDictionary<SectorSetSignature, long>(
            new Dictionary<SectorSetSignature, long>());
}

public sealed record IncomeFcMetrics(
    string FcIdKey,
    string FcDisplayName,
    long GrossGil,
    int VoyageCount,
    double GilPerVoyage,
    double CoveredDays,
    double RecordedAverageGilPerDay,
    DateTimeOffset? FirstReturnAtUtc,
    DateTimeOffset? LastReturnAtUtc,
    IReadOnlyList<IncomeSubmarineMetrics> Submarines)
{
    internal IncomeHistoryReadState History { get; init; } = IncomeHistoryReadState.Unknown;
    public int RecordedReturnCount { get; init; } = VoyageCount;
    public int ValidVoyages => VoyageCount;
    public double GilPerDay => RecordedAverageGilPerDay;
    public int KnownFuelVoyageCount { get; init; }
    public int UnknownFuelVoyageCount { get; init; }
    public int TotalRecordedTanks { get; init; }
    public double? AverageTanksPerVoyage { get; init; }
    public double? GrossGilPerTank { get; init; }
    public IReadOnlyDictionary<SectorSetSignature, long> GrossGilByRouteSignature { get; init; }
        = new System.Collections.ObjectModel.ReadOnlyDictionary<SectorSetSignature, long>(
            new Dictionary<SectorSetSignature, long>());
}

public sealed record IncomeSummaryMetrics(
    long GrossGil,
    int VoyageCount,
    double GilPerVoyage,
    double CoveredDays,
    double RecordedAverageGilPerDay,
    int FcCount)
{
    public int RecordedReturnCount { get; init; } = VoyageCount;
    public int AvailableFcCount { get; init; }
    public bool HistoryUnavailable => FcCount > 0 && AvailableFcCount == 0 && RecordedReturnCount == 0;
    public bool HistoryPartial => !HistoryUnavailable && AvailableFcCount < FcCount;
    public double GilPerDay => RecordedAverageGilPerDay;
}
