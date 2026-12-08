namespace SubmarineEtaPlanner.TrackerData;

/// <summary>
/// Decides when changed SubmarineTracker data is stable enough to refresh forecasts automatically.
/// SubmarineTracker saves once per submarine during a workshop visit, so a refresh waits until the
/// database files have stopped changing for the settle delay instead of restarting after every write.
/// </summary>
public sealed class TrackerDataSettleGate
{
    public static readonly TimeSpan DefaultSettleDelay = TimeSpan.FromSeconds(10);

    private readonly TimeSpan settleDelay;
    private SubmarineTrackerDataFingerprint? lastObserved;
    private DateTimeOffset lastChangedAtUtc = DateTimeOffset.MinValue;

    public TrackerDataSettleGate()
        : this(DefaultSettleDelay)
    {
    }

    public TrackerDataSettleGate(TimeSpan settleDelay)
    {
        if (settleDelay < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(settleDelay));
        this.settleDelay = settleDelay;
    }

    /// <summary>Records the database fingerprint seen at a check.</summary>
    public void Observe(SubmarineTrackerDataFingerprint fingerprint, DateTimeOffset nowUtc)
    {
        if (fingerprint == this.lastObserved)
            return;

        this.lastObserved = fingerprint;
        this.lastChangedAtUtc = nowUtc;
    }

    /// <summary>True once at least one fingerprint was observed and none changed for the settle delay.</summary>
    public bool IsSettled(DateTimeOffset nowUtc)
        => this.lastObserved is not null && nowUtc - this.lastChangedAtUtc >= this.settleDelay;
}
