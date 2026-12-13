using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private readonly IncomeHistoryCache incomeHistoryCache = new();

    private void DrawIncomePage()
    {
        var currentSnapshot = EnsureFleetSnapshot();
        if (currentSnapshot is null)
            return;

        if (this.configuration.IncomeDisplayMode != IncomeDisplayMode.Balances)
            DrawFleetNotices(currentSnapshot);
        if (DrawNoVisibleFreeCompanies(currentSnapshot))
            return;
        DrawIncomeTabs();
        switch (this.configuration.IncomeDisplayMode)
        {
            case IncomeDisplayMode.History:
                DrawIncomePeriodButtons();
                break;
            case IncomeDisplayMode.Projection:
                DrawProjectionHorizonButtons();
                break;
            case IncomeDisplayMode.Balances:
                DrawIncomeContext("Last observed · Excludes retainers");
                break;
        }
        ImGui.Separator();
        if (this.incomeFcScope is { } scope)
        {
            var selected = VisibleFreeCompanies(currentSnapshot).FirstOrDefault(fc => fc.FcIdKey == scope);
            if (selected is null) this.incomeFcScope = null;
            else
            {
                PlannerUi.WrappedText(selected.DisplayName, PlannerUi.Teal);
                PlannerUi.SameLineIfFits("Show all FCs");
                if (ImGui.SmallButton("Show all FCs##clear-income-scope")) this.incomeFcScope = null;
            }
        }
        if (this.configuration.IncomeDisplayMode == IncomeDisplayMode.Balances)
        {
            DrawGilBalances(currentSnapshot);
            return;
        }
        if (this.configuration.IncomeDisplayMode == IncomeDisplayMode.Projection)
        {
            DrawIncomeProjection(currentSnapshot);
            return;
        }
        if (this.incomeFcScope is null)
        {
            DrawIncomeViewButton("All fleets", IncomeView.AllFleets);
            PlannerUi.SameLineIfFits("Leveling");
            DrawIncomeViewButton("Leveling", IncomeView.Leveling);
            PlannerUi.SameLineIfFits("Farming");
            DrawIncomeViewButton("Farming", IncomeView.Farming);
            PlannerUi.SameLineIfFits("", 190f * ImGuiHelpers.GlobalScale);
        }
        DrawIncomeSortCombo();

        var now = DateTimeOffset.UtcNow;
        var period = GetIncomePeriod();
        var allProjections = CreateProjections(currentSnapshot, now);
        var requiredMode = IncomeViewPreferences.RequiredMode(this.configuration.IncomeView);
        var filteredProjections = allProjections
            .Where(projection => this.incomeFcScope is { } scopeId
                ? projection.State.FcIdKey == scopeId : FleetPresentationFiltering.Includes(projection, requiredMode))
            .ToArray();
        var projections = filteredProjections.ToDictionary(item => item.State.FcIdKey);
        var includedFcIds = projections.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var metrics = IncomeMetricsOrdering.Order(
            this.incomeHistoryCache.Get(currentSnapshot.FreeCompanies, includedFcIds, period, now, this.catalog),
            this.configuration.IncomeSort,
            metric => this.configuration.GetFcPreferences(metric.FcIdKey).Favorite);

        DrawIncomeContext(this.incomeFcScope is not null ? "Selected FC · All roles"
            : $"{metrics.Count} of {allProjections.Count} FCs");
        if (metrics.Count == 0)
        {
            ImGui.Spacing();
            PlannerUi.Callout(
                "income-empty-filter",
                FontAwesomeIcon.InfoCircle,
                "No free companies match this filter",
                "Choose another role filter to include tracked income data.",
                PlannerUi.Muted);
            return;
        }

        DrawIncomeSummary(metrics, now, period);
        DrawIncomeChart(currentSnapshot.FreeCompanies, includedFcIds, period, now);
        var incomeHeaders = metrics.ToDictionary(
            metric => metric.FcIdKey,
            metric => IncomeFcHeaderPresentation.Create(
                projections[metric.FcIdKey],
                metric,
                false));
        var incomeLayout = CalculateIncomeHeaderLayout(incomeHeaders.Values, ImGui.GetContentRegionAvail().X - FavoriteControlWidth);
        DrawIncomeHeaderLegend(incomeLayout);
        foreach (var metric in metrics)
        {
            var projection = projections[metric.FcIdKey];
            DrawIncomeFleetGroup(projection, metric, incomeHeaders[metric.FcIdKey], incomeLayout);
        }
    }

    private void DrawIncomeFleetGroup(
        FcOperationalProjection projection,
        IncomeFcMetrics metric,
        IncomeFcHeaderPresentation presentation,
        CompactFcHeaderLayout layout)
    {
        var open = DrawIncomeFcHeader(projection.State.FcIdKey, presentation.WidgetId, presentation.FreeCompany,
            presentation.World, layout, out var origin);
        DrawCompactFcHeaderCell(origin, layout, 2, presentation.GrossGil, PlannerTheme.Text, rightAligned: true);
        DrawCompactFcHeaderCell(origin, layout, 3, presentation.RecordedAverageGilPerDay, PlannerTheme.Text, rightAligned: true);
        DrawCompactFcHeaderCell(origin, layout, 4, presentation.Voyages,
            metric.History.Status == IncomeHistoryReadStatus.Available ? PlannerTheme.Text : PlannerUi.Amber, rightAligned: true);
        DrawIncomeHeaderTooltip(projection, metric);
        if (!open)
            return;

        ImGui.Spacing();
        DrawFcShortcuts(projection.State.FcIdKey);
        if (IncomeHistoryPresentation.FleetNotice(metric) is { } notice)
            PlannerUi.WrappedText(notice, metric.History.Status == IncomeHistoryReadStatus.Available ? PlannerUi.Muted : PlannerUi.Amber);
        DrawIncomeSubmarineTable(metric);
    }

    private void DrawIncomeSummary(IReadOnlyList<IncomeFcMetrics> metrics, DateTimeOffset now, TimeSpan? period)
    {
        var summary = IncomeMetricsCalculator.Summarize(metrics, now, period);
        var incomplete = summary.HistoryUnavailable || summary.HistoryPartial;
        DrawIncomeCards("income-summary",
            new(FontAwesomeIcon.Coins, incomplete ? PlannerUi.Amber : PlannerUi.Green,
                summary.HistoryPartial ? "Known gross gil" : "Gross gil",
                IncomeHistoryPresentation.SummaryGross(summary), "Before costs"),
            new(FontAwesomeIcon.CalendarDay, PlannerUi.Teal, "Avg. gil / day",
                summary.CoveredDays == 0 ? "—" : ResultsViewState.FormatCompactGil((long)summary.RecordedAverageGilPerDay),
                summary.CoveredDays == 0 ? "No salvage period" : $"{summary.CoveredDays:0.#} days covered"),
            new(FontAwesomeIcon.Ship, PlannerUi.Cyan, "Gil / salvage return",
                summary.VoyageCount == 0 ? "—" : ResultsViewState.FormatCompactGil((long)summary.GilPerVoyage),
                IncomeHistoryPresentation.ReturnCoverage(summary)));
        if (!incomplete) return;
        if (IncomeHistoryPresentation.Coverage(summary) is { } coverage)
            PlannerUi.WrappedText(coverage, PlannerUi.Amber);
        var affected = metrics.First(fc => fc.History.Status != IncomeHistoryReadStatus.Available);
        var reason = IncomeHistoryPresentation.FleetNotice(affected);
        if (reason is not null) PlannerUi.WrappedText($"{affected.FcDisplayName} · {reason}", PlannerUi.Muted);
        var affectedCount = summary.FcCount - summary.AvailableFcCount;
        if (affectedCount > 1 && ImGui.IsItemHovered())
        {
            PlannerUi.BeginTooltip();
            foreach (var fc in metrics.Where(fc => fc.History.Status != IncomeHistoryReadStatus.Available).Take(6))
                PlannerUi.WrappedText($"{fc.FcDisplayName} · {IncomeHistoryPresentation.FleetNotice(fc)}");
            if (affectedCount > 6) PlannerUi.WrappedText($"And {affectedCount - 6} more. Expand an FC for details.", PlannerUi.Muted);
            PlannerUi.EndTooltip();
        }
        if (affected.History.Status == IncomeHistoryReadStatus.Unavailable)
            PlannerUi.WrappedText("Check the SubmarineTracker database in Settings → Data Source, then refresh.", PlannerUi.Muted);
    }

    private void DrawIncomePeriodButtons()
    {
        AlignIncomePeriods("7 days", "30 days", "90 days", "1 year", "Lifetime");
        DrawIncomePeriodButton("7 days", IncomePeriod.Days7);
        PlannerUi.SameLineIfFits("30 days");
        DrawIncomePeriodButton("30 days", IncomePeriod.Days30);
        PlannerUi.SameLineIfFits("90 days");
        DrawIncomePeriodButton("90 days", IncomePeriod.Days90);
        PlannerUi.SameLineIfFits("1 year");
        DrawIncomePeriodButton("1 year", IncomePeriod.Days365);
        PlannerUi.SameLineIfFits("Lifetime");
        DrawIncomePeriodButton("Lifetime", IncomePeriod.Lifetime);
    }

    private void DrawIncomeViewButton(string label, IncomeView view)
    {
        if (PlannerUi.SegmentedButton($"income-view-{view}", label, this.configuration.IncomeView == view))
        {
            this.configuration.IncomeView = view;
            this.saveConfiguration();
        }
    }

    private void DrawIncomePeriodButton(string label, IncomePeriod period)
    {
        if (PlannerUi.SegmentedButton($"income-period-{period}", label, this.configuration.IncomePeriod == period))
        {
            this.configuration.IncomePeriod = period;
            this.saveConfiguration();
        }
    }

    private void DrawIncomeSortCombo()
    {
        string[] labels = ["Gross gil", "Recorded avg / day", "Gil / salvage return", "FC name"];
        var value = this.configuration.IncomeSort;
        if (DrawEnumCombo("##income-sort", labels, ref value, 190f))
        {
            this.configuration.IncomeSort = value;
            this.saveConfiguration();
        }
    }

    private TimeSpan? GetIncomePeriod() => this.configuration.IncomePeriod switch
    {
        IncomePeriod.Days7 => TimeSpan.FromDays(7),
        IncomePeriod.Days30 => TimeSpan.FromDays(30),
        IncomePeriod.Days90 => TimeSpan.FromDays(90),
        IncomePeriod.Days365 => TimeSpan.FromDays(365),
        _ => null,
    };
}
