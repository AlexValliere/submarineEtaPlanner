namespace SubmarineEtaPlanner.Planner;

internal enum CurrentVoyageProgressState
{
    Idle,
    Underway,
    ReadyToCollect,
    Syncing,
    ReturnDue,
}

internal sealed record CurrentVoyageProgressPresentation(
    long SubmarineId,
    string SubmarineName,
    CurrentVoyageProgressState State,
    DateTimeOffset? ReturnAtUtc,
    DateTimeOffset? DepartedAtUtc,
    TimeSpan? Duration,
    float? Fraction,
    string Countdown,
    string? ProgressUnavailableReason)
{
    public bool IsActive => State != CurrentVoyageProgressState.Idle;
}

internal sealed record FcCurrentVoyageProgressPresentation(
    CurrentVoyageProgressPresentation? Primary,
    IReadOnlyList<CurrentVoyageProgressPresentation> Voyages,
    int ReadyCount)
{
    public bool HasActiveVoyages => Primary is not null;

    public int CheckWorkshopCount => Voyages.Count(voyage => voyage.State == CurrentVoyageProgressState.ReturnDue);

    public string HeaderLabel => CheckWorkshopCount switch
    {
        > 0 and var checks when checks == ReadyCount => $"{checks} due · check workshop",
        > 0 and var checks => $"{ReadyCount - checks} ready to collect · {checks} to check",
        _ when ReadyCount > 0 => $"{ReadyCount} ready to collect",
        _ when Primary is not null => $"Next return in {Primary.Countdown}",
        _ => string.Empty,
    };
}

internal static class CurrentVoyageProgressFormatter
{
    public const string CheckWorkshopLabel = "Return due · check workshop";
    public const string CheckWorkshopReason = "The return time has passed, but the route is unknown. Check the workshop and wait for SubmarineTracker to update.";

    public static CurrentVoyageProgressPresentation Create(
        SubmarineState submarine,
        ISubmarineCatalog catalog,
        DateTimeOffset now)
    {
        if (submarine.ReturnAtUtc == DateTimeOffset.MinValue)
            return CreateIdle(submarine);

        if (submarine.HasUnconfirmedVoyage)
        {
            var due = submarine.ReturnAtUtc <= now;
            return new CurrentVoyageProgressPresentation(
                submarine.SubmarineId,
                submarine.Name,
                due ? CurrentVoyageProgressState.ReturnDue : CurrentVoyageProgressState.Syncing,
                submarine.ReturnAtUtc,
                null,
                null,
                due ? 1f : null,
                due ? CheckWorkshopLabel : FormatCountdown(submarine.ReturnAtUtc - now),
                due
                    ? CheckWorkshopReason
                    : "The return time is known, but the current route has not synced yet.");
        }

        if (submarine.CurrentRoute.Count == 0)
            return CreateIdle(submarine);

        var readyToCollect = submarine.ReturnAtUtc <= now;
        var build = catalog.ResolveBuild(submarine.BuildParts, submarine.Rank);
        if (readyToCollect)
        {
            var readyDuration = build is null
                ? TimeSpan.Zero
                : catalog.CalculateDuration(submarine.CurrentRoute, build);
            var hasReadyProgress = TryInferDeparture(
                submarine.ReturnAtUtc,
                readyDuration,
                out var readyDepartedAtUtc);
            return new CurrentVoyageProgressPresentation(
                submarine.SubmarineId,
                submarine.Name,
                CurrentVoyageProgressState.ReadyToCollect,
                submarine.ReturnAtUtc,
                hasReadyProgress ? readyDepartedAtUtc : null,
                hasReadyProgress ? readyDuration : null,
                1f,
                "Ready to collect",
                build is null
                    ? "The recorded build is incomplete; departure and total duration are unavailable."
                    : readyDuration <= TimeSpan.Zero
                        ? "The current route duration could not be calculated; departure and total duration are unavailable."
                        : !hasReadyProgress
                            ? "The inferred departure falls outside the supported date range; departure and total duration are unavailable."
                            : null);
        }

        if (build is null)
        {
            return CreateUnderwayWithoutProgress(
                submarine,
                now,
                "The recorded build is incomplete, so voyage percentage is unavailable.");
        }

        var duration = catalog.CalculateDuration(submarine.CurrentRoute, build);
        if (duration <= TimeSpan.Zero)
        {
            return CreateUnderwayWithoutProgress(
                submarine,
                now,
                "The current route duration could not be calculated, so voyage percentage is unavailable.");
        }

        if (!TryInferDeparture(submarine.ReturnAtUtc, duration, out var departedAtUtc))
        {
            return CreateUnderwayWithoutProgress(
                submarine,
                now,
                "The inferred departure falls outside the supported date range, so voyage percentage is unavailable.");
        }

        return new CurrentVoyageProgressPresentation(
            submarine.SubmarineId,
            submarine.Name,
            CurrentVoyageProgressState.Underway,
            submarine.ReturnAtUtc,
            departedAtUtc,
            duration,
            FractionAt(now, departedAtUtc, duration),
            FormatCountdown(submarine.ReturnAtUtc - now),
            DepartureWarning(now, departedAtUtc));
    }

