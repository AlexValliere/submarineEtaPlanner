namespace SubmarineEtaPlanner.Planner;

internal sealed record ForecastNotice(string Label, string Detail)
{
    internal static ForecastNotice? Create(FcCalculationProgress? progress, EtaResult? result, bool readFailed)
    {
        if (readFailed)
            return result is null ? null : new("Previous", $"Last loaded forecast from {PlannerTime.Stamp(result.GeneratedAtUtc)}.");

        var label = progress?.Status switch
        {
            FcCalculationStatus.TimedOut => "Timed out",
            FcCalculationStatus.Failed => "Failed",
            FcCalculationStatus.Partial => "Partial",
            FcCalculationStatus.Cancelled => "Cancelled",
            FcCalculationStatus.AwaitingTrackerUpdate => "Waiting for tracker",
            FcCalculationStatus.Calculating => "Calculating",
            FcCalculationStatus.Queued => "Queued",
            _ => null,
        };
        if (label is null) return null;

        // A complete result paired with unfinished progress comes from an earlier calculation.
        var detail = progress?.Message ?? result?.IncompleteReason ?? $"{label}.";
        if (result is { IsComplete: true })
            detail = $"{detail} Showing the last complete forecast from {PlannerTime.Stamp(result.GeneratedAtUtc)}.";
        return new(label, detail)
        {
            IsWaiting = progress!.Status is FcCalculationStatus.Queued or FcCalculationStatus.Calculating or FcCalculationStatus.AwaitingTrackerUpdate,
        };
    }

    /// <summary>The forecast is on its way. Nothing is wrong and there is nothing to do.</summary>
    public bool IsWaiting { get; private init; }
}

internal static class ForecastExplanation
{
    /// <summary>What the forecast date rests on, or why there is none.</summary>
    public static string Of(FcOperationalProjection fleet)
    {
        if (!fleet.RoleSummary.HasLeveling) return "Farming and paused assignments are excluded from leveling. Current returns are still shown.";
        if (fleet.Submarines.All(sub => !sub.IsLeveling || sub.IsTargetComplete)) return "No submarine below the target is assigned to leveling.";
        if (fleet.CompletionP50AtUtc is null) return "The forecast did not produce a reliable completion date.";
        const string range = "The range covers the middle 80% of simulated completion dates.";
        return fleet.Result?.Coverage is { } coverage ? $"{coverage.Summary} {range}" : range;
    }
}
