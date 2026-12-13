namespace SubmarineEtaPlanner.Planner;

public static class FleetPresentationFiltering
{
    internal static bool MatchesSearch(FcState fc, string search)
        => string.IsNullOrWhiteSpace(search) ||
           fc.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
           fc.Submarines.Any(submarine => submarine.Name.Contains(search, StringComparison.OrdinalIgnoreCase));

    internal static IEnumerable<FcOperationalProjection> MatchingFleets(
        IEnumerable<FcOperationalProjection> fleets, FleetMode? requiredMode, string search)
        => fleets.Where(fc => Includes(fc, requiredMode) && MatchesSearch(fc.State, search));

    internal static (IReadOnlyDictionary<string, FcOperationalProjection> Fleets, IReadOnlySet<string> IncludedFcIds)
        ForIncomeHistory(IEnumerable<FcOperationalProjection> fleets, IncomeView view, string? scopedFcId)
    {
        // Opening an FC directly shows its whole history regardless of the saved role filter.
        var requiredMode = IncomeViewPreferences.RequiredMode(view);
        var selected = fleets.Where(fc => scopedFcId is null
                ? Includes(fc, requiredMode)
                : fc.State.FcIdKey == scopedFcId)
            .ToDictionary(fc => fc.State.FcIdKey);
        return (selected, selected.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    public static bool Includes(FcOperationalProjection projection, FleetMode? requiredMode)
        => requiredMode switch
        {
            null => true,
            FleetMode.Leveling => projection.RoleSummary.HasLeveling,
            FleetMode.Farming => projection.RoleSummary.HasFarming,
            FleetMode.Paused => projection.RoleSummary.HasPaused,
            _ => false,
        };
}
