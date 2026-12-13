using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private static bool BeginIncomeDetailTable(string id, int rows, Range numericColumns, params ResponsiveTableColumn[] columns)
    {
        var layout = CalculateResponsiveTableLayout(ImGui.GetContentRegionAvail().X, columns);
        var flags = ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.RowBg |
            ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingFixedFit;
        if (layout.RequiresHorizontalScroll) flags |= ImGuiTableFlags.ScrollX;
        if (!ImGui.BeginTable(id, columns.Length, flags,
                new Vector2(-1, layout.RequiresHorizontalScroll ? CalculateTableHeight(rows, true) : 0f),
                layout.RequiresHorizontalScroll ? layout.InnerWidth : 0f)) return false;
        SetupResponsiveTableColumns(layout);
        ImGui.TableSetupScrollFreeze(1, 1);
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        var (start, length) = numericColumns.GetOffsetAndLength(columns.Length);
        for (var i = 0; i < columns.Length; ++i)
        {
            var label = columns[i].Label;
            if (label.StartsWith("##", StringComparison.Ordinal)) ImGui.TableNextColumn();
            else DrawTableText(label, rightAligned: i >= start && i < start + length);
        }
        return true;
    }

    private void DrawIncomeSubmarineTable(IncomeFcMetrics metric)
    {
        var subs = metric.Submarines;
        if (subs.Count == 0) return;
        var rows = subs.Select(sub => (Sub: sub, Values: IncomeHistoryValues.ForSubmarine(sub, metric.History))).ToArray();
        var summary = IncomeDetailSummary.ForHistory(subs);
        var common = new List<string>();
        var columns = new List<ResponsiveTableColumn>
        {
            new("Submarine", subs.Select(sub => sub.Name), 120, 220, Flexible: true),
        };
        if (summary.SharedRank) common.Add($"R{subs[0].Rank}");
        else columns.Add(new("Rank", subs.Select(sub => $"R{sub.Rank}"), 44, 64));
        if (summary.SharedBuild) common.Add(subs[0].CurrentBuild.Code);
        else columns.Add(new("Build", subs.Select(sub => sub.CurrentBuild.Code), 60, 100));
        if (common.Count > 0) PlannerUi.WrappedText(string.Join(" · ", common), PlannerUi.Muted);

        columns.Add(new("Gross gil", rows.Select(row => row.Values.GrossGil), 88, 160, Flexible: true));
        columns.Add(new("Avg / day", rows.Select(row => row.Values.RecordedAverageGilPerDay), 88, 145, Flexible: true));
        columns.Add(new("Salvage returns", rows.Select(row => row.Values.SalvageReturns), 105, 150, Flexible: true));
        columns.Add(new("Gil / salvage return", rows.Select(row => row.Values.GilPerVoyage), 130, 180, Flexible: true));
        if (BeginIncomeDetailTable($"income-table-{metric.FcIdKey}", subs.Count, ^4.., columns.ToArray()))
        {
            foreach (var (sub, values) in rows)
            {
                ImGui.TableNextRow();
                DrawTableText(sub.Name);
                if (!summary.SharedRank) DrawTableText($"R{sub.Rank}");
                if (!summary.SharedBuild)
                {
                    ImGui.TableNextColumn();
                    DrawCurrentBuild(sub.CurrentBuild);
                }
                DrawTableText(values.GrossGil, rightAligned: true);
                DrawTableText(values.RecordedAverageGilPerDay, rightAligned: true);
                DrawTableText(values.SalvageReturns, rightAligned: true);
                DrawTableText(values.GilPerVoyage, rightAligned: true);
            }
            ImGui.EndTable();
        }

        if (metric.VoyageCount == 0 || !ImGui.TreeNode($"Salvage dates###income-dates-{metric.FcIdKey}")) return;
        PlannerUi.WrappedText($"FC coverage · {FormatIncomeDate(metric.FirstReturnAtUtc)} – {FormatIncomeDate(metric.LastReturnAtUtc)}", PlannerUi.Muted);
        if (BeginIncomeDetailTable("salvage-dates", subs.Count, 0..0,
                new("Submarine", subs.Select(sub => sub.Name), 120, 220, Flexible: true),
                new("First salvage", subs.Select(sub => FormatIncomeDate(sub.FirstReturnAtUtc)), 122, 170, Flexible: true),
                new("Last salvage", subs.Select(sub => FormatIncomeDate(sub.LastReturnAtUtc)), 122, 170, Flexible: true)))
        {
            foreach (var sub in subs)
            {
                ImGui.TableNextRow();
                DrawTableText(sub.Name);
                DrawTableText(FormatIncomeDate(sub.FirstReturnAtUtc));
                DrawTableText(FormatIncomeDate(sub.LastReturnAtUtc));
            }
            ImGui.EndTable();
        }
        ImGui.TreePop();
    }

    private void DrawIncomeProjectionSubmarines(IncomeFcProjection fc, IncomeProjectionHorizon horizon)
    {
        var subs = fc.Submarines;
        if (subs.Count == 0) return;
        var first = subs[0];
        var summary = IncomeDetailSummary.ForProjection(subs);
        var common = new List<string>();
        var columns = new List<ResponsiveTableColumn>
        {
            new("Submarine", subs.Select(sub => sub.Name), 120, 220, Flexible: true),
        };
        if (summary.SharedBuild) common.Add(first.Build.Code);
        else columns.Add(new("Build", subs.Select(sub => sub.Build.Code), 60, 100));
        if (summary.SharedRoute) common.Add(FormatCompactRoute(first.Route));
        else columns.Add(new("Route", subs.Select(sub => FormatCompactRoute(sub.Route)), 85, 180));
        if (summary.SharedCycle) common.Add($"{FormatProjectionCycle(first.FullCycleDuration)} per cycle");
        else columns.Add(new("Full cycle", subs.Select(sub => FormatProjectionCycle(sub.FullCycleDuration)), 85, 135));
        if (summary.AllExact) common.Add(FormatProjectionBasis(first));
        else columns.Add(new("Basis", subs.Select(FormatProjectionBasis), 100, 140));
        if (common.Count > 0)
        {
            PlannerUi.WrappedText(string.Join(" · ", common), PlannerUi.Muted);
            if ((summary.SharedRoute || summary.SharedCycle) && ImGui.IsItemHovered())
            {
                PlannerUi.BeginTooltip();
                if (summary.SharedRoute) PlannerUi.WrappedText(ProjectionRouteSource(first));
                if (summary.SharedCycle) PlannerUi.WrappedText(ProjectionCycleBreakdown(first));
                PlannerUi.EndTooltip();
            }
        }

        columns.Add(new("Estimated gil", subs.Select(sub => FormatProjectedGil(sub.ProjectedGil(horizon))), 110, 185, Flexible: true));
        columns.Add(new("Gil / voyage", subs.Select(sub => FormatProjectedGil(sub.AverageGilPerVoyage)), 95, 160, Flexible: true));
        columns.Add(new("Samples", subs.Select(sub => sub.Sample.ReturnCount.ToString("N0")), 65, 100, Flexible: true));
        if (!BeginIncomeDetailTable($"projection-subs-{fc.FcIdKey}", subs.Count, ^3.., columns.ToArray())) return;
        foreach (var sub in subs)
        {
            ImGui.TableNextRow();
            DrawTableText(sub.Name);
            DrawIncomeProjectionSubmarineTooltip(sub, horizon);
            if (!summary.SharedBuild)
            {
                ImGui.TableNextColumn();
                DrawCurrentBuild(sub.Build);
            }
            if (!summary.SharedRoute)
            {
                DrawTableText(FormatCompactRoute(sub.Route));
                PlannerUi.Tooltip(ProjectionRouteSource(sub));
            }
            if (!summary.SharedCycle)
            {
                DrawTableText(FormatProjectionCycle(sub.FullCycleDuration));
                PlannerUi.Tooltip(ProjectionCycleBreakdown(sub));
            }
            if (!summary.AllExact)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, sub.IsApproximate || !sub.IsAvailable ? PlannerUi.Amber : PlannerUi.Muted);
                DrawTableText(FormatProjectionBasis(sub));
                ImGui.PopStyleColor();
                DrawIncomeProjectionSubmarineTooltip(sub, horizon);
            }
            DrawTableText(FormatProjectedGil(sub.ProjectedGil(horizon)), rightAligned: true);
            DrawIncomeProjectionSubmarineTooltip(sub, horizon);
            DrawTableText(FormatProjectedGil(sub.AverageGilPerVoyage), rightAligned: true);
            DrawIncomeProjectionSubmarineTooltip(sub, horizon);
            DrawTableText(sub.Sample.ReturnCount.ToString("N0"), rightAligned: true);
            DrawIncomeProjectionSubmarineTooltip(sub, horizon);
        }
        ImGui.EndTable();
    }

    private static string ProjectionRouteSource(IncomeSubmarineProjection sub) => sub.RouteSource switch
    {
        FarmingRouteSource.Pinned => "Pinned farming route",
        FarmingRouteSource.CurrentTrackerRoute => "Current SubmarineTracker route",
        _ => "No farming route is available.",
    };

    private static string ProjectionCycleBreakdown(IncomeSubmarineProjection sub)
        => $"Voyage {FormatProjectionCycle(sub.VoyageDuration)} · Collection delay {FormatProjectionCycle(sub.CollectionDelay)}";
}
