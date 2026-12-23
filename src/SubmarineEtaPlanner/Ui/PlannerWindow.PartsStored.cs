using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>The spare parts that were seen, and in whose bags, chest or retainer they are.</summary>
public sealed partial class PlannerWindow
{
    private const string StoredHelp = "Bags are counted while you are logged in on your home world. Open every tab of the FC chest and each retainer's inventory for a couple of seconds, " +
        "also after you moved parts. The saddlebag, fitted parts and market listings are not counted.";
    private static readonly PartStockSort[] StockColumns = [PartStockSort.Chest, PartStockSort.Bags, PartStockSort.Retainers, PartStockSort.Total, PartStockSort.Seen];
    private PartStockSort stockSort;
    private (DateTimeOffset At, PartPlans? Plans, string Search, PartStockSort Sort, int? Part) stockKey;
    private StockView? stockView;

    private sealed record StockView(PartPlan[] Plans, PartStockRow[] Rows, string[] Unseen, PartBoard Board, long Highest, string Places);

    private StockView GetStockView(PartPlans source)
    {
        var key = (this.fleetNow, source, this.partsSearch, this.stockSort, this.chosenPart);
        if (this.stockView is not null && this.stockKey == key) return this.stockView;
        var plans = source.Shown.Where(plan => PartsMatch(plan.Fleet, plan.Sources)).ToArray();
        var board = PartBoard.Create(plans.SelectMany(plan => plan.Sources.SelectMany(place => place.Counts.Select(item => (plan.Fleet.FcIdKey, item.Key, (long)item.Value)))));
        if (this.chosenPart is { } part && board.Find(part) is null) this.chosenPart = null;
        var rows = PartStockRow.Order(plans.Where(plan => plan.Sources.Length > 0).Select(plan => PartStockRow.Create(plan, this.chosenPart))
            .Where(row => this.chosenPart is null || row.Total > 0), this.stockSort, id => this.configuration.GetFcPreferences(id).Favorite);
        var places = new[]
        {
            (Count: plans.Count(plan => plan.Sources.Any(place => place.IsChest)), Name: "FC chest"),
            (Count: plans.Sum(plan => plan.Sources.Count(place => place.IsCharacter)), Name: "character"),
            (Count: plans.Sum(plan => plan.Sources.Count(place => place.IsRetainer)), Name: "retainer"),
        }.Where(place => place.Count > 0).Select(place => Kit.Count(place.Count, place.Name)).ToArray();
        this.stockKey = (this.fleetNow, source, this.partsSearch, this.stockSort, this.chosenPart);
        return this.stockView = new(plans, rows, PartsText.Tags(plans.Where(plan => plan.Sources.Length == 0 && plan.Fleet.GameFreeCompanyId is > 0)),
            board, Math.Max(1, rows.Select(row => row.Total).DefaultIfEmpty().Max()), IncomeText.Names(places, 3));
    }

