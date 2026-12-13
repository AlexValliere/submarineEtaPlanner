namespace SubmarineEtaPlanner.Planner;

internal static class ForecastSnapshotPolicy
{
    // Hide estimates immediately on save, even if the new calculation is cancelled
    // before it reads the tracker or the tracker is currently unavailable.
    internal static EtaPlannerSnapshot ForSettings(
        EtaPlannerSnapshot snapshot, PlannerCalculationRequest request, int maximumRank)
    {
        var compatible = new List<EtaResult>();
        foreach (var result in snapshot.Results)
        {
            var id = Convert.ToHexString(result.FcId);
            if (!snapshot.FcCalculationSettingsFingerprints.TryGetValue(id, out var fingerprint))
                continue;
            var overrides = request.FreeCompanyOverrides.GetValueOrDefault(id) ?? new FcSimulationOverride();
            var settings = EffectiveEtaSettingsResolver.Resolve(request.GlobalSettings, overrides, maximumRank);
            if (fingerprint == CalculationSettingsFingerprint.Create(settings, overrides.SubmarineAssignments))
                compatible.Add(result);
        }

        return compatible.Count == snapshot.Results.Count ? snapshot : snapshot with
        {
            Results = compatible.ToArray(),
            Status = CalculationStatus.Partial,
            IncompleteReason = "Settings changed. Refresh to calculate updated estimates.",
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
