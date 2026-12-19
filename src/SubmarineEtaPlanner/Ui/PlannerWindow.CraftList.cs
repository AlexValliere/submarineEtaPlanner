using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private bool craftFullProfile;
    private bool showCraftBreakdown = true;
    private double craftCopiedUntil;

    private sealed record CraftLine(string Part, string Total, string Breakdown, string Details);
    private sealed record CraftListDisplay(int Visible, string Heading, string[] Warnings, CraftLine[] Lines);

    private CraftListDisplay BuildCraftList(PartPlan[] plans)
    {
        // The per-FC search field must never silently narrow a watchlist total.
        var visible = plans.Where(plan => this.configuration.IsFcVisible(plan.Fleet.FcIdKey)).ToArray();
        var summary = PartCraftSummary.Create(visible);
        var duplicateTags = visible.GroupBy(plan => plan.Fleet.FreeCompanyTag, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var duplicateNames = visible.GroupBy(plan => plan.Fleet.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string Label(FcState fc, bool includeWorld = false)
        {
            if (duplicateNames.Contains(fc.DisplayName))
                return $"{fc.DisplayName} ({fc.GameFreeCompanyId?.ToString() ?? "plan"})";
            return includeWorld || string.IsNullOrWhiteSpace(fc.FreeCompanyTag) || duplicateTags.Contains(fc.FreeCompanyTag)
                ? fc.DisplayName : fc.FreeCompanyTag;
        }
        string Share(PartCraftNeed need, bool includeWorld)
            => $"{need.Missing:N0} × {Label(need.Fleet, includeWorld)}{(need.IsEstimate ? "*" : "")}";
        static string Total(long count, bool estimate) => estimate ? $"Up to {count:N0}" : count.ToString("N0");

        var warnings = new List<string>();
        if (summary.Incomplete.Count > 0)
            warnings.Add("Partial totals. Check builds or Tracker sync for " +
                string.Join(", ", summary.Incomplete.Select(fc => Label(fc))) + ".");
        if (summary.IsEstimate)
            warnings.Add("* No stock scan for " + string.Join(", ", summary.Unobserved.Select(fc => Label(fc))) +
                ". Their quantities assume empty storage.");
        var lines = summary.Rows.Select(row => new CraftLine(
            SubmarineParts.Name(row.PartId), Total(row.Total, row.IsEstimate),
            string.Join("  ·  ", row.FreeCompanies.Select(need => Share(need, false))),
            string.Join("\n", row.FreeCompanies.Select(need => Share(need, true))))).ToArray();
        var heading = $"{Total(summary.Total, summary.IsEstimate)} {(summary.Total == 1 ? "part" : "parts")} to craft" +
                      $"  ·  {SourceCount(lines.Length, "part type")}  ·  {summary.FcCount} of {SourceCount(visible.Length, "FC")}";
        return new(visible.Length, heading, warnings.ToArray(), lines);
    }

    private void DrawCraftList(EtaPlannerSnapshot? current)
    {
        if (ImGui.RadioButton("Next change only", !this.craftFullProfile)) this.craftFullProfile = false;
        PlannerUi.SameLineIfFits("Full profile", ImGui.GetFrameHeight());
        if (ImGui.RadioButton("Full profile##craft-full", this.craftFullProfile)) this.craftFullProfile = true;
        PlannerUi.SameLineIfFits("FC breakdown", ImGui.GetFrameHeight());
        ImGui.Checkbox("FC breakdown", ref this.showCraftBreakdown);

        var cache = GetPartPlans(current);
        var list = cache.CraftList ??= BuildCraftList(cache.Plans);
#if PLANNER_DEV
        this.drawFleetCount = list.Visible;
#endif
        var hidden = cache.Plans.Length - list.Visible;
        if (hidden > 0)
            PlannerUi.WrappedText($"{SourceCount(hidden, "watched FC")} hidden in FC Setup and excluded.", PlannerUi.Muted);
        if (list.Visible == 0)
        {
            DrawWatchlistShortcut();
            return;
        }
        PlannerUi.WrappedText("All visible watched FCs. Each uses its own fitted parts and recorded stock.", PlannerUi.Muted);
        foreach (var warning in list.Warnings) PlannerUi.WrappedText(warning, PlannerUi.Amber);
        if (list.Lines.Length == 0)
        {
            PlannerUi.WrappedText(list.Warnings.Length == 0 ? "No missing parts for this plan." : "No known shortages in the available data.",
                list.Warnings.Length == 0 ? PlannerUi.Green : PlannerUi.Muted);
            return;
        }

        ImGui.AlignTextToFramePadding();
        PlannerUi.WrappedText(list.Heading, PlannerUi.Teal);
        PlannerUi.SameLineIfFits("Copy list");
        if (ImGui.Button("Copy list"))
        {
            var scope = cache.FullProfile ? "Full profile" : "Next change";
            var rows = list.Lines.Select(line => $"{line.Total} × {line.Part}" +
                (this.showCraftBreakdown ? $" — {line.Breakdown}" : ""));
            ImGui.SetClipboardText(string.Join(Environment.NewLine,
                new[] { $"{scope} · {list.Heading}" }.Concat(list.Warnings).Concat(rows)));
            this.craftCopiedUntil = ImGui.GetTime() + 2;
        }
        if (ImGui.GetTime() < this.craftCopiedUntil)
        {
            PlannerUi.SameLineIfFits("Copied");
            PlannerUi.WrappedText("Copied", PlannerUi.Green);
        }
        List<ResponsiveTableColumn> columns = [
            new("Part", list.Lines.Select(line => line.Part), 106, 250, FillRemaining: !this.showCraftBreakdown),
            new("To craft", list.Lines.Select(line => line.Total), 70, 120),
        ];
        if (this.showCraftBreakdown)
            columns.Add(new("By FC", [], 135, 500, Flexible: true, FillRemaining: true));
        if (!BeginIncomeDetailTable("craft-list", list.Lines.Length, 1..2, columns.ToArray())) return;
        foreach (var line in list.Lines)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(line.Part);
            PlannerUi.Tooltip(line.Details);
            ImGui.PushStyleColor(ImGuiCol.Text, PlannerUi.Amber);
            DrawTableText(line.Total, true);
            ImGui.PopStyleColor();
            if (!this.showCraftBreakdown) continue;
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(line.Breakdown);
            PlannerUi.Tooltip(line.Details);
        }
        ImGui.EndTable();
    }
}
