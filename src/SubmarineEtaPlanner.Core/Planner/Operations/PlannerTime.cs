using System.Globalization;

namespace SubmarineEtaPlanner.Planner;

/// <summary>One way to write a moment or a wait, so the same return reads the same on every page.</summary>
internal static class PlannerTime
{
    /// <summary>The clock today, the weekday within the week, the date after that.</summary>
    public static string When(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        var (local, today) = (Local(at, zone), Local(now, zone));
        return (local.Date - today.Date).Days switch
        {
            0 => local.ToString("HH:mm", CultureInfo.InvariantCulture),
            > 0 and < 7 => local.ToString("ddd HH:mm", CultureInfo.InvariantCulture),
            _ => Day(at, now, zone),
        };
    }

    public static string Day(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        var local = Local(at, zone);
        return local.ToString(local.Year == Local(now, zone).Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>Null when both ends read the same: a range of one day says nothing.</summary>
    public static string? Range(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        var (first, last) = (When(from, now, zone), When(to, now, zone));
        if (first == last) return null;
        // Two dates in the same later year only need it once.
        var year = $" {Local(to, zone).Year}";
        if (first.EndsWith(year, StringComparison.Ordinal) && last.EndsWith(year, StringComparison.Ordinal)) first = first[..^year.Length];
        return $"{first} to {last}";
    }

    /// <summary>For tooltips and exact answers. Includes the zone offset, which changes with daylight saving.</summary>
    public static string Exact(DateTimeOffset at, TimeZoneInfo? zone = null)
        => Local(at, zone).ToString("ddd d MMM yyyy HH:mm zzz", CultureInfo.InvariantCulture);

    /// <summary>For sentences that stay on screen for days, where "14:30" would no longer say which day.</summary>
    public static string Stamp(DateTimeOffset at, TimeZoneInfo? zone = null) => Local(at, zone).ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Rounds down, so a submarine is never shown as closer than it is by more than a minute.</summary>
    public static string Left(TimeSpan span)
    {
        if (span <= TimeSpan.Zero) return "now";
        var minutes = span.Ticks / TimeSpan.TicksPerMinute;
        return minutes switch
        {
            0 => "<1m",
            < 60 => $"{minutes}m",
            < 48 * 60 => $"{minutes / 60}h {minutes % 60:00}m",
            _ => $"{minutes / 1440}d {minutes / 60 % 24}h",
        };
    }

    /// <summary>For a forecast weeks away, where hours would claim more than it knows.</summary>
    public static string LeftAbout(TimeSpan span) => span.TotalDays < 14 ? Left(span) : $"{(int)span.TotalDays} days";

    public static string Ago(TimeSpan age) => age.TotalMinutes < 1 ? "just now"
        : age.TotalHours < 1 ? $"{(int)age.TotalMinutes}m ago"
        : age.TotalDays < 1 ? $"{(int)age.TotalHours}h ago"
        : $"{(int)age.TotalDays}d ago";

    private static DateTimeOffset Local(DateTimeOffset value, TimeZoneInfo? zone)
        => TimeZoneInfo.ConvertTime(value, zone ?? TimeZoneInfo.Local);
}
