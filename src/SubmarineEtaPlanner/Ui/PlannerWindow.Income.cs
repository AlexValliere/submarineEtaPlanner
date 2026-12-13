using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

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
        foreach (var mode in new[] { IncomeDisplayMode.History, IncomeDisplayMode.Projection, IncomeDisplayMode.Balances })
        {
            if (mode != IncomeDisplayMode.History) PlannerUi.SameLineIfFits(mode.ToString());
            if (PlannerUi.SegmentedButton($"income-mode-{mode}", mode.ToString(), this.configuration.IncomeDisplayMode == mode))
            {
                this.configuration.IncomeDisplayMode = mode;
                this.saveConfiguration();
            }
        }
        ImGui.Spacing();
        if (this.incomeFcScope is { } scope)
        {
            var selected = VisibleFreeCompanies(currentSnapshot).FirstOrDefault(fc => fc.FcIdKey == scope);
            if (selected is null) this.incomeFcScope = null;
            else
            {
                PlannerUi.WrappedText($"FC scope: {selected.DisplayName}", PlannerUi.Teal);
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
        PlannerUi.WrappedText("Gross NPC value · Gil per salvage return counts only voyages that brought back tracked accessories.", PlannerUi.Muted);
        PlannerUi.Tooltip("The daily average uses elapsed days since the first tracked salvage return in the selected period, with a minimum of 24 hours. Costs are excluded. Recorded salvage is not guaranteed income.");
        ImGui.BeginDisabled(this.incomeFcScope is not null);
        DrawIncomeViewButton("All fleets", IncomeView.AllFleets);
        PlannerUi.SameLineIfFits("Leveling");
        DrawIncomeViewButton("Leveling", IncomeView.Leveling);
        PlannerUi.SameLineIfFits("Farming");
        DrawIncomeViewButton("Farming", IncomeView.Farming);
        ImGui.EndDisabled();
        PlannerUi.SameLineIfFits("", 190f * ImGuiHelpers.GlobalScale);
        DrawIncomeSortCombo();
        ImGui.Spacing();
        DrawIncomePeriodButtons();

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

        DrawIncomeSummary(metrics, now, period);
        ImGui.Spacing();
        DrawIncomeChart(currentSnapshot.FreeCompanies, includedFcIds, period, now);
        ImGui.Spacing();
        var modeLabel = this.incomeFcScope is not null ? "selected FC · all roles" : this.configuration.IncomeView switch
        {
            IncomeView.Leveling => "with leveling submarines",
            IncomeView.Farming => "with farming submarines",
            _ => "all roles",
        };
        ImGui.TextColored(
            PlannerUi.Muted,
            $"{metrics.Count} FC{(metrics.Count == 1 ? string.Empty : "s")} shown of {allProjections.Count} visible · {modeLabel}");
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

        ImGui.Spacing();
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
        ImGui.Spacing();
        DrawFavoriteControl(projection.State.FcIdKey);
        if (this.expandIncomeFc == projection.State.FcIdKey)
        {
            ImGui.SetNextItemOpen(true, ImGuiCond.Always);
            this.expandIncomeFc = null;
        }
        var origin = ImGui.GetCursorScreenPos();
        var style = ImGui.GetStyle();
        var paddingY = Math.Max(0f, (layout.HeaderHeight - ImGui.GetTextLineHeight()) / 2f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(style.FramePadding.X, paddingY));
        ImGui.PushStyleColor(ImGuiCol.Header, PlannerUi.PanelBackgroundAlt);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, PlannerTheme.Hover);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, PlannerTheme.Selected);
        var open = ImGui.CollapsingHeader($"###{presentation.WidgetId}");
        ImGui.PopStyleColor(3);
        ImGui.PopStyleVar();
        DrawIncomeHeaderFields(origin, layout, presentation);
        DrawIncomeHeaderTooltip(projection, metric);
        if (!open)
            return;

        ImGui.Spacing();
        DrawFcShortcuts(projection.State.FcIdKey);
        if (IncomeHistoryPresentation.FleetNotice(metric) is { } notice)
            PlannerUi.WrappedText(notice, metric.History.Status == IncomeHistoryReadStatus.Available ? PlannerUi.Muted : PlannerUi.Amber);
        if (metric.VoyageCount > 0)
            PlannerUi.WrappedText($"Salvage coverage · {FormatIncomeDate(metric.FirstReturnAtUtc)} – {FormatIncomeDate(metric.LastReturnAtUtc)} · Gross NPC value before costs.", PlannerUi.Muted);
        DrawIncomeSubmarineTable(metric);
    }

    private void DrawIncomeSubmarineTable(IncomeFcMetrics metric)
    {
        var rows = metric.Submarines.Select(sub => (Sub: sub, Values: IncomeHistoryValues.ForSubmarine(sub, metric.History))).ToArray();
        var layout = CalculateResponsiveTableLayout(
            ImGui.GetContentRegionAvail().X,
            new ResponsiveTableColumn("Submarine", metric.Submarines.Select(submarine => submarine.Name), 120, 220, Flexible: true),
            new ResponsiveTableColumn("Rank", metric.Submarines.Select(submarine => $"R{submarine.Rank}"), 44, 64),
            new ResponsiveTableColumn("Build", metric.Submarines.Select(submarine => submarine.CurrentBuild.Code), 60, 100),
            new ResponsiveTableColumn("Gross gil", rows.Select(row => row.Values.GrossGil), 88, 160),
            new ResponsiveTableColumn("Avg / day", rows.Select(row => row.Values.RecordedAverageGilPerDay), 88, 145),
            new ResponsiveTableColumn("Salvage returns", rows.Select(row => row.Values.SalvageReturns), 105, 150),
            new ResponsiveTableColumn("Gil / salvage return", rows.Select(row => row.Values.GilPerVoyage), 130, 180),
            new ResponsiveTableColumn("First salvage", metric.Submarines.Select(submarine => FormatIncomeDate(submarine.FirstReturnAtUtc)), 122, 170),
            new ResponsiveTableColumn("Last salvage", metric.Submarines.Select(submarine => FormatIncomeDate(submarine.LastReturnAtUtc)), 122, 170));
        // Reapply measured widths as the window changes; persisted manual widths can
        // otherwise override the allocation and squeeze the submarine names.
        var flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingFixedFit;
        if (layout.RequiresHorizontalScroll)
            flags |= ImGuiTableFlags.ScrollX;
        var tableHeight = CalculateTableHeight(metric.Submarines.Count, layout.RequiresHorizontalScroll);
        if (!ImGui.BeginTable(
            $"income-table-{metric.FcIdKey}",
            9,
            flags,
            new Vector2(-1, tableHeight),
            layout.RequiresHorizontalScroll ? layout.InnerWidth : 0f))
            return;

        SetupResponsiveTableColumns(layout);
        ImGui.TableSetupScrollFreeze(1, 1);
        ImGui.TableHeadersRow();
        foreach (var (submarine, values) in rows)
        {
            ImGui.TableNextRow();
            DrawTableText(submarine.Name);
            DrawTableText($"R{submarine.Rank}");
            ImGui.TableNextColumn();
            DrawCurrentBuild(submarine.CurrentBuild);
            DrawTableText(values.GrossGil, rightAligned: true);
            DrawTableText(values.RecordedAverageGilPerDay, rightAligned: true);
            DrawTableText(values.SalvageReturns, rightAligned: true);
            DrawTableText(values.GilPerVoyage, rightAligned: true);
            DrawTableText(FormatIncomeDate(submarine.FirstReturnAtUtc));
            DrawTableText(FormatIncomeDate(submarine.LastReturnAtUtc));
        }
        ImGui.EndTable();
    }

    private void DrawIncomeSummary(IReadOnlyList<IncomeFcMetrics> metrics, DateTimeOffset now, TimeSpan? period)
    {
        if (metrics.Count == 0) return;
        var summary = IncomeMetricsCalculator.Summarize(metrics, now, period);
        var incomplete = summary.HistoryUnavailable || summary.HistoryPartial;
        if (IncomeHistoryPresentation.Coverage(summary) is { } coverage)
            PlannerUi.WrappedText(coverage, incomplete ? PlannerUi.Amber : PlannerUi.Muted);
        if (incomplete)
        {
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
        if (!ImGui.BeginTable("income-summary", ImGui.GetContentRegionAvail().X < 680f * ImGuiHelpers.GlobalScale ? 2 : 4, ImGuiTableFlags.SizingStretchSame))
            return;
        ImGui.TableNextColumn(); PlannerUi.MetricCard(this.typography, "income-gross", FontAwesomeIcon.Coins,
            IncomeHistoryPresentation.SummaryGross(summary), summary.HistoryPartial ? "Known gross gil" : "Gross gil",
            incomplete ? PlannerUi.Amber : summary.RecordedReturnCount == 0 ? PlannerUi.Muted : PlannerUi.Green);
        ImGui.TableNextColumn(); PlannerUi.MetricCard(this.typography, "income-recorded-average", FontAwesomeIcon.CalendarDay, summary.CoveredDays == 0 ? "—" : ResultsViewState.FormatCompactGil((long)summary.RecordedAverageGilPerDay), "Recorded avg / day", PlannerUi.Teal);
        ImGui.TableNextColumn(); PlannerUi.MetricCard(this.typography, "income-voyage", FontAwesomeIcon.Ship, summary.VoyageCount == 0 ? "—" : ResultsViewState.FormatCompactGil((long)summary.GilPerVoyage), "Gil / salvage return", PlannerUi.Cyan);
        ImGui.TableNextColumn(); PlannerUi.MetricCard(this.typography, "income-fcs", FontAwesomeIcon.Building,
            $"{summary.AvailableFcCount} / {summary.FcCount}",
            summary.CoveredDays == 0 ? "FCs with readable history" : $"FCs included · {summary.CoveredDays:0.#} days averaged", PlannerUi.Muted);
        ImGui.EndTable();
    }

    private void DrawIncomePeriodButtons()
    {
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
