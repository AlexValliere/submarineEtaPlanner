using System.Globalization;

namespace SubmarineEtaPlanner.Planner;

/// <summary>Wrap whole entries, keeping a four-submarine group balanced at narrow widths.</summary>
internal readonly record struct ReturnSlotLayout(int Columns, int Rows, float Width, float Gap)
{
    public static ReturnSlotLayout Measure(int count, float availableWidth, float widestLabel, float scale)
    {
        var gap = 3f * scale;
        var capacity = (int)MathF.Floor((availableWidth - gap) / (widestLabel + gap * 2));
        var columns = Math.Clamp(capacity, 1, Math.Max(1, count));
        if (count == 4 && columns == 3) columns = 2;
        var rows = Math.Max(1, (count + columns - 1) / columns);
        return new(columns, rows, Math.Max(1f, (availableWidth - gap * (columns + 1)) / columns), gap);
    }
}

internal readonly record struct AgendaRowLayout(float TimeWidth, float IdentityWidth, bool Stacked)
{
    public static AgendaRowLayout Measure(float width, float longestTime, float gap, float scale)
    {
        var remaining = width - longestTime - gap;
        return remaining >= 200f * scale
            ? new(longestTime, remaining, false)
            : new(Math.Max(1f, width), Math.Max(1f, width), true);
    }
}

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

    // Keep the same positions as the rank list, even as the action order changes.
    public static OperationsReturn[] ForHeader(FcOperationalProjection fleet)
        => fleet.Submarines.OrderBy(sub => sub.SubmarineId)
            .Select(sub => Create(fleet.State, sub)).ToArray();

    public static IEnumerable<OperationsReturn> Timeline(
        IEnumerable<FcOperationalProjection> fleets, DateTimeOffset now, TimeSpan window)
        => Agenda(fleets, now, window).Upcoming;

    public static (OperationsReturn[] Ready, OperationsReturn[] Upcoming) Agenda(
        IEnumerable<FcOperationalProjection> fleets, DateTimeOffset now, TimeSpan window)
    {
        var returns = fleets.SelectMany(fc => fc.Submarines.Select(sub => Create(fc.State, sub)))
            .Where(item => item.Submarine.IsReturnDue || item.IsWithin(now, window))
            .OrderBy(item => item.ReturnAtUtc)
            .ThenBy(item => item.Fleet.FcIdKey, StringComparer.Ordinal)
            .ThenBy(item => item.Submarine.SubmarineId)
            .ToArray();
        return (returns.Where(item => item.Submarine.IsReturnDue).ToArray(),
            returns.Where(item => !item.Submarine.IsReturnDue).ToArray());
    }

    public string AgendaTimeLabel(OperationsTimeMode mode, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (ReturnAtUtc is not { } at) return StateLabel;
        if (Submarine.IsReturnDue) return $"{StateLabel} · {TimeZoneInfo.ConvertTime(at, zone):d MMM HH:mm}";
        var left = TimeLeftLabel(now);
        var local = LocalReturnLabel(now, zone);
        return mode == OperationsTimeMode.LocalReturn ? $"Soon · {local} · {left}" : $"Soon · {left} · {local}";
    }

    public string TimeLeftLabel(DateTimeOffset now)
    {
        if (ReturnAtUtc is not { } at || !IsUpcoming(now)) return StateLabel;
        var minutes = (at - now).Ticks / TimeSpan.TicksPerMinute;
        return minutes switch
        {
            0 => "<1m",
            < 60 => $"{minutes}m",
            _ => $"{minutes / 60}h {minutes % 60}m",
        };
    }

    public string LocalReturnLabel(DateTimeOffset now, TimeZoneInfo zone)
    {
        if (ReturnAtUtc is not { } at || !IsUpcoming(now)) return StateLabel;
        var local = TimeZoneInfo.ConvertTime(at, zone);
        return $"{LocalDay(local, TimeZoneInfo.ConvertTime(now, zone))} {LocalClock(local)}";
    }

    // Share only the day, never a return time. Mixed days or states label each slot individually.
    public static (string Day, string[] Slots) HeaderLabels(OperationsReturn[] slots,
        OperationsTimeMode mode, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (mode != OperationsTimeMode.LocalReturn)
            return (string.Empty, slots.Select(s => s.TimeLeftLabel(now)).ToArray());
        if (slots.Length > 1 && slots.All(s => s.IsUpcoming(now)))
        {
            var local = slots.Select(s => TimeZoneInfo.ConvertTime(s.ReturnAtUtc!.Value, zone)).ToArray();
            if (local.All(t => t.Date == local[0].Date))
                return (LocalDay(local[0], TimeZoneInfo.ConvertTime(now, zone)), local.Select(LocalClock).ToArray());
        }
        return (string.Empty, slots.Select(s => s.LocalReturnLabel(now, zone)).ToArray());
    }

    private static string LocalClock(DateTimeOffset local) => local.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string LocalDay(DateTimeOffset local, DateTimeOffset localNow)
        => (local.Date - localNow.Date).Days switch
        {
            0 => "Today",
            1 => "Tomorrow",
            >= 2 and < 7 => local.ToString("ddd", CultureInfo.InvariantCulture),
            _ => local.ToString("d MMM", CultureInfo.InvariantCulture),
        };

    private string StateLabel => Submarine.State switch
    {
        OperationalState.ReadyToCollect => "Ready",
        OperationalState.ReturnDue => "Check workshop",
        OperationalState.Idle when Submarine.EffectiveRole == EffectiveSubmarineRole.Paused => "Paused",
        OperationalState.Idle => "Idle",
        _ => "Syncing",
    };
}
