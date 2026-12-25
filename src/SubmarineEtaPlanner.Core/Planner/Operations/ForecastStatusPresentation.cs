namespace SubmarineEtaPlanner.Planner;

/// <summary>How fresh the forecasts are, short enough for the sidebar and explained in full on hover.</summary>
internal sealed record ForecastStatusPresentation(string Label, string Detail, bool NeedsAttention = false)
{
    public static ForecastStatusPresentation Create(EtaPlannerSnapshot? snapshot, bool trackerAvailable, bool refreshing,
        string? error, bool trackerDataChanged, DateTimeOffset now)
    {
        if (!trackerAvailable)
            return new("Tracker is off", "Submarine Tracker is missing or disabled. Results from before stay visible.", true);
        if (refreshing)
        {
            if (snapshot is not { IsRunning: true }) return new("Reading fleets…", "Reading SubmarineTracker's database.");
            var done = snapshot.FcProgress.Count(fc => fc.Status is not (FcCalculationStatus.Queued or FcCalculationStatus.Calculating));
            return new($"Calculating {done}/{snapshot.FcProgress.Count}", $"{done} of {snapshot.FcProgress.Count} FC forecasts are done. Each one appears as it finishes.");
        }
        if (!string.IsNullOrWhiteSpace(error))
            return new("Updates paused", $"{error.TrimEnd(' ', '.')}. Refresh to resume automatic updates.", true);
        if (snapshot is null) return new("Loading…", "Loading fleet data.");
        if (trackerDataChanged) return new("Updating soon", "SubmarineTracker recorded something new. The affected forecasts update in a few seconds.");
        if (snapshot.FreeCompanies.Count == 0) return new("No submarines yet", "SubmarineTracker has not recorded any submarines. In each FC's workshop, open Submersible Management once.");
        if (snapshot.FcProgress.Count == 0) return new("No visible FCs", "Every FC is hidden. Choose which ones to show in FC setup.");
        var age = PlannerTime.Ago(now - snapshot.GeneratedAtUtc);
        var waiting = snapshot.FcProgress.Count(fc => fc.Status == FcCalculationStatus.AwaitingTrackerUpdate);
        if (waiting > 0)
            return new("Waiting for tracker", $"{waiting} FC{(waiting == 1 ? " needs" : "s need")} SubmarineTracker to record a return before the forecast can continue. Calculated {age}.");
        return snapshot.IsComplete
            ? new($"Updated {age}", $"Forecasts calculated {age}. New tracker data updates them while this window is open.")
            : new($"Partial, {age}", $"{(string.IsNullOrWhiteSpace(snapshot.IncompleteReason) ? "Some forecasts are incomplete" : snapshot.IncompleteReason.TrimEnd(' ', '.'))}. Calculated {age}.");
    }
}
