using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>What the returns brought in, when, and which FC and submarine it came from.</summary>
public sealed partial class PlannerWindow
{
    private const string EarnedHelp = "The salvage SubmarineTracker recorded, at the price a shop pays for it. Other items, fuel and repairs are not counted.";
    private static readonly IncomePeriod[] IncomePeriods = [IncomePeriod.Days7, IncomePeriod.Days30, IncomePeriod.Days90, IncomePeriod.Days365, IncomePeriod.Lifetime];
    // The order of the columns. The FC name comes before all of them.
    private static readonly IncomeSort[] EarnedColumns = [IncomeSort.GrossGil, IncomeSort.RecordedAverageGilPerDay, IncomeSort.GilPerVoyage];
    private readonly IncomeHistoryCache incomeHistoryCache = new();
    private readonly IncomeChartCache incomeChartCache = new();
    private (DateTimeOffset At, string Search, IncomePeriod Period, IncomeSort Sort) earnedKey;
    private EarnedView? earnedView;

    private sealed record EarnedView(IReadOnlyList<IncomeFcMetrics> Metrics, IncomeSummaryMetrics Summary, IncomeChartSeries Chart,
        IReadOnlyDictionary<string, FcState> Fleets, TimeSpan? Period, DateTimeOffset? First, long Highest);

