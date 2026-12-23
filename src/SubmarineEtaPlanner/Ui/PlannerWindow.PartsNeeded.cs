using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>The parts that are missing, for the next change of each submarine or for all changes to come.</summary>
public sealed partial class PlannerWindow
{
    private const string NeededHelp = "Leveling submarines are compared with your build profile. Farmers keep the parts they have, unless their FC has a farming build " +
        "or the profile changes at the target rank or later. A part a submarine keeps costs nothing. What the FC has in storage is used first, " +
        "then what comes off its other submarines, if they all gain ranks at the same pace. Nothing is taken from another FC.";
    // The order of the columns. The FC name comes before all of them.
    private static readonly PartNeedSort[] NeedColumns = [PartNeedSort.ToCraft, PartNeedSort.Have, PartNeedSort.Needed, PartNeedSort.NextChange];
    private PartNeedSort needSort;
    private (DateTimeOffset At, PartPlans? Plans, string Search, PartNeedSort Sort, int? Part) needKey;
    private NeedView? needView;
    private double partsCopiedUntil;
    private bool copiedWithFcs;

    /// <param name="Settled">FCs where nothing changes.</param>
    /// <param name="Ignored">FCs you chose not to craft for.</param>
    private sealed record NeedView(PartPlan[] Plans, PartNeedRow[] Rows, string[] Settled, string[] Ignored, PartBoard Board, long Highest,
        string? Ready, string? Unseen, string? Unplanned);

    private NeedView GetNeedView(PartPlans source)
    {
        var key = (this.fleetNow, source, this.partsSearch, this.needSort, this.chosenPart);
        if (this.needView is not null && this.needKey == key) return this.needView;
        var found = source.Shown.Where(plan => PartsMatch(plan.Fleet, plan.Sources)).ToArray();
        var plans = found.Where(plan => !plan.IgnoreForCrafting).ToArray();
        var board = PartBoard.Create(plans.SelectMany(plan => plan.Parts.Select(part => (plan.Fleet.FcIdKey, part.PartId, part.Missing))));
        // The chosen part can be gone after a refresh or a search.
        if (this.chosenPart is { } part && board.Find(part) is null) this.chosenPart = null;
        var all = plans.Select(plan => PartNeedRow.Create(plan, null)).ToArray();
        var rows = PartNeedRow.Order(this.chosenPart is null ? all.Where(row => row.Needed > 0 || row.Plan.Incomplete)
            : plans.Select(plan => PartNeedRow.Create(plan, this.chosenPart)).Where(row => row.ToCraft > 0),
            this.needSort, id => this.configuration.GetFcPreferences(id).Favorite);
        this.needKey = (this.fleetNow, source, this.partsSearch, this.needSort, this.chosenPart);
        return this.needView = new(plans, rows, PartsText.Tags(all.Where(row => row.Needed == 0 && !row.Plan.Incomplete).Select(row => row.Plan)),
            PartsText.Tags(found.Where(plan => plan.IgnoreForCrafting)), board, Math.Max(1, rows.Select(row => row.Needed).DefaultIfEmpty().Max()),
            PartsText.Ready(all), PartsText.Unseen(plans), PartsText.Unplanned(plans));
    }

