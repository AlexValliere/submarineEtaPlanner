namespace SubmarineEtaPlanner.Planner;

public enum VoyageProgressState
{
    Planned,
    Underway,
    ReadyToCollect,
    Syncing,
    TargetReached,
    ReturnDue,
}

public sealed record VoyageProgressPresentation(
    string Label,
    string Tooltip,
    int? VoyagesLeft,
    VoyageProgressState State);

public static class VoyageProgressFormatter
{
    // The simulator counts future dispatches. A recorded voyage counts until collection.
    internal static int CountPlannedAndCurrent(PerSubEtaResult submarine)
        => submarine.CurrentRoute.Count > 0 && submarine.CurrentReturnAtUtc is not null
            ? checked(submarine.VoyageCount + 1)
            : submarine.VoyageCount;

    public static VoyageProgressPresentation Create(
        PerSubEtaResult submarine,
        int targetRank,
        DateTimeOffset now)
    {
        if (!submarine.IncludedInLevelingTarget)
        {
            return new VoyageProgressPresentation(
                "—",
                "This submarine is not included in the leveling target, so no leveling voyages are scheduled.",
                null,
                VoyageProgressState.Planned);
        }

        if (submarine.StartingRank >= targetRank)
        {
            return new VoyageProgressPresentation(
                "0",
                "Target rank is already recorded. Any current farming voyage is not included.",
                0,
                VoyageProgressState.TargetReached);
        }

        if (submarine.CurrentVoyageUnknown)
        {
            if (submarine.CurrentReturnAtUtc <= now)
                return new("— · check workshop", CurrentVoyageProgressFormatter.CheckWorkshopReason, null, VoyageProgressState.ReturnDue);

            return new VoyageProgressPresentation(
                "— · syncing",
                "The submarine appears to be away, but its route is not available yet. Wait for SubmarineTracker to sync before relying on the voyage count.",
                null,
                VoyageProgressState.Syncing);
        }

        var total = CountPlannedAndCurrent(submarine);
        if (total == submarine.VoyageCount)
        {
            var count = submarine.VoyageCount;
            return new VoyageProgressPresentation(
                count.ToString(),
                $"{FormatCount(count)} planned to reach rank {targetRank}.",
                count,
                VoyageProgressState.Planned);
        }

        var readyToCollect = submarine.CurrentReturnAtUtc!.Value <= now;
        var currentDescription = readyToCollect ? "ready to collect" : "underway";
        var plannedDescription = submarine.VoyageCount == 0
            ? string.Empty
            : $" and {FormatCount(submarine.VoyageCount)} planned after collection";
        var tooltip = $"{FormatCount(total)} left: 1 {currentDescription}{plannedDescription}.\n" +
                      "The current voyage remains counted until you collect it and SubmarineTracker records the actual EXP and rank.";

        return new VoyageProgressPresentation(
            $"{total} · {(readyToCollect ? "collect" : "underway")}",
            tooltip,
            total,
            readyToCollect ? VoyageProgressState.ReadyToCollect : VoyageProgressState.Underway);
    }

    private static string FormatCount(int count)
        => $"{count} voyage{(count == 1 ? string.Empty : "s")}";
}