    private EarnedView GetEarnedView(EtaPlannerSnapshot current)
    {
        // Averages move with the clock, but not so fast that every frame needs them again.
        var key = (this.fleetNow, this.incomeSearch, this.configuration.IncomePeriod, this.configuration.IncomeSort);
        if (this.earnedView is not null && this.earnedKey == key) return this.earnedView;
        TimeSpan? period = this.configuration.IncomePeriod switch
        {
            IncomePeriod.Days7 => TimeSpan.FromDays(7),
            IncomePeriod.Days30 => TimeSpan.FromDays(30),
            IncomePeriod.Days90 => TimeSpan.FromDays(90),
            IncomePeriod.Days365 => TimeSpan.FromDays(365),
            _ => null,
        };
        var fleets = this.fleetVisits.Select(visit => visit.Fleet.State).Where(IncomeMatches)
            .ToDictionary(fc => fc.FcIdKey, StringComparer.OrdinalIgnoreCase);
        var metrics = IncomeMetricsOrdering.Order(
            this.incomeHistoryCache.Get(current.FreeCompanies, fleets.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase), period, this.fleetNow, this.catalog),
            this.configuration.IncomeSort, metric => this.configuration.GetFcPreferences(metric.FcIdKey).Favorite);
        var chart = this.incomeChartCache.Get(current.FreeCompanies, fleets.Keys, period, this.fleetNow, TimeZoneInfo.Local);
        this.earnedKey = key;
        return this.earnedView = new(metrics, IncomeMetricsCalculator.Summarize(metrics, this.fleetNow, period), chart, fleets, period,
            metrics.Min(metric => metric.FirstReturnAtUtc), metrics.Select(metric => metric.GrossGil).DefaultIfEmpty().Max());
    }

    private void DrawEarned(EtaPlannerSnapshot current, string? pointed)
    {
        var s = Kit.S;
        var view = GetEarnedView(current);
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 8f * s;
        var selected = Array.IndexOf(IncomePeriods, this.configuration.IncomePeriod);
        string[] labels = ["7 days", "30 days", "90 days", "1 year", "All"];
        ImGui.SetCursorScreenPos(new Vector2(origin.X + ImGui.GetContentRegionAvail().X - Kit.SegmentsWidth(labels), origin.Y));
        var chosen = Kit.Segments("income-period", selected, labels);
        if (chosen != selected)
        {
            this.configuration.IncomePeriod = IncomePeriods[chosen];
            this.saveConfiguration();
        }
        ImGui.SetCursorScreenPos(origin);
        var summary = view.Summary;
        var none = summary.RecordedReturnCount == 0;
        var context = view.Period is null ? view.First is { } since ? $"since {PlannerTime.Day(since, this.fleetNow)}" : "on record"
            : this.configuration.IncomePeriod == IncomePeriod.Days365 ? "in the last year" : $"in the last {(int)view.Period.Value.TotalDays} days";
        var y = DrawAnswer(summary.HistoryUnavailable ? "Unknown" : $"{summary.GrossGil:N0} gil", context, EarnedHelp);
        if (view.Metrics.Count == 0)
        {
            ImGui.SetCursorScreenPos(new Vector2(origin.X, y));
            DrawNoMatch(ref this.incomeSearch);
            return;
        }
        if (!none) y = Kit.Wrapped(origin.X, y, right - origin.X, IncomeText.Earned(summary, this.fleetNow, view.Period, view.First), PlannerTheme.Muted);
        else if (!summary.HistoryUnavailable) y = Kit.Wrapped(origin.X, y, right - origin.X, "No returns on record in this period.", PlannerTheme.Muted);
        y = DrawUnreadHistory(view, origin.X, y, right);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y + 12f * s));
        ImGui.Dummy(new Vector2(1, 0));
        if (none) return;

        // One open FC keeps its part marked while the pointer is on the chart. Without gil, or alone, there is no part to show.
        var open = view.Metrics.Where(metric => this.expandedSubmarines.Contains($"income:{metric.FcIdKey}")).Select(metric => metric.FcIdKey).Take(2).ToArray();
        var marked = pointed ?? (open.Length == 1 ? open[0] : null);
        if (view.Metrics.Count == 1 || view.Metrics.FirstOrDefault(metric => metric.FcIdKey == marked) is not { GrossGil: > 0 }) marked = null;
        DrawIncomeChart(view.Chart, view.Fleets, right, marked);
        DrawEarnedList(view);
    }

    /// <summary>History that could not be read is missing from the total, so it is named right under it.</summary>
    private float DrawUnreadHistory(EarnedView view, float x, float y, float right)
    {
        var unread = view.Metrics.Where(metric => metric.History.Status != IncomeHistoryReadStatus.Available).ToArray();
        if (unread.Length == 0) return y;
        var names = IncomeText.Names(unread.Select(metric => view.Fleets[metric.FcIdKey].FreeCompanyTag).ToArray());
        var text = view.Summary.HistoryUnavailable ? "SubmarineTracker's return history could not be read."
            : $"The return history of {names} could not be read and is not counted.";
        y = Kit.Wrapped(x, y + 2f * Kit.S, right - x, text, PlannerTheme.Amber);
        if (ImGui.IsItemHovered())
        {
            PlannerUi.BeginTooltip();
            foreach (var metric in unread.Take(6)) PlannerUi.WrappedText($"{metric.FcDisplayName}: {metric.History.Reason ?? "The history could not be read."}");
            PlannerUi.EndTooltip();
        }
        ImGui.SetCursorScreenPos(new Vector2(x, y + 3f * Kit.S));
        if (Kit.Link("income-source", "Check where the data comes from"))
            OpenSettings(SettingsView.Advanced);
        return ImGui.GetItemRectMax().Y;
    }

    private void DrawEarnedList(EarnedView view)
    {
        var columns = new[]
        {
            Column("Gil", view.Metrics.Select(metric => metric.GrossGil.ToString("N0")), "Most gil first"),
            Column("Per day", view.Metrics.Select(metric => metric.RecordedAverageGilPerDay.ToString("N0")), "Average for each day since the first return in this period"),
            Column("Per return", view.Metrics.Select(metric => metric.GilPerVoyage.ToString("N0")), "Average for each return that brought salvage"),
        };
        var layout = CreateFcLayout("income", view.Fleets.Values.ToArray(), columns);
        var sorted = Array.IndexOf(EarnedColumns, this.configuration.IncomeSort);
        var chosen = DrawFcHeadings(layout, columns, sorted);
        if (chosen != sorted)
        {
            this.configuration.IncomeSort = chosen < 0 ? IncomeSort.FcName : EarnedColumns[chosen];
            this.saveConfiguration();
        }
        if (BeginFcList("income-list"))
            foreach (var metric in view.Metrics) DrawEarnedRow(view, metric, layout);
        EndFcList();
    }

    private void DrawEarnedRow(EarnedView view, IncomeFcMetrics metric, FcLayout layout)
    {
        var row = BeginFcRow(view.Fleets[metric.FcIdKey], layout);
        var unread = metric.History.Status != IncomeHistoryReadStatus.Available;
        if (row.Visible)
        {
            var middle = (row.Min.Y + row.Max.Y) / 2;
            if (metric.VoyageCount == 0)
                Kit.Text(layout.Bar, row.Text, metric.RecordedReturnCount > 0 ? "No salvage" : unread ? "History not read" : "No returns", unread ? PlannerTheme.Amber : Kit.Faint);
            else DrawFcBar(layout, middle, 8f, view.Highest, (metric.GrossGil, PlannerTheme.Gil));
            DrawEarnedCells(layout, row.Text, metric.VoyageCount, metric.GrossGil, metric.RecordedAverageGilPerDay, metric.GilPerVoyage, PlannerTheme.Text);
        }
        if (!row.Open) return;

        var s = Kit.S;
        var start = ImGui.GetCursorScreenPos().Y;
        var y = BeginFcDetail(metric.FcIdKey, layout, IncomeText.EarnedBy(metric, this.fleetNow), unread ? PlannerTheme.Amber : PlannerTheme.Text);
        var height = 27f * s;
        foreach (var sub in metric.RecordedReturnCount == 0 ? [] : metric.Submarines)
        {
            Kit.Rule(layout.Name, layout.Right - 14f * s, y, .8f);
            var text = MathF.Round(y + (height - Kit.Line) / 2);
            DrawIncomeSubmarine(layout, text, sub.Name, sub.Rank, sub.CurrentBuild.Code);
            if (sub.VoyageCount == 0) Kit.Text(layout.Bar, text, sub.RecordedReturnCount > 0 ? "No salvage" : "No returns", Kit.Faint);
            else DrawFcBar(layout, y + height / 2, 5f, view.Highest, (sub.GrossGil, PlannerTheme.GilPart));
            DrawEarnedCells(layout, text, sub.VoyageCount, sub.GrossGil, sub.RecordedAverageGilPerDay, sub.GilPerVoyage, PlannerTheme.Muted);
            if (sub.VoyageCount > 0 && Kit.Pointed(new Vector2(layout.Name, y), new Vector2(layout.Right, y + height)))
            {
                PlannerUi.BeginTooltip(290f * s);
                PlannerUi.WrappedText($"{sub.Name}: {IncomeText.Returns(sub.VoyageCount)} with salvage");
                PlannerUi.WrappedText($"Now rank {sub.Rank}, {sub.CurrentBuild.Code}", PlannerTheme.Muted);
                PlannerUi.WrappedText($"First {PlannerTime.Exact(sub.FirstReturnAtUtc!.Value)}\nLast {PlannerTime.Exact(sub.LastReturnAtUtc!.Value)}", PlannerTheme.Muted);
                PlannerUi.EndTooltip();
            }
            y += height;
        }
        EndFcDetail(metric.FcIdKey, start, y, layout);
    }

    private static void DrawEarnedCells(FcLayout layout, float y, int returns, long gil, double perDay, double perReturn, Vector4 color)
    {
        if (returns == 0)
        {
            for (var column = 0; column < 3; column++) DrawFcCell(layout, column, y, "–", Kit.Faint);
            return;
        }
        DrawFcCell(layout, 0, y, gil.ToString("N0"), color);
        DrawFcCell(layout, 1, y, perDay.ToString("N0"), PlannerTheme.Muted);
        DrawFcCell(layout, 2, y, perReturn.ToString("N0"), PlannerTheme.Muted);
    }
}