    private void DrawPartsNeeded(string? pointed)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 8f * s;
        string[] labels = ["Next change", "Every change"];
        ImGui.SetCursorScreenPos(new Vector2(origin.X + ImGui.GetContentRegionAvail().X - Kit.SegmentsWidth(labels), origin.Y));
        this.everyPartChange = Kit.Segments("parts-scope", this.everyPartChange ? 1 : 0, labels) == 1;
        ImGui.SetCursorScreenPos(origin);
        var source = GetPartPlans();
        if (DrawNoPlannedParts(source)) return;
        var view = GetNeedView(source);
        var scope = this.everyPartChange ? "for every change to come" : "for the next change";
        var one = this.chosenPart is { } part ? view.Board.Find(part) : null;
        var y = DrawAnswer(one is not null ? PartsText.Parts(one.Total, one.PartId) : view.Board.Total == 0 ? "Nothing" : $"{view.Board.Total:N0} part{(view.Board.Total == 1 ? "" : "s")}",
            $"to craft {scope}", NeededHelp);
        if (view.Plans.Length == 0 && view.Ignored.Length == 0)
        {
            ImGui.SetCursorScreenPos(new Vector2(origin.X, y));
            DrawNoMatch(ref this.partsSearch);
            return;
        }
        var needing = one?.ByFc.Count ?? view.Plans.Count(plan => plan.Missing > 0);
        var sentence = view.Plans.Length == 0 ? $"{(view.Ignored.Length == 1 ? "This FC is" : "All of these FCs are")} left out of crafting."
            : needing == 0 ? $"{(view.Plans.Length == 1 ? "This FC has" : "Every FC has")} the parts it needs."
            : $"{needing} of {Kit.Count(view.Plans.Length, "FC")} {(needing == 1 ? "is" : "are")} short of {(one is null ? "parts" : "it")}, after using what each one has in storage.";
        y = Kit.Wrapped(origin.X, y, right - origin.X, sentence, PlannerTheme.Muted);
        if (view.Ready is not null) y = Kit.Wrapped(origin.X, y + 2f * s, right - origin.X, view.Ready, PlannerTheme.Teal);
        if (view.Unseen is not null) y = Kit.Wrapped(origin.X, y + 2f * s, right - origin.X, view.Unseen, PlannerTheme.Amber);
        if (view.Unplanned is not null) y = Kit.Wrapped(origin.X, y + 2f * s, right - origin.X, view.Unplanned, PlannerTheme.Amber);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y + 10f * s));
        ImGui.Dummy(new Vector2(1, 0));

        var columns = new[]
        {
            Column("To craft", view.Rows.Select(row => row.ToCraft.ToString("N0")), "Most parts to craft first", PlannerTheme.Part),
            Column("Have", view.Rows.Select(row => row.Have.ToString("N0")).Append("Not seen"), "In storage, or coming off another submarine in time. Most first", PlannerTheme.PartHeld),
            Column("Needed", view.Rows.Select(row => row.Needed.ToString("N0")), "Most parts needed first"),
            Column("Next change", view.Rows.Select(row => NextChange(row).Text), "What can be refitted now first, then what is due soonest"),
        };
        var layout = CreateFcLayout("parts", view.Plans.Select(plan => plan.Fleet).ToArray(), columns);
        // A long board and a small window: then the board scrolls away with the list instead of squeezing it.
        var together = view.Board.Total > 0 && ImGui.GetContentRegionAvail().Y - PartBoardHeight(view.Board) < 5 * FcRowHeight * s;
        var visible = together && BeginFcList("parts-needed");
        if (view.Board.Total > 0 && (visible || !together))
        {
            var marked = MarkedPartsFc("parts", view.Board, view.Rows.Select(row => row.Plan).ToArray(), pointed);
            DrawPartLinks(layout, view, scope);
            DrawPartBoardTitle(layout, view.Board, view.Plans, marked, "needs");
            DrawPartBoard(view.Board, layout, marked, cell => DrawPartShares(cell, $"{cell.Total:N0} to craft for {Kit.Count(cell.ByFc.Count, "FC")}", view.Plans, marked));
        }
        if (view.Rows.Length > 0 && (visible || !together))
            this.needSort = DrawFcHeadings(layout, columns, Array.IndexOf(NeedColumns, this.needSort)) is var chosen && chosen < 0 ? PartNeedSort.Company : NeedColumns[chosen];
        if (!together) visible = BeginFcList("parts-needed");
        if (visible)
        {
            foreach (var row in view.Rows) DrawNeedRow(view, row, layout);
            if (this.chosenPart is null) DrawUnlistedCompanies(view, layout);
        }
        EndFcList();
    }

    /// <summary>The list as text, and the profile it follows, on the same line as the board's title.</summary>
    private void DrawPartLinks(FcLayout layout, NeedView view, string scope)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var height = ImGui.GetFrameHeight();
        var x = layout.Right;
        bool Before(string id, string label, string tooltip, bool done = false)
        {
            x -= Kit.W(label);
            ImGui.SetCursorScreenPos(new Vector2(x, origin.Y));
            if (done) Kit.TextRight(x + Kit.W(label), MathF.Round(origin.Y + (height - Kit.Line) / 2), "Copied", PlannerTheme.Text);
            var clicked = !done && Kit.Link(id, label, height: height);
            if (!done) PlannerUi.Tooltip(tooltip);
            x -= 16f * s;
            return clicked;
        }
        var copied = ImGui.GetTime() < this.partsCopiedUntil;
        if (Before("parts-profile", "Build profile", "The builds your submarines change to, and at which rank"))
            OpenSettings(SettingsView.Builds);
        foreach (var withFcs in new[] { true, false })
        {
            if (!Before($"parts-copy-{withFcs}", withFcs ? "Copy with FCs" : "Copy list", withFcs ? "Copy every part as text, with how many each FC needs" : "Copy every part as text, for a note or a chat", copied && this.copiedWithFcs == withFcs)) continue;
            ImGui.SetClipboardText(PartsText.Copy(view.Plans, this.partsSearch.Trim() is { Length: > 0 } search ? $"{scope}, only FCs that match \"{search}\"" : scope, withFcs));
            this.partsCopiedUntil = ImGui.GetTime() + 2;
            this.copiedWithFcs = withFcs;
        }
        ImGui.SetCursorScreenPos(origin);
    }

    private static (string Text, Vector4 Color) NextChange(PartNeedRow row)
        => row.Plan.WaitingForTracker ? ("No data", PlannerTheme.Amber)
            : row.Ready > 0 ? ($"{row.Ready} ready", PlannerTheme.Teal)
            : row.Plan.Incomplete ? ("Check", PlannerTheme.Amber)
            : row.RanksAway is { } ranks ? (PartsText.When(ranks), ranks <= 0 ? PlannerTheme.Text : PlannerTheme.Muted) : ("–", Kit.Faint);

    private void DrawNeedRow(NeedView view, PartNeedRow need, FcLayout layout)
    {
        var plan = need.Plan;
        var row = BeginFcRow(plan.Fleet, layout);
        var unseen = plan.Sources.Length == 0;
        if (row.Visible)
        {
            if (need.Needed > 0) DrawFcBar(layout, (row.Min.Y + row.Max.Y) / 2, 8f, view.Highest, (need.ToCraft, PlannerTheme.Part), (need.Have, PlannerTheme.PartHeld));
            DrawFcCell(layout, 0, row.Text, need.ToCraft.ToString("N0"), need.ToCraft > 0 ? PlannerTheme.Text : Kit.Faint);
            DrawFcCell(layout, 1, row.Text, unseen && need.Have == 0 ? plan.Fleet.GameFreeCompanyId is > 0 ? "Not seen" : "–" : need.Have.ToString("N0"), unseen || need.Have == 0 ? Kit.Faint : PlannerTheme.Muted);
            DrawFcCell(layout, 2, row.Text, need.Needed.ToString("N0"), PlannerTheme.Muted);
            var (text, color) = NextChange(need);
            DrawFcCell(layout, 3, row.Text, text, color);
        }
        if (!row.Open) return;

        var s = Kit.S;
        var start = ImGui.GetCursorScreenPos().Y;
        var edge = layout.Right - 14f * s;
        var y = BeginFcDetail(plan.Fleet.FcIdKey, layout, PartsText.About(need), plan.WaitingForTracker ? PlannerTheme.Amber : PlannerTheme.Text);
        foreach (var part in plan.Parts.Where(part => part.Needed > 0 && (this.chosenPart is null || part.PartId == this.chosenPart)))
        {
            Kit.Rule(layout.Name, edge, y, .8f);
            var height = 28f * s;
            var line = MathF.Round(y + (height - Kit.Line) / 2);
            Kit.Text(layout.Name, line, Kit.Fit(SubmarineParts.Name(part.PartId), layout.Bar - layout.Name - 8f * s), PlannerTheme.Text);
            DrawFcBar(layout, y + height / 2, 5f, view.Highest, (part.Missing, PlannerTheme.Part), (part.Needed - part.Missing, PlannerTheme.PartHeld));
            DrawFcCell(layout, 0, line, part.Missing.ToString("N0"), part.Missing > 0 ? PlannerTheme.Text : Kit.Faint);
            DrawFcCell(layout, 1, line, (part.Needed - part.Missing).ToString("N0"), part.Missing < part.Needed ? PlannerTheme.Muted : Kit.Faint);
            DrawFcCell(layout, 2, line, part.Needed.ToString("N0"), PlannerTheme.Muted);
            y += height;
            if (PartsText.Where(plan, part) is { } where) y = Kit.Wrapped(layout.Name, y - 4f * s, edge - layout.Name, where, Kit.Faint) + 6f * s;
        }
        y = DrawRefits(plan, layout, y, edge);
        EndFcDetail(plan.Fleet.FcIdKey, start, y, layout);
    }

    private float DrawRefits(PartPlan plan, FcLayout layout, float y, float edge)
    {
        var s = Kit.S;
        var planned = plan.Refits.Count(refit => refit.IsPlanned);
        // Planned submarines all start from nothing and follow the same profile, so one line speaks for them.
        foreach (var refit in plan.Refits.Where(refit => !refit.IsPlanned).Concat(plan.Refits.Where(refit => refit.IsPlanned).Take(1)))
        {
            if (this.chosenPart is { } part && !refit.Changes.Any(change => change.Added.Contains(part))) continue;
            Kit.Rule(layout.Name, edge, y, .8f);
            const float height = 32f;
            var middle = y + height * s / 2;
            var line = MathF.Round(middle - Kit.Line / 2);
            var sub = refit.Submarine;
            var room = layout.Bar - 10f * s;
            var x = Kit.Text(layout.Name, line, Kit.Fit(refit.IsPlanned ? Kit.Count(planned, "planned submarine") : sub.Name, room - layout.Name), PlannerTheme.Text) + 8f * s;
            if (!refit.IsPlanned && x + Kit.W($"Rank {sub.Rank}") <= room) Kit.Text(x, line, $"Rank {sub.Rank}", Kit.Faint);
            x = layout.Bar;
            if (refit.Warning is { } warning)
            {
                y = Math.Max(y + height * s, Kit.Wrapped(x, line, edge - x, warning, PlannerTheme.Amber) + 7f * s);
                continue;
            }
            if (!refit.IsPlanned) x = DrawBuildTiles(x, middle, SubmarineParts.Slots(sub.BuildParts)) + 8f * s;
            if (refit.Changes.Count == 0) Kit.Text(x, line, refit.Paused ? "Paused, so it keeps its parts" : refit.KeepsParts ? "Farming, so it keeps its parts" : "Nothing changes", Kit.Faint);
            foreach (var change in refit.Changes)
            {
                SubmarineParts.TryParseFarmingBuild(change.Build, out var target);
                var ranks = change.Rank - sub.Rank;
                var when = ranks > 0 ? $"at rank {change.Rank}" : refit.IsPlanned ? "to start" : "now";
                var wide = Kit.W(when) + 7f * s + 4 * 26f * s;
                if (x > layout.Bar && x + wide > edge)
                {
                    x = layout.Bar;
                    middle += 25f * s;
                }
                x = Kit.Text(x, MathF.Round(middle - Kit.Line / 2), when, ranks > 0 ? PlannerTheme.Muted : PlannerTheme.Text) + 7f * s;
                var left = x;
                x = DrawBuildTiles(x, middle, SubmarineParts.Slots(target), change.Added);
                DrawChangeTooltip(new Vector2(left, middle - PartTileHeight * s / 2), new Vector2(x, middle + PartTileHeight * s / 2), change);
                x += 8f * s;
            }
            // One change has room for its words. With several, the filled tiles and the tooltip say it.
            if (refit.Changes.Count == 1)
            {
                var names = string.Join(", ", refit.Changes[0].Added.Select(SubmarineParts.Name));
                Kit.Text(x + 2f * s, MathF.Round(middle - Kit.Line / 2), Kit.Fit(names, edge - x - 2f * s), Kit.Faint);
            }
            y = middle + height * s / 2;
        }
        return y;
    }

    private static void DrawChangeTooltip(Vector2 min, Vector2 max, PartChange change)
    {
        if (!Kit.Pointed(min, max)) return;
        PlannerUi.BeginTooltip(280f * Kit.S);
        PlannerUi.WrappedText($"Fit {string.Join(", ", change.Added.Select(SubmarineParts.Name))}");
        if (change.Removed.Length > 0) PlannerUi.WrappedText($"Take off {string.Join(", ", change.Removed.Select(SubmarineParts.Name))}", PlannerTheme.Muted);
        PlannerUi.EndTooltip();
    }

    /// <summary>FCs without a row are still named, so none seems to be missing.</summary>
    private void DrawUnlistedCompanies(NeedView view, FcLayout layout)
    {
        var s = Kit.S;
        var y = ImGui.GetCursorScreenPos().Y + 10f * s;
        var width = layout.Right - layout.Name;
        if (view.Settled.Length > 0) y = Kit.Wrapped(layout.Name, y, width, $"Nothing changes for {string.Join(", ", view.Settled)}.", Kit.Faint) + 4f * s;
        if (view.Ignored.Length > 0)
        {
            y = Kit.Wrapped(layout.Name, y, width, $"Left out of crafting: {string.Join(", ", view.Ignored)}.", Kit.Faint) + 2f * s;
            ImGui.SetCursorScreenPos(new Vector2(layout.Name, y));
            if (Kit.Link("parts-ignored", "Change this under Planned FCs")) this.partsView = PartsView.Planned;
            y += Kit.Line + 6f * s;
        }
        ImGui.SetCursorScreenPos(new Vector2(layout.Left, y));
        ImGui.Dummy(new Vector2(1, 0));
    }
}
