namespace SubmarineEtaPlanner.Planner;

/// <summary>One tracked voyage, independent of the FC's next action and future farming schedule.</summary>
internal readonly record struct OperationsReturn(
    FcState Fleet, SubmarineOperationalProjection Submarine, DateTimeOffset? ReturnAtUtc)
{
    public static OperationsReturn Create(FcState fleet, SubmarineOperationalProjection sub)
    {
        var tracked = fleet.Submarines.FirstOrDefault(item => item.SubmarineId == sub.SubmarineId);
        var at = tracked?.ReturnAtUtc;
        return new(fleet, sub, at == DateTimeOffset.MinValue ? null : at);
    }

    public bool IsUpcoming(DateTimeOffset now)
        => !Submarine.IsReturnDue && ReturnAtUtc > now;

    public bool IsWithin(DateTimeOffset now, TimeSpan window)
        => IsUpcoming(now) && ReturnAtUtc - now <= window;
}
