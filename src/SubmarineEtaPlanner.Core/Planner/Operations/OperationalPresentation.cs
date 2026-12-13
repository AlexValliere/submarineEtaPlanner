namespace SubmarineEtaPlanner.Planner;

internal sealed record ForecastNotice(string Label, string Detail)
{
    internal static ForecastNotice? Create(FcCalculationProgress? progress, EtaResult? result, bool readFailed)
    {
        if (readFailed)
            return result is null ? null : new("Previous", $"Last loaded forecast from {result.GeneratedAtUtc.LocalDateTime:g}.");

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
            detail = $"{detail} Showing the last complete forecast from {result.GeneratedAtUtc.LocalDateTime:g}.";
        return new(label, detail);
    }
}

internal sealed record OperationsFcHeaderPresentation(
    string FreeCompany,
    string World,
    string Mode,
    string Attention,
    string FarmReady,
    string Ranks,
    bool HasImmediateActions,
    bool IsFarming)
{
    public string RanksTooltip { get; init; } = string.Empty;
    public ForecastNotice? Notice { get; init; }

    public static OperationsFcHeaderPresentation Create(
        FcOperationalProjection projection,
        bool favorite,
        DateTimeOffset now)
    {
        var attention = projection.ImmediateActionCount switch
        {
            1 when projection.Submarines.Any(sub => sub.State == OperationalState.ReturnDue) => "Check workshop",
            > 0 and var count => $"{count} action{(count == 1 ? string.Empty : "s")} now",
            _ when projection.EarliestFutureReturnAtUtc is { } next && next > now =>
                $"In {CurrentVoyageProgressFormatter.FormatCountdown(next - now)}",
            _ => "No known return",
        };
        var farmReady = projection.Mode switch
        {
            FleetMode.Paused => "Paused",
            FleetMode.Farming => projection.ReadyCount == projection.Submarines.Count ? "Ready" : "Farming",
            _ when projection.Submarines.All(sub => !sub.IsLeveling || sub.IsTargetComplete) => "Ready",
            _ => projection.Notice?.Label ?? (projection.CompletionP50AtUtc is { } eta
                ? FormatFarmReady(eta - now) : "Unavailable"),
        };
        // Keep each position stable when the expanded list reorders by next action.
        var submarines = projection.Submarines.OrderBy(submarine => submarine.SubmarineId).ToArray();
        return new OperationsFcHeaderPresentation(
            $"{(favorite ? "★ " : string.Empty)}{projection.State.FreeCompanyTag}",
            string.IsNullOrWhiteSpace(projection.State.World) ? "—" : projection.State.World,
            FcRoleSummaryFormatter.Format(projection.RoleSummary),
            attention,
            farmReady,
            submarines.Length == 0
                ? "—"
                : $"[R{string.Join("·", submarines.Select(submarine => submarine.Rank))}]",
            projection.ImmediateActionCount > 0,
            projection.RoleSummary is { HasFarming: true, HasLeveling: false, HasPaused: false })
        {
            Notice = projection.Notice,
            RanksTooltip = string.Join("\n", submarines.Select(submarine =>
                $"{submarine.Name}: R{submarine.Rank} · {submarine.EffectiveRole}")),
        };
    }

    private static string FormatFarmReady(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
            return "Now";
        var rounded = TimeSpan.FromMinutes(Math.Ceiling(remaining.TotalMinutes));
        return rounded.Days > 0
            ? $"{rounded.Days}d {rounded.Hours}h"
            : rounded.Hours > 0
                ? $"{rounded.Hours}h {rounded.Minutes}m"
                : $"{rounded.Minutes}m";
    }
}

