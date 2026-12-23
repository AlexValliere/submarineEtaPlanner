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
