using SubmarineEtaPlanner.TrackerData;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class TrackerDataSettleGateTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void IsNotSettledBeforeAnyObservation()
    {
        var gate = new TrackerDataSettleGate(TimeSpan.FromSeconds(10));

        Assert.False(gate.IsSettled(Start.AddHours(1)));
    }

    [Fact]
    public void SettlesOnlyAfterFingerprintStopsChangingForTheDelay()
    {
        var gate = new TrackerDataSettleGate(TimeSpan.FromSeconds(10));
        gate.Observe(Fingerprint(length: 100), Start);

        Assert.False(gate.IsSettled(Start.AddSeconds(9)));
        Assert.True(gate.IsSettled(Start.AddSeconds(10)));
    }

    [Fact]
    public void EachTrackerWriteRestartsTheDelay()
    {
        var gate = new TrackerDataSettleGate(TimeSpan.FromSeconds(10));
        gate.Observe(Fingerprint(length: 100), Start);
        gate.Observe(Fingerprint(length: 200), Start.AddSeconds(8));

        Assert.False(gate.IsSettled(Start.AddSeconds(12)));
        Assert.True(gate.IsSettled(Start.AddSeconds(18)));
    }

    [Fact]
    public void RepeatedIdenticalFingerprintsDoNotRestartTheDelay()
    {
        var gate = new TrackerDataSettleGate(TimeSpan.FromSeconds(10));
        gate.Observe(Fingerprint(length: 100), Start);
        gate.Observe(Fingerprint(length: 100), Start.AddSeconds(5));
        gate.Observe(Fingerprint(length: 100), Start.AddSeconds(9));

        Assert.True(gate.IsSettled(Start.AddSeconds(10)));
    }

    [Fact]
    public void WriteAheadLogChangesCountAsTrackerWrites()
    {
        var gate = new TrackerDataSettleGate(TimeSpan.FromSeconds(10));
        gate.Observe(Fingerprint(length: 100, walLength: 0), Start);
        gate.Observe(Fingerprint(length: 100, walLength: 4096), Start.AddSeconds(6));

        Assert.False(gate.IsSettled(Start.AddSeconds(12)));
    }

    [Fact]
    public void RejectsNegativeDelay()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new TrackerDataSettleGate(TimeSpan.FromSeconds(-1)));

    private static SubmarineTrackerDataFingerprint Fingerprint(long length, long walLength = 0)
        => new(
            "submarine-sqlite.db",
            new TrackerFileFingerprint(true, length, 1),
            new TrackerFileFingerprint(walLength > 0, walLength, walLength > 0 ? 2 : 0));
}