internal sealed record CompactOperationalStatePresentation(string Label, string Tooltip)
{
    public static CompactOperationalStatePresentation Create(
        SubmarineOperationalProjection submarine,
        DateTimeOffset now)
    {
        var label = submarine.State switch
        {
            OperationalState.Syncing when submarine.NextActionAtUtc is { } next && next > now =>
                $"Syncing · {CurrentVoyageProgressFormatter.FormatCountdown(next - now)}",
            OperationalState.Underway when submarine.NextActionAtUtc is { } next && next > now =>
                $"Underway · {CurrentVoyageProgressFormatter.FormatCountdown(next - now)}",
            OperationalState.Syncing => "Syncing",
            OperationalState.ReadyToCollect => "To collect",
            OperationalState.ReturnDue => "Check workshop",
            OperationalState.Underway => "Underway",
            _ => "Idle",
        };
        return new CompactOperationalStatePresentation(
            label,
            $"{submarine.StateLabel}\n{RecommendedActionFormatter.Format(submarine.Action)}");
    }
}

internal sealed record OperationsRankPresentation(string Label, string? Tooltip)
{
    public static OperationsRankPresentation Create(SubmarineOperationalProjection submarine)
        => submarine.ProjectedRank switch
        {
            null when submarine.IsInactiveInPort => new($"R{submarine.Rank}", null),
            null => new($"R{submarine.Rank} → ?", submarine.ProjectionUnavailableReason ?? "Projected rank is unavailable."),
            var rank when rank == submarine.Rank => new($"R{submarine.Rank}", null),
            var rank => new($"R{submarine.Rank} → R{rank}", null),
        };
}

internal sealed record OperationsCompletionPresentation(string Label, string Tooltip)
{
    public static OperationsCompletionPresentation Create(FcOperationalProjection projection)
    {
        var roles = projection.RoleSummary;
        if (!roles.HasLeveling)
            return new($"{FcRoleSummaryFormatter.Format(roles)} · No leveling voyages scheduled",
                "Farming and paused assignments are excluded from leveling. Current returns are still shown.");

        var complete = projection.Submarines.Count(sub => sub.IsLeveling && sub.IsTargetComplete);
        var prefix = $"Target R{projection.EffectiveTargetRank} · {complete}/{roles.LevelingCount} leveling subs at target";
        if (complete == roles.LevelingCount)
            return new($"{prefix} · No leveling voyages scheduled", "No submarine below the target is assigned to leveling.");
        if (projection.CompletionP50AtUtc is not { } expected)
            return new OperationsCompletionPresentation($"{prefix} · Expected readiness unavailable", "The forecast did not produce a reliable completion date.");
        var label = $"{prefix} · Expected ready around {expected.LocalDateTime:g}";
        if (projection.CompletionP10AtUtc is { } earliest && projection.CompletionP90AtUtc is { } latest)
            label += $" · Likely between {earliest.LocalDateTime:g} and {latest.LocalDateTime:g}";
        var tooltip = "The range covers the middle 80% of simulated completion dates.";
        if (projection.Result?.Coverage is { } coverage)
            tooltip = $"{coverage.Summary} {tooltip}";
        return new OperationsCompletionPresentation(label, tooltip);
    }
}

internal sealed record VoyageRoutePurposePresentation(string Label, string Tooltip)
{
    public static VoyageRoutePurposePresentation Create(VoyagePlan plan, Func<uint, string> pointName)
    {
        if (plan.UnlockObjective is not { } objective)
        {
            return new VoyageRoutePurposePresentation(
                "Best available EXP/hour",
                "No intentional unlock objective was selected; this was the best available leveling route.");
        }

        var required = pointName(objective.RequiredPoint);
        var target = pointName(objective.TargetPoint);
        return objective.Kind switch
        {
            UnlockObjectiveKind.ExploreSubmarineSlot => new VoyageRoutePurposePresentation(
                "Unlock submarine slot",
                $"Explore {target} to unlock the next submarine slot."),
            UnlockObjectiveKind.MainProgression => new VoyageRoutePurposePresentation(
                "Continue map progression",
                $"Visit {required} to unlock the next progression destination, {target}."),
            _ => new VoyageRoutePurposePresentation(
                $"Unlock {target}",
                $"Visit {required} to unlock the next destination, {target}."),
        };
    }
}
