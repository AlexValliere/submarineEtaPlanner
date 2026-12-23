using System.Globalization;

namespace SubmarineEtaPlanner.Planner;

/// <summary>What a round at one moment would find, and the nearest moments where that changes.</summary>
internal readonly record struct RoundSummary(DateTimeOffset At, int Submarines, int Companies, int Complete,
    DateTimeOffset? PreviousAt, DateTimeOffset? NextAt, int NextCount);

internal readonly record struct TimelineTick(DateTimeOffset At, string Label, bool Midnight);

/// <summary>Every return on one time axis, to choose when to play next.</summary>
internal static class ReturnTimeline
{
    private static readonly int[] SpanHours = [12, 24, 36, 48, 72];
    private static readonly int[] TickHours = [1, 2, 3, 6, 12, 24];

    // People plan in quarter hours, and every time zone is a whole number of them away from UTC.
    private static readonly long Quarter = TimeSpan.FromMinutes(15).Ticks;

    /// <summary>By when everyone is back, so any chosen time splits the rows into finished FCs above and waiting ones below.</summary>
    public static FleetVisit[] Order(IEnumerable<FleetVisit> visits)
        => visits.OrderBy(visit => visit.LastReturnAtUtc is not null ? 1 : visit.ReadyCount > 0 ? 0 : 2)
            .ThenBy(visit => visit.LastReturnAtUtc)
            .ThenByDescending(visit => visit.ReadyCount)
            .ThenBy(visit => visit.Fleet.State.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>The shortest axis that holds the last return. Anything beyond the longest one stays at its end.</summary>
    public static TimeSpan Span(IEnumerable<FleetVisit> visits, DateTimeOffset now)
    {
        // A little room keeps the last marker clear of the edge.
        var needed = ((visits.Max(visit => visit.LastReturnAtUtc) ?? now) - now).TotalHours * 1.02;
        return TimeSpan.FromHours(SpanHours.FirstOrDefault(hours => hours >= needed, SpanHours[^1]));
    }

    public static int ReadyAt(FleetVisit visit, DateTimeOffset at)
        => visit.ReadyCount + visit.Slots.Count(slot => slot.Kind == VisitSlotKind.Underway && slot.Return.ReturnAtUtc <= at);

    /// <summary>Someone to collect or send, and nobody left to wait for.</summary>
    public static bool CompleteAt(FleetVisit visit, DateTimeOffset at)
        => visit.LastReturnAtUtc is { } last ? last <= at : visit.ReadyCount > 0;

    public static RoundSummary At(IEnumerable<FleetVisit> visits, DateTimeOffset at)
    {
        var (submarines, companies, complete, nextCount) = (0, 0, 0, 0);
        DateTimeOffset? previous = null, next = null;
        foreach (var visit in visits)
        {
            var ready = ReadyAt(visit, at);
            submarines += ready;
            if (ready > 0) companies++;
            if (CompleteAt(visit, at)) complete++;
            foreach (var slot in visit.Slots)
            {
                if (slot.Kind != VisitSlotKind.Underway) continue;
                var stop = RoundUp(slot.Return.ReturnAtUtc!.Value);
                if (stop < at)
                {
                    if (!(previous >= stop)) previous = stop;
                }
                else if (stop > at)
                {
                    if (next == stop) nextCount++;
                    else if (!(next < stop)) (next, nextCount) = (stop, 1);
                }
            }
        }
        return new(at, submarines, companies, complete, previous, next, nextCount);
    }

    /// <summary>The first quarter hour at which a return counts.</summary>
    public static DateTimeOffset RoundUp(DateTimeOffset at) => new((at.UtcTicks + Quarter - 1) / Quarter * Quarter, TimeSpan.Zero);

    /// <summary>The nearest quarter hour, or null when that is not in the future.</summary>
    public static DateTimeOffset? Snap(DateTimeOffset at, DateTimeOffset now)
    {
        var nearest = new DateTimeOffset((at.UtcTicks + Quarter / 2) / Quarter * Quarter, TimeSpan.Zero);
        return nearest > now ? nearest : null;
    }

    /// <summary>Round local hours, with the weekday at midnight. Walks the wall clock, so a clock change moves the marks with it.</summary>
    public static IReadOnlyList<TimelineTick> Ticks(DateTimeOffset now, TimeSpan span, int maximum, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        var step = TickHours.FirstOrDefault(hours => span.TotalHours / hours <= maximum, TickHours[^1]);
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var wall = new DateTime(local.Year, local.Month, local.Day, local.Hour, 0, 0, DateTimeKind.Unspecified);
        var ticks = new List<TimelineTick>();
        // A clock change is at most a few hours, so this always reaches the end of the axis.
        for (var last = wall + span + TimeSpan.FromHours(4); wall < last; wall = wall.AddHours(1))
        {
            if (wall.Hour % step != 0 || zone.IsInvalidTime(wall)) continue;
            var at = new DateTimeOffset(wall, zone.GetUtcOffset(wall));
            if (at <= now || at > now + span) continue;
            var midnight = wall.Hour == 0;
            ticks.Add(new(at, wall.ToString(midnight ? "ddd" : "HH:mm", CultureInfo.InvariantCulture), midnight));
        }
        return ticks;
    }

    /// <summary>Joins neighbours that would overlap. It does not depend on the chosen time, so markers hold still under the pointer.</summary>
    public static IReadOnlyList<(int First, int Count)> Cluster(IReadOnlyList<float> positions, float gap)
    {
        var clusters = new List<(int First, int Count)>();
        for (var index = 0; index < positions.Count; index++)
        {
            if (index > 0 && positions[index] - positions[index - 1] < gap) clusters[^1] = (clusters[^1].First, clusters[^1].Count + 1);
            else clusters.Add((index, 1));
        }
        return clusters;
    }
}
