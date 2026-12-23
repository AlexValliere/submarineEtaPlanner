namespace SubmarineEtaPlanner.Planner;

/// <summary>The Income page in words. Recorded gil is written out in full; a forecast is rounded, because it does not know more.</summary>
internal static class IncomeText
{
    private static readonly string[] Units = ["", "k", "m", "b"];

    /// <summary>Three digits, always the same number of them, so amounts line up under each other.</summary>
    public static string About(decimal gil)
    {
        var unit = 0;
        // 999,600 is one million here, not "1000k".
        while (unit < Units.Length - 1 && Math.Round(gil) >= 1000)
        {
            gil /= 1000;
            unit++;
        }
        var decimals = unit == 0 || Math.Round(gil, 1) >= 100 ? 0 : Math.Round(gil, 2) >= 10 ? 1 : 2;
        return gil.ToString($"N{decimals}") + Units[unit];
    }

    /// <summary>"LEVI", "LEVI and REEF" or "5 FCs", so a sentence never turns into a list.</summary>
    public static string Names(IReadOnlyList<string> tags, int most = 2) => tags.Count switch
    {
        0 => "",
        1 => tags[0],
        _ when tags.Count <= most => $"{string.Join(", ", tags.Take(tags.Count - 1))} and {tags[^1]}",
        _ => $"{tags.Count} FCs",
    };

    /// <summary>What the total says about a usual day and a usual return.</summary>
    public static string Earned(IncomeSummaryMetrics summary, DateTimeOffset now, TimeSpan? period, DateTimeOffset? first, TimeZoneInfo? zone = null)
    {
        if (summary.VoyageCount == 0)
            return $"{Returns(summary.RecordedReturnCount)}, {(summary.RecordedReturnCount == 1 ? "without" : "none with")} salvage.";
        // The average starts at the first return, so it says when that was if the period began much earlier.
        var late = period is { } span && first is { } at && at - (now - span) > TimeSpan.FromDays(2) ? $" The first return in that time was on {PlannerTime.Day(at, now, zone)}." : "";
        return $"About {About((decimal)summary.RecordedAverageGilPerDay)} a day and {About((decimal)summary.GilPerVoyage)} for each return with salvage, before fuel and repairs.{late}";
    }

    public static string EarnedBy(IncomeFcMetrics fc, DateTimeOffset now)
    {
        if (fc.History.Status != IncomeHistoryReadStatus.Available && fc.RecordedReturnCount == 0)
            return $"This FC's history could not be read. {fc.History.Reason}".TrimEnd();
        if (fc.RecordedReturnCount == 0) return "No returns in this period.";
        if (fc.VoyageCount == 0) return $"{Returns(fc.RecordedReturnCount)}, {(fc.RecordedReturnCount == 1 ? "without" : "none with")} salvage.";
        var share = fc.VoyageCount < fc.RecordedReturnCount ? $"{fc.VoyageCount:N0} of {Returns(fc.RecordedReturnCount)} brought salvage"
            : fc.VoyageCount == 1 ? "1 return, with salvage" : $"{Returns(fc.VoyageCount)}, all with salvage";
        return $"{share}. The last one was {PlannerTime.Ago(now - fc.LastReturnAtUtc!.Value)}.";
    }

    /// <summary>What the daily rate adds up to, next to what the same submarines really brought back.</summary>
    public static string Expected(IncomeProjectionTotals totals, decimal? recent)
    {
        if (totals.GilPerDay is not { } rate)
            return $"An estimate needs {IncomeProjectionCalculator.MinimumReturns} returns on the same route with the same stats, within {IncomeProjectionCalculator.HistoryDays} days.";
        var earned = recent is { } actual ? $" The same submarines earned {About(actual)} a day over the last {IncomeProjectionCalculator.HistoryDays} days." : "";
        return $"That makes {About(rate * 30)} in 30 days and {About(rate * 365)} in a year, before fuel and repairs.{earned}";
    }