    private static float FractionAt(DateTimeOffset now, DateTimeOffset departure, TimeSpan duration)
        => (float)Math.Clamp((now - departure).Ticks / (double)duration.Ticks, 0d, 1d);

    private static string? DepartureWarning(DateTimeOffset now, DateTimeOffset departure)
        => now < departure
            ? "The inferred departure is in the future; progress is clamped to 0%. Check the system clock or tracker data."
            : null;

    // Called only within a single voyage state. The cache rebuilds at the return itself.
    internal static CurrentVoyageProgressPresentation Advance(CurrentVoyageProgressPresentation progress, DateTimeOffset now)
    {
        if (progress.State is not (CurrentVoyageProgressState.Underway or CurrentVoyageProgressState.Syncing)
            || progress.ReturnAtUtc is not { } at) return progress;
        var countdown = FormatCountdown(at - now);
        if (progress.DepartedAtUtc is not { } departed || progress.Duration is not { } duration)
            return progress with { Countdown = countdown };
        return progress with
        {
            Countdown = countdown,
            Fraction = FractionAt(now, departed, duration),
            ProgressUnavailableReason = DepartureWarning(now, departed),
        };
    }

    internal static FcCurrentVoyageProgressPresentation CreateForFc(IReadOnlyList<SubmarineOperationalProjection> submarines)
        => Summarize(submarines.Select(sub => sub.CurrentVoyage).OfType<CurrentVoyageProgressPresentation>());

    public static FcCurrentVoyageProgressPresentation CreateForFc(
        IEnumerable<SubmarineState> submarines,
        ISubmarineCatalog catalog,
        DateTimeOffset now)
        => Summarize(submarines.Select(submarine => Create(submarine, catalog, now)));

    private static FcCurrentVoyageProgressPresentation Summarize(IEnumerable<CurrentVoyageProgressPresentation> voyages)
    {
        var active = voyages
            .Where(progress => progress.IsActive)
            .OrderBy(progress => progress.ReturnAtUtc)
            .ThenBy(progress => progress.SubmarineName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(progress => progress.SubmarineId)
            .ToArray();
        var ready = active
            .Where(progress => progress.State is CurrentVoyageProgressState.ReadyToCollect or CurrentVoyageProgressState.ReturnDue)
            .ToArray();
        var primary = ready.FirstOrDefault() ?? active.FirstOrDefault();
        return new FcCurrentVoyageProgressPresentation(primary, active, ready.Length);
    }

    public static string FormatCountdown(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
            return "Ready to collect";

        var totalSeconds = checked((long)Math.Ceiling(remaining.TotalSeconds));
        var rounded = TimeSpan.FromSeconds(totalSeconds);
        if (rounded.Days > 0)
            return $"{rounded.Days}d {rounded.Hours}h {rounded.Minutes}m";
        if (rounded.Hours > 0)
            return $"{rounded.Hours}h {rounded.Minutes}m";
        if (rounded.Minutes > 0)
            return $"{rounded.Minutes}m {rounded.Seconds}s";
        return $"{rounded.Seconds}s";
    }

    private static CurrentVoyageProgressPresentation CreateUnderwayWithoutProgress(
        SubmarineState submarine,
        DateTimeOffset now,
        string reason)
        => new(
            submarine.SubmarineId,
            submarine.Name,
            CurrentVoyageProgressState.Underway,
            submarine.ReturnAtUtc,
            null,
            null,
            null,
            FormatCountdown(submarine.ReturnAtUtc - now),
            reason);

    private static CurrentVoyageProgressPresentation CreateIdle(SubmarineState submarine)
        => new(
            submarine.SubmarineId,
            submarine.Name,
            CurrentVoyageProgressState.Idle,
            null,
            null,
            null,
            null,
            "—",
            null);

    private static bool TryInferDeparture(
        DateTimeOffset returnAtUtc,
        TimeSpan duration,
        out DateTimeOffset departedAtUtc)
    {
        departedAtUtc = default;
        if (duration <= TimeSpan.Zero)
            return false;

        var maximumSubtractableTicks = Math.Min(returnAtUtc.Ticks, returnAtUtc.UtcDateTime.Ticks);
        if (duration.Ticks > maximumSubtractableTicks)
            return false;

        departedAtUtc = returnAtUtc - duration;
        return true;
    }
}
