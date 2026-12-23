namespace SubmarineEtaPlanner.Planner;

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