    private void DrawPartsStored(string? pointed)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 8f * s;
        var source = GetPartPlans();
        if (DrawNoPlannedParts(source)) return;
        var view = GetStockView(source);
        var one = this.chosenPart is { } part ? view.Board.Find(part) : null;
        var y = DrawAnswer(one is not null ? PartsText.Parts(one.Total, one.PartId) : view.Board.Total == 0 ? "No parts" : $"{view.Board.Total:N0} part{(view.Board.Total == 1 ? "" : "s")}",
            "in storage when last seen", StoredHelp);
        if (view.Plans.Length == 0)
        {
            ImGui.SetCursorScreenPos(new Vector2(origin.X, y));
            DrawNoMatch(ref this.partsSearch);
            return;
        }
        if (view.Places.Length > 0) y = Kit.Wrapped(origin.X, y, right - origin.X, $"Counted in {view.Places}.", PlannerTheme.Muted);
        if (view.Unseen.Length > 0)
            y = Kit.Wrapped(origin.X, y + 2f * s, right - origin.X, $"There may be more: log in on a character of {PartsText.Names(view.Unseen)}, then open the FC chest and the retainers.", PlannerTheme.Amber);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y + 10f * s));
        ImGui.Dummy(new Vector2(1, 0));

        static string Number(long? count) => count?.ToString("N0") ?? "Not seen";
        string Seen(PartStockRow row) => row.OldestAtUtc is { } at ? PlannerTime.Ago(this.fleetNow - at) : "–";
        var columns = new[]
        {
            Column("FC chest", view.Rows.Select(row => Number(row.Chest)), "Most in the FC chest first"),
            Column("Bags", view.Rows.Select(row => Number(row.Bags)), "Most in the characters' bags first"),
            Column("Retainers", view.Rows.Select(row => Number(row.Retainers)), "Most with retainers first"),
            Column("Total", view.Rows.Select(row => Number(row.Total)), "Most parts first"),
            Column("Seen", view.Rows.Select(Seen).Append("just now"), "Oldest count first"),
        };
        var layout = CreateFcLayout("stored", view.Plans.Select(plan => plan.Fleet).ToArray(), columns);
        var together = view.Board.Total > 0 && ImGui.GetContentRegionAvail().Y - PartBoardHeight(view.Board) < 5 * FcRowHeight * s;
        var visible = together && BeginFcList("parts-stored");
        if (view.Board.Total > 0 && (visible || !together))
        {
            var marked = MarkedPartsFc("stored", view.Board, view.Rows.Select(row => row.Plan).ToArray(), pointed);
            DrawPartBoardTitle(layout, view.Board, view.Plans, marked, "has");
            DrawPartBoard(view.Board, layout, marked, cell => DrawPartShares(cell, $"{cell.Total:N0} in the storage of {Kit.Count(cell.ByFc.Count, "FC")}", view.Plans, marked));
        }
        if (view.Rows.Length > 0 && (visible || !together))
            this.stockSort = DrawFcHeadings(layout, columns, Array.IndexOf(StockColumns, this.stockSort)) is var chosen && chosen < 0 ? PartStockSort.Company : StockColumns[chosen];
        if (!together) visible = BeginFcList("parts-stored");
        if (visible)
        {
            foreach (var row in view.Rows) DrawStockRow(view, row, layout);
            if (this.chosenPart is null && view.Unseen.Length > 0)
            {
                var end = Kit.Wrapped(layout.Name, ImGui.GetCursorScreenPos().Y + 10f * s, layout.Right - layout.Name, $"Never seen: {string.Join(", ", view.Unseen)}.", Kit.Faint);
                ImGui.SetCursorScreenPos(new Vector2(layout.Left, end));
                ImGui.Dummy(new Vector2(1, 0));
            }
        }
        EndFcList();
    }

    private void DrawStockRow(StockView view, PartStockRow stock, FcLayout layout)
    {
        var plan = stock.Plan;
        var row = BeginFcRow(plan.Fleet, layout);
        if (row.Visible)
        {
            if (stock.Total > 0) DrawFcBar(layout, (row.Min.Y + row.Max.Y) / 2, 8f, view.Highest, (stock.Total, PlannerTheme.Part));
            Cell(0, stock.Chest);
            Cell(1, stock.Bags);
            Cell(2, stock.Retainers);
            DrawFcCell(layout, 3, row.Text, stock.Total.ToString("N0"), stock.Total > 0 ? PlannerTheme.Text : Kit.Faint);
            DrawFcCell(layout, 4, row.Text, stock.OldestAtUtc is { } at ? PlannerTime.Ago(this.fleetNow - at) : "–", Kit.Faint);
        }
        if (!row.Open) return;

        var s = Kit.S;
        var start = ImGui.GetCursorScreenPos().Y;
        var missing = new[] { (stock.Chest, "the FC chest"), (stock.Bags, "a character's bags"), (stock.Retainers, "a retainer") }
            .Where(place => place.Item1 is null).Select(place => place.Item2).ToArray();
        var tabs = plan.Sources.Count(place => place.IsChest);
        var y = BeginFcDetail(plan.Fleet.FcIdKey, layout, missing.Length > 0 ? $"Not seen yet: {IncomeText.Names(missing, 3)}."
            : $"Seen: {Kit.Count(tabs, "tab")} of the FC chest, {Kit.Count(plan.Sources.Count(place => place.IsCharacter), "character")} and {Kit.Count(plan.Sources.Count(place => place.IsRetainer), "retainer")}.", PlannerTheme.Text);
        foreach (var place in plan.Sources.Where(place => this.chosenPart is not { } part || place.Counts.ContainsKey(part)))
            y = DrawPartSource(place, layout, y);
        EndFcDetail(plan.Fleet.FcIdKey, start, y, layout);

        void Cell(int column, long? count) => DrawFcCell(layout, column, row.Text, count?.ToString("N0") ?? "Not seen", count > 0 ? PlannerTheme.Muted : Kit.Faint);
    }

    private float DrawPartSource(PartObservation place, FcLayout layout, float y)
    {
        var s = Kit.S;
        var live = place.IsCharacter && this.partInventory.LiveCharacterId == place.CharacterId;
        Kit.Rule(layout.Name, layout.Right - 14f * s, y, .8f);
        var line = y + 7f * s;
        var column = place.Kind switch { PartSourceKind.Chest => 0, PartSourceKind.Character => 1, _ => 2 };
        var count = this.chosenPart is { } part ? place.Counts.GetValueOrDefault(part) : place.Counts.Values.Sum();
        Kit.Text(layout.Name, line, Kit.Fit(PartsText.Source(place), layout.Cells[0] - layout.Name - 60f * s), PlannerTheme.Text);
        DrawFcCell(layout, column, line, count.ToString("N0"), count > 0 ? PlannerTheme.Muted : Kit.Faint);
        DrawSeen(layout, 4, line, place.ObservedAtUtc, live);
        ImGui.SetCursorScreenPos(new Vector2(layout.Right - 28f * s, line + Kit.Line / 2 - ImGui.GetFrameHeight() / 2));
        if (Kit.IconButton($"forget-{place.SourceKey}", FontAwesomeIcon.Trash, live ? "This character is logged in, so its bags are counted right now."
                : "Forget this count, for example after a retainer was dismissed", Kit.Faint, enabled: !live))
            AskAboutParts(new($"Forget what was seen here: {PartsText.Source(place)}?", place.IsCharacter
                    ? "Nothing changes in game. The bags are counted again the next time you play this character. Its retainers stay counted."
                    : "Nothing changes in game. It is counted again the next time you open it.", "Forget", FontAwesomeIcon.Trash,
                () => this.partInventory.StorageStatus.WritesBlocked ? "The file with the part counts cannot be written. Restore access to it, then reload the plugin."
                    : this.partInventory.Observations.FirstOrDefault(item => item.SourceKey == place.SourceKey && item.FreeCompanyId == place.FreeCompanyId) is not { } now ? "This count is no longer there."
                    : now.ObservedAtUtc != place.ObservedAtUtc ? "This was counted again a moment ago. Close it in the game, then try again." : null,
                () => this.partInventory.ForgetObservation(place)));
        return Kit.Wrapped(layout.Name, line + Kit.Line + 2f * s, layout.Right - 14f * s - layout.Name, PartsText.Contents(place.Counts), Kit.Faint) + 8f * s;
    }
}
