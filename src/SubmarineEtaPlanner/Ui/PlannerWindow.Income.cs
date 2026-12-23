using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>What the submarines earned, what they are expected to earn, and the gil there is. The three views share one layout.</summary>
public sealed partial class PlannerWindow
{
    private string incomeSearch = string.Empty;

    private void DrawIncomePage()
    {
        DrawIncomeControls();
        var current = EnsureFleetSnapshot();
        if (current is null) return;
        var mode = this.configuration.IncomeDisplayMode;
        if (mode != IncomeDisplayMode.Balances)
        {
            DrawFleetNotices(current);
            // Characters without an FC have gil too, so balances never depend on an FC being shown.
            if (DrawNoVisibleFreeCompanies(current)) return;
        }
        ImGui.Dummy(new Vector2(1, 0));
        var pointed = this.pointedFc;
        this.pointedFc = null;
        if (mode == IncomeDisplayMode.History) DrawEarned(current, pointed);
        else if (mode == IncomeDisplayMode.Projection) DrawForecast(current);
        else DrawBalances();
        this.revealFc = null;
    }

    private void DrawIncomeControls()
    {
        var s = Kit.S;
        ImGui.SameLine(0, 18f * s);
        var mode = (int)this.configuration.IncomeDisplayMode;
        var chosen = Kit.Segments("income-view", mode, "Earned", "Forecast", "Balances");
        if (chosen != mode)
        {
            this.configuration.IncomeDisplayMode = (IncomeDisplayMode)chosen;
            this.saveConfiguration();
        }
        ImGui.SameLine();
        var right = ImGui.GetWindowWidth();
        var search = Math.Clamp(right - ImGui.GetCursorPosX(), 90f * s, 210f * s);
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), right - search));
        ImGui.SetNextItemWidth(search);
        ImGui.InputTextWithHint("##income-search", "Find an FC or submarine", ref this.incomeSearch, 100);
        PlannerUi.Tooltip("Search by FC tag, world or submarine name. The total then counts only what matches.");
    }

    private bool IncomeMatches(FcState fc) => FleetPresentationFiltering.MatchesSearch(fc, this.incomeSearch);

    /// <summary>A submarine's name, then its rank and build as far as there is room.</summary>
    private static void DrawIncomeSubmarine(FcLayout layout, float y, string name, int rank, string build)
    {
        var s = Kit.S;
        var edge = layout.Bar - 10f * s;
        var x = Kit.Text(layout.Name, y, Kit.Fit(name, edge - layout.Name), PlannerTheme.Text) + 8f * s;
        foreach (var text in new[] { $"Rank {rank}", build })
        {
            if (x + Kit.W(text) > edge) return;
            x = Kit.Text(x, y, text, Kit.Faint) + 7f * s;
        }
    }
}
