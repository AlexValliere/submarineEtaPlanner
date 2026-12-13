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
        => Submarine.State != OperationalState.ReadyToCollect && ReturnAtUtc > now;

    public bool IsWithin(DateTimeOffset now, TimeSpan window)
        => IsUpcoming(now) && ReturnAtUtc - now <= window;

    // Keep the same positions as the rank list, even as the action order changes.
    public static OperationsReturn[] ForHeader(FcOperationalProjection fleet)
        => fleet.Submarines.OrderBy(sub => sub.SubmarineId)
            .Select(sub => Create(fleet.State, sub)).ToArray();

    public static IEnumerable<OperationsReturn> Timeline(
        IEnumerable<FcOperationalProjection> fleets, DateTimeOffset now, TimeSpan window)
        => fleets.SelectMany(fc => fc.Submarines.Select(sub => Create(fc.State, sub)))
            .Where(item => item.IsWithin(now, window))
            .OrderBy(item => item.ReturnAtUtc)
            .ThenBy(item => item.Fleet.FcIdKey, StringComparer.Ordinal)
            .ThenBy(item => item.Submarine.SubmarineId);

    public string Label(DateTimeOffset now, TimeZoneInfo zone)
    {
        if (Submarine.State == OperationalState.ReadyToCollect) return "Ready";
        if (ReturnAtUtc is { } at && at > now)
        {
            var local = TimeZoneInfo.ConvertTime(at, zone);
            var days = (local.Date - TimeZoneInfo.ConvertTime(now, zone).Date).Days;
            var time = local.ToString("HH':'mm");
            return days > 0 ? $"{time}+{days}" : time;
        }
        if (Submarine.State != OperationalState.Idle) return "Syncing";
        return Submarine.EffectiveRole == EffectiveSubmarineRole.Paused ? "Paused" : "Idle";
    }
}
