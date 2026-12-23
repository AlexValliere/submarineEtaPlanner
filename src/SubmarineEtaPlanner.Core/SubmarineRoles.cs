namespace SubmarineEtaPlanner;

public enum EffectiveSubmarineRole
{
    Leveling,
    Farming,
    Paused,
}

public sealed record FcRoleSummary(
    int LevelingCount,
    int FarmingCount,
    int PausedCount)
{
    public bool HasLeveling => LevelingCount > 0;
    public bool HasFarming => FarmingCount > 0;
    public bool HasPaused => PausedCount > 0;
}

public static class SubmarineRoleResolver
{
    public static EffectiveSubmarineRole Resolve(
        SubmarineAssignment assignment,
        int rank,
        int effectiveTargetRank)
        => assignment switch
        {
            SubmarineAssignment.Auto when rank < effectiveTargetRank => EffectiveSubmarineRole.Leveling,
            SubmarineAssignment.Auto => EffectiveSubmarineRole.Farming,
            SubmarineAssignment.Leveling => EffectiveSubmarineRole.Leveling,
            SubmarineAssignment.Farming => EffectiveSubmarineRole.Farming,
            SubmarineAssignment.Paused => EffectiveSubmarineRole.Paused,
            _ => throw new ArgumentOutOfRangeException(nameof(assignment), assignment, "Unknown submarine assignment."),
        };
}
