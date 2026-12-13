namespace SubmarineEtaPlanner;

/// <summary>Storage problems only. Routine deferred timestamp and gil updates are not failures.</summary>
internal readonly record struct ObservationStorageStatus(bool WritesBlocked, DateTimeOffset? RetryAtUtc)
{
    public string? Notice(string records)
    {
        if (WritesBlocked)
            return $"{records} could not be loaded. The file is protected and changes are temporary. Check the plugin log, resolve the file issue and reload the plugin.";
        return RetryAtUtc is { } retry
            ? $"{records} have unsaved changes. Automatic retry at {retry.LocalDateTime:T}. Removed records may return if the plugin closes before saving."
            : null;
    }
}
