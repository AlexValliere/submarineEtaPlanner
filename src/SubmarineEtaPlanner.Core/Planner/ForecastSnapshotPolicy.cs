namespace SubmarineEtaPlanner.Planner;

internal static class ForecastSnapshotPolicy
{
    internal static bool HasCrossedVoyageReturnBoundary(
        EtaPlannerSnapshot snapshot, EtaSettings settings, IReadOnlyDictionary<string, FcPreferences> preferences,
        int maximumRank, DateTimeOffset now)
    {
        var awaitingFcIds = snapshot.FcProgress
            .Where(progress => progress.Status == FcCalculationStatus.AwaitingTrackerUpdate)
            .Select(progress => progress.FcIdKey)
            .ToHashSet();
        foreach (var fc in snapshot.FreeCompanies)
        {
            var id = fc.FcIdKey;
            var fleet = preferences.GetValueOrDefault(id);
            if (fleet?.Hidden == true || awaitingFcIds.Contains(id))
                continue;

            int? targetRank = null;
            foreach (var submarine in fc.Submarines)
            {
                if (!submarine.HasReturnedSince(snapshot.GeneratedAtUtc, now))
                    continue;

                targetRank ??= EffectiveEtaSettingsResolver.ResolveTargetRank(settings, fleet?.TargetRankOverride, maximumRank);
                if (submarine.Rank < targetRank)
                    return true;
            }
        }
        return false;
    }

    // Hide estimates immediately on save, even if the new calculation is cancelled
    // before it reads the tracker or the tracker is currently unavailable.
    internal static EtaPlannerSnapshot ForSettings(
        EtaPlannerSnapshot snapshot, PlannerCalculationRequest request, int maximumRank)
    {
        var invalidated = new HashSet<string>();
        foreach (var result in snapshot.Results)
        {
            var id = Convert.ToHexString(result.FcId);
            var overrides = request.FreeCompanyOverrides.GetValueOrDefault(id) ?? new FcSimulationOverride();
            var settings = EffectiveEtaSettingsResolver.Resolve(request.GlobalSettings, overrides, maximumRank);
            if (!snapshot.FcCalculationSettingsFingerprints.TryGetValue(id, out var fingerprint) ||
                fingerprint != CalculationSettingsFingerprint.Create(settings, overrides.SubmarineAssignments))
                invalidated.Add(id);
        }

        if (invalidated.Count == 0) return snapshot;

        const string message = "Settings changed. Refresh to calculate updated estimates.";
        return snapshot with
        {
            Results = snapshot.Results.Where(result => !invalidated.Contains(Convert.ToHexString(result.FcId))).ToArray(),
            FcProgress = snapshot.FcProgress.Select(fc => invalidated.Contains(fc.FcIdKey)
                ? new FcCalculationProgress(fc.FcIdKey, fc.FcDisplayName, FcCalculationStatus.Partial, Message: message)
                : fc).ToArray(),
            Status = CalculationStatus.Partial,
            IncompleteReason = message,
        };
    }

    internal static EtaPlannerSnapshot Merge(
        EtaPlannerSnapshot progress, EtaPlannerSnapshot? previous, TimeoutResultBehavior behavior)
    {
        if (previous is null || previous.Results.Count == 0)
            return progress;

        var oldStates = previous.FreeCompanies.ToDictionary(fc => fc.FcIdKey);
        var oldResults = previous.Results.ToDictionary(result => Convert.ToHexString(result.FcId));
        var results = progress.Results.ToDictionary(result => Convert.ToHexString(result.FcId));
        foreach (var fc in progress.FreeCompanies)
        {
            var id = fc.FcIdKey;
            if (results.TryGetValue(id, out var replacement) &&
                (replacement.IsComplete || behavior == TimeoutResultBehavior.ShowPartial))
                continue;

            if (oldResults.TryGetValue(id, out var old) && old.IsComplete &&
                oldStates.TryGetValue(id, out var oldState) && !fc.DataFingerprint.IsEmpty &&
                oldState.DataFingerprint == fc.DataFingerprint &&
                progress.FcCalculationSettingsFingerprints.TryGetValue(id, out var currentSettings) &&
                previous.FcCalculationSettingsFingerprints.TryGetValue(id, out var oldSettings) &&
                oldSettings == currentSettings)
                results[id] = old;
        }

        return progress with
        {
            Results = progress.FreeCompanies
                .Where(fc => results.ContainsKey(fc.FcIdKey))
                .Select(fc => results[fc.FcIdKey])
                .ToArray(),
        };
    }
}
