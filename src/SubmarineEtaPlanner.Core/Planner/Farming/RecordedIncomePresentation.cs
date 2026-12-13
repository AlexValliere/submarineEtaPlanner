namespace SubmarineEtaPlanner.Planner;

public static class IncomeViewPreferences
{
    public const IncomeView Default = IncomeView.Farming;

    public static IncomeView Normalize(IncomeView value)
        => Enum.IsDefined(value) ? value : Default;

    public static FleetMode? RequiredMode(IncomeView value)
        => Normalize(value) switch
        {
            IncomeView.Leveling => FleetMode.Leveling,
            IncomeView.Farming => FleetMode.Farming,
            _ => null,
        };
}

public static class IncomeSortPreferences
{
    private const int LegacyRecordedAverageValue = 4;

    public static IncomeSort Normalize(IncomeSort value)
        => (int)value switch
        {
            (int)IncomeSort.GrossGil => IncomeSort.GrossGil,
            (int)IncomeSort.RecordedAverageGilPerDay => IncomeSort.RecordedAverageGilPerDay,
            (int)IncomeSort.GilPerVoyage => IncomeSort.GilPerVoyage,
            (int)IncomeSort.FcName => IncomeSort.FcName,
            LegacyRecordedAverageValue => IncomeSort.RecordedAverageGilPerDay,
            _ => IncomeSort.GrossGil,
        };
}

internal readonly record struct IncomeHistoryValues(
    string GrossGil, string RecordedAverageGilPerDay, string GilPerVoyage, string SalvageReturns)
{
    public static IncomeHistoryValues ForFleet(IncomeFcMetrics fc)
        => Create(fc.History, fc.RecordedReturnCount, fc.VoyageCount, fc.GrossGil, fc.RecordedAverageGilPerDay, fc.GilPerVoyage);

    public static IncomeHistoryValues ForSubmarine(IncomeSubmarineMetrics sub, IncomeHistoryReadState history)
        => Create(history, sub.RecordedReturnCount, sub.VoyageCount, sub.GrossGil, sub.RecordedAverageGilPerDay, sub.GilPerVoyage);

    private static IncomeHistoryValues Create(IncomeHistoryReadState history, int recorded, int salvage,
        long gross, double daily, double perSalvage)
    {
        if (recorded == 0)
            return new("—", "—", "—", history.Status == IncomeHistoryReadStatus.Available ? "No returns" : "Unavailable");
        return new(gross.ToString("N0"), salvage == 0 ? "—" : daily.ToString("N0"),
            salvage == 0 ? "—" : perSalvage.ToString("N0"), salvage.ToString("N0"));
    }
}

internal static class IncomeHistoryPresentation
{
    public static string SummaryGross(IncomeSummaryMetrics summary)
        => summary.RecordedReturnCount == 0 ? "—" : ResultsViewState.FormatCompactGil(summary.GrossGil);

    public static string ReturnCoverage(IncomeSummaryMetrics summary)
        => summary.HistoryUnavailable ? "History unavailable"
            : summary.RecordedReturnCount == 0 ? "No recorded returns"
            : $"{summary.VoyageCount:N0} of {summary.RecordedReturnCount:N0} " +
              (summary.RecordedReturnCount == 1 ? "return" : "returns");

    public static string? Coverage(IncomeSummaryMetrics summary)
    {
        if (summary.FcCount == 0) return null;
        if (summary.HistoryUnavailable) return "History unavailable";
        var partial = summary.HistoryPartial
            ? $"Partial history · {summary.AvailableFcCount} of {summary.FcCount} FCs included. "
            : string.Empty;
        return partial + (summary.RecordedReturnCount switch
        {
            0 => "No recorded returns in this period.",
            1 when summary.VoyageCount == 0 => "One recorded return contained no tracked salvage.",
            1 => "One recorded return contained tracked salvage.",
            _ => $"{summary.VoyageCount:N0} of {summary.RecordedReturnCount:N0} recorded returns contained tracked salvage.",
        });
    }

    public static string? FleetNotice(IncomeFcMetrics fc)
    {
        if (fc.History.Status != IncomeHistoryReadStatus.Available)
            return fc.History.Reason ?? "History unavailable.";
        if (fc.RecordedReturnCount == 0) return "No recorded returns in this period.";
        return fc.VoyageCount == 0 ? "Recorded returns contained no tracked salvage." : null;
    }
}

internal sealed record IncomeFcHeaderPresentation(
    string WidgetId,
    string FreeCompany,
    string World,
    string Mode,
    string GrossGil,
    string RecordedAverageGilPerDay,
    string GilPerVoyage,
    string Voyages,
    string Submarine1,
    string Submarine2,
    string Submarine3,
    string Submarine4,
    bool IsFarming)
{
    public static IncomeFcHeaderPresentation Create(
        FcOperationalProjection projection,
        IncomeFcMetrics metric,
        bool favorite)
    {
        var submarines = metric.Submarines
            .Take(4)
            .Select(submarine => $"{submarine.CurrentBuild.Code} · R{submarine.Rank}")
            .Concat(Enumerable.Repeat("—", 4))
            .Take(4)
            .ToArray();

        var values = IncomeHistoryValues.ForFleet(metric);
        return new IncomeFcHeaderPresentation(
            $"income-{metric.FcIdKey}",
            $"{(favorite ? "★ " : string.Empty)}{projection.State.FreeCompanyTag}",
            string.IsNullOrWhiteSpace(projection.State.World) ? "—" : projection.State.World,
            FcRoleSummaryFormatter.Format(projection.RoleSummary),
            values.GrossGil,
            values.RecordedAverageGilPerDay,
            values.GilPerVoyage,
            values.SalvageReturns,
            submarines[0],
            submarines[1],
            submarines[2],
            submarines[3],
            projection.RoleSummary is { HasFarming: true, HasLeveling: false, HasPaused: false });
    }
}
