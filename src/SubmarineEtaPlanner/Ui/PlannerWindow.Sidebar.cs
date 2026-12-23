using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private const float SidebarWidth = 168f;
    private const float RailWidth = 48f;

    /// <summary>Navigation that also answers "is there anything to do?" from every page.</summary>
    private void DrawSidebar(bool rail)
    {
        var s = Kit.S;
        var ready = this.fleetVisits.Count(visit => visit.ReadyCount > 0);
        var leveling = this.fleetVisits.Count(visit => visit.Fleet.RoleSummary.HasLeveling);
        var setup = this.fleetVisits.Count(visit => visit.Fuel.NeedsSetup);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0, 2f * s));
        ImGui.Dummy(new Vector2(0, 4f * s));
        DrawNavigationItem(PlannerPage.Operations, FontAwesomeIcon.Ship, rail, Number(ready), PlannerTheme.Teal,
            ready > 0 ? $"{Kit.Count(ready, "FC")} ready for a visit" : "", filled: true);
        DrawNavigationItem(PlannerPage.Leveling, FontAwesomeIcon.ChartLine, rail, rail ? "" : Number(leveling), PlannerTheme.Muted,
            leveling > 0 ? $"{Kit.Count(leveling, "FC")} leveling" : "");
        DrawNavigationItem(PlannerPage.Unlocks, FontAwesomeIcon.Map, rail);
        ImGui.Dummy(new Vector2(0, 8f * s));
        DrawIncomeNavigation(rail);
        DrawNavigationItem(PlannerPage.Parts, FontAwesomeIcon.Boxes, rail);
        ImGui.Dummy(new Vector2(0, 8f * s));
        if (this.setupDraftDirty)
            DrawNavigationItem(PlannerPage.FcSetup, FontAwesomeIcon.Building, rail, "Unsaved", PlannerTheme.Amber, "This FC has changes you have not saved");
        else
            DrawNavigationItem(PlannerPage.FcSetup, FontAwesomeIcon.Building, rail, Number(setup), PlannerTheme.Amber,
                setup > 0 ? $"{Kit.Count(setup, "FC")} still need{(setup == 1 ? "s" : "")} a tank count or a farming route" : "");
        DrawNavigationItem(PlannerPage.Settings, FontAwesomeIcon.Cog, rail, SettingsDirty ? "Unsaved" : "", PlannerTheme.Amber,
            SettingsDirty ? "Settings have changes you have not saved" : "");
        ImGui.PopStyleVar();
        DrawSidebarStatus(rail);

        static string Number(int count) => count > 0 ? count.ToString() : "";
    }

    // The amount is its own target: it opens the balances behind it, while the row opens Income as it was left.
    private void DrawIncomeNavigation(bool rail)
    {
        var balances = this.headerGilOverview;
        var amount = rail || balances is null || !balances.ScopeKnown ? ""
            : balances.RecordedGil is { } gil ? ResultsViewState.FormatCompactGil(gil) + (balances.IsPartial ? "+" : "") : "";
        var origin = ImGui.GetCursorScreenPos();
        var width = amount.Length == 0 ? 0 : Kit.W(amount) + 16f * Kit.S;
        DrawNavigationItem(PlannerPage.Income, FontAwesomeIcon.Coins, rail, reserve: width);
        if (width == 0) return;
        var after = ImGui.GetCursorScreenPos();
        var min = new Vector2(origin.X + ImGui.GetWindowWidth() - 6f * Kit.S - width, origin.Y);
        var size = new Vector2(width, 34f * Kit.S);
        var clicked = Kit.Hit("##nav-balances", min, size);
        var hovered = ImGui.IsItemHovered();
        Kit.TextRight(min.X + width - 6f * Kit.S, min.Y + (size.Y - Kit.Line) / 2, amount, hovered ? PlannerTheme.Text : PlannerTheme.Muted);
        Kit.Focus(min, min + size);
        if (hovered) PlannerUi.DrawBalanceTooltip(balances!);
        ImGui.SetCursorScreenPos(after);
        if (clicked) OpenGlobalBalances();
    }

    private void DrawNavigationItem(PlannerPage page, FontAwesomeIcon icon, bool rail, string meta = "", Vector4 color = default,
        string help = "", bool filled = false, float reserve = 0)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos() + new Vector2(6f * s, 0);
        var size = new Vector2(ImGui.GetWindowWidth() - 12f * s, 34f * s);
        var selected = this.currentPage == page;
        if (Kit.Hit($"##nav-{page}", origin, size - new Vector2(reserve, 0)))
        {
            this.fleetReturn = null;
            this.currentPage = page;
        }
        var hovered = ImGui.IsItemHovered();
        var label = PageLabel(page);
        if (help.Length > 0 || rail) PlannerUi.Tooltip(!rail ? help : help.Length > 0 ? $"{label}: {help}" : label);
        if (selected || hovered) Kit.Fill(origin, origin + size, selected ? PlannerTheme.Input : PlannerTheme.Panel, 6);
        var middle = origin.Y + size.Y / 2;
        var ink = selected ? PlannerTheme.Text : PlannerTheme.Muted;
        Kit.Icon(new Vector2(rail ? origin.X + size.X / 2 : origin.X + 18f * s, middle), icon, ink);
        if (!rail) Kit.Text(origin.X + 36f * s, middle - Kit.Line / 2, label, ink);
        if (meta.Length > 0 && rail)
            Kit.Draw.AddCircleFilled(new Vector2(origin.X + size.X - 5f * s, origin.Y + 7f * s), 3.5f * s, Kit.U(color));
        else if (meta.Length > 0 && filled)
        {
            var right = origin.X + size.X - 7f * s;
            var width = Kit.W(meta) + 14f * s;
            Kit.Fill(new Vector2(right - width, middle - 10f * s), new Vector2(right, middle + 10f * s), color, 10);
            Kit.TextCenter(right - width / 2, middle - Kit.Line / 2, meta, PlannerTheme.Sidebar);
        }
        else if (meta.Length > 0) Kit.TextRight(origin.X + size.X - 12f * s, middle - Kit.Line / 2, meta, color);
        Kit.Focus(origin, origin + size, 6);
        ImGui.SetCursorScreenPos(new Vector2(origin.X - 6f * s, origin.Y + size.Y + ImGui.GetStyle().ItemSpacing.Y));
    }

    // Freshness is the same on every page, so it lives here once.
    private void DrawSidebarStatus(bool rail)
    {
        var s = Kit.S;
        var side = ImGui.GetFrameHeight();
        var refreshing = this.refreshTask is { IsCompleted: false };
        var status = ForecastStatusPresentation.Create(this.snapshot, this.getSubmarineTrackerState().IsAvailable,
            refreshing, this.lastError, this.trackerDataChanged, DateTimeOffset.UtcNow);
        var version = $"v{Plugin.DisplayVersion}";
        var left = ImGui.GetWindowPos().X;
        var bottom = ImGui.GetWindowPos().Y + ImGui.GetWindowHeight() - 8f * s;
        if (!rail)
        {
            bottom -= Kit.Line;
            Kit.Text(left + 14f * s, bottom, version, Kit.Faint);
            bottom -= 4f * s;
        }
        var y = bottom - side;
        ImGui.SetCursorScreenPos(new Vector2(left + (rail ? (RailWidth * s - side) / 2 : 8f * s), y));
        var tooltip = $"{(refreshing ? "Stop calculating" : "Recalculate every forecast")}\n{status.Detail}" + (rail ? $"\nSubmarine ETA Planner {version}" : "");
        if (Kit.IconButton("refresh", refreshing ? FontAwesomeIcon.Times : FontAwesomeIcon.SyncAlt, tooltip, status.NeedsAttention ? PlannerTheme.Amber : null))
        {
            if (refreshing)
            {
                this.pendingRefreshMode = null;
                this.refreshCancellation?.Cancel();
            }
            else QueueRefresh();
        }
        if (rail) return;
        var x = left + side + 12f * s;
        var width = left + ImGui.GetWindowWidth() - 8f * s - x;
        Kit.Text(x, y + (side - Kit.Line) / 2, Kit.Fit(status.Label, width), status.NeedsAttention ? PlannerTheme.Amber : PlannerTheme.Muted);
        if (Kit.Pointed(new Vector2(x, y), new Vector2(x + width, y + side)))
        {
            PlannerUi.BeginTooltip(280f * s);
            PlannerUi.WrappedText(status.Detail);
            PlannerUi.EndTooltip();
        }
    }

    // One name per page, wherever the page is mentioned.
    private static string PageLabel(PlannerPage page) => page switch
    {
        PlannerPage.Operations => "Fleet",
        PlannerPage.FcSetup => "FC setup",
        _ => page.ToString(),
    };

    private void DrawPageHeader()
    {
        Kit.Heading(this.typography, PageLabel(this.currentPage));
        DrawFleetReturn();
    }
}