    public static string? NotEstimated(IncomeProjectionTotals totals)
    {
        var missing = totals.FarmingSubmarines - totals.EstimatedSubmarines;
        if (missing == 0 || totals.EstimatedSubmarines == 0) return null;
        return $"{missing} of {totals.FarmingSubmarines} farming submarines {(missing == 1 ? "has" : "have")} no estimate yet and {(missing == 1 ? "is" : "are")} not counted.";
    }

    /// <summary>Only submarines that are part of the estimate, so both numbers describe the same boats.</summary>
    public static decimal? RecentPerDay(IEnumerable<IncomeSubmarineProjection> estimates, IncomeFcMetrics? recent)
    {
        if (recent is null) return null;
        var counted = estimates.Where(sub => sub.IsAvailable).Select(sub => sub.SubmarineId).ToHashSet();
        var subs = recent.Submarines.Where(sub => counted.Contains(sub.SubmarineId) && sub.VoyageCount > 0).ToArray();
        return subs.Length == 0 ? null : (decimal)subs.Sum(sub => sub.RecordedAverageGilPerDay);
    }

    public static string ExpectedOf(IncomeFcProjection fc, decimal? recent)
    {
        var count = fc.Totals.FarmingSubmarines;
        var subs = $"{count} farming submarine{(count == 1 ? "" : "s")}";
        if (fc.Totals.EstimatedSubmarines == 0) return $"{subs}, none with an estimate yet.";
        var who = fc.Totals.IsPartial ? $"{fc.Totals.EstimatedSubmarines} of {subs} have an estimate" : subs;
        return recent is { } actual ? $"{who}. {(fc.Totals.EstimatedSubmarines == 1 ? "It" : "They")} earned {About(actual)} a day over the last {IncomeProjectionCalculator.HistoryDays} days." : $"{who}.";
    }

    /// <summary>Which returns the average comes from. It decides how far to trust the number.</summary>
    public static string Evidence(IncomeSubmarineProjection sub, string route)
    {
        if (sub.UnavailableReason is { } reason) return Missing(sub, reason, route);
        var sample = sub.Sample;
        var rank = sample.MatchKind == IncomeProjectionMatchKind.PreviousRank ? $" at rank {sample.ReferenceRank}" : "";
        var trip = sub.FullCycleDuration is { } cycle ? $", sent again every {PlannerTime.Left(cycle)}" : "";
        return sample.Source == IncomeProjectionSampleSource.Own
            ? $"From its own {Returns(sample.ReturnCount)} on {route}{rank}{trip}"
            : $"From {Returns(sample.ReturnCount)} on {route}{rank} by submarines with the same stats{trip}";
    }

    private static string Missing(IncomeSubmarineProjection sub, string reason, string route)
        => sub.Route.Count == 0 || sub.FullCycleDuration is not { } cycle || cycle <= TimeSpan.Zero ? reason
            : $"No estimate yet: {(sub.ExactMatchingReturnCount == 0 ? "none" : sub.ExactMatchingReturnCount)} of the {IncomeProjectionCalculator.MinimumReturns} returns it needs on {route}";

    public static string Returns(int count) => $"{count:N0} return{(count == 1 ? "" : "s")}";
}

/// <summary>Round values for the lines behind the bars.</summary>
internal static class IncomeAxis
{
    public static IReadOnlyList<double> Lines(double maximum, int most = 4)
    {
        if (maximum <= 0 || most <= 0) return [];
        var rough = maximum / most;
        var unit = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var step = new[] { 1d, 2d, 2.5d, 5d, 10d }.First(factor => factor * unit >= rough * .999) * unit;
        return Enumerable.Range(1, most).Select(index => index * step).Where(value => value <= maximum).ToArray();
    }

    /// <summary>How the bars are named under the axis, counted back from the newest one.</summary>
    public static IEnumerable<int> Labels(int bars, float barWidth, float labelWidth)
    {
        var step = Math.Max(1, (int)Math.Ceiling(labelWidth / Math.Max(1f, barWidth)));
        for (var index = bars - 1; index >= 0; index -= step) yield return index;
    }
}
