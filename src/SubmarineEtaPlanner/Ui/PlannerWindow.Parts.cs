using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>Which parts to craft, where the stored ones are, and which FCs all of this is for.</summary>
public sealed partial class PlannerWindow
{
    private enum PartsView { ToCraft, Stored, Planned }

    /// <summary>One FC's part of every bar on the board, light enough to stand out from the rest of it.</summary>
    private static readonly Vector4 PartMark = Vector4.Lerp(PlannerTheme.Part, PlannerTheme.Text, .6f);
    private PartsView partsView;
    private string partsSearch = string.Empty;
    private bool everyPartChange;
    // Chosen on the board. The numbers and the list then speak about this part only.
    private int? chosenPart;
    private PartPlans? partPlans;
    private PartsQuestion? partsQuestion;
    private bool openPartsQuestion;

    /// <param name="Shown">What is planned for each FC on the list, without the ones hidden in FC setup.</param>
    /// <param name="Watched">Every FC on the list, hidden or not.</param>
    private sealed record PartPlans(EtaPlannerSnapshot? Snapshot, EtaSettings Settings, IReadOnlyList<PartObservation> Sources, bool EveryChange,
        PartPlan[] Shown, (PartCompany Company, FcState Fleet)[] Watched);

    private sealed record PartsQuestion(string Text, string Detail, string Confirm, FontAwesomeIcon Icon, Func<string?> Blocked, Action Do);

    private PartPlans GetPartPlans()
    {
        // Plans and saved stock stay usable before SubmarineTracker was ever read.
        var current = this.snapshot;
        var settings = this.configuration.Settings;
        var sources = this.partInventory.Observations;
        if (this.partPlans is { } known && ReferenceEquals(known.Snapshot, current) && ReferenceEquals(known.Settings, settings)
            && ReferenceEquals(known.Sources, sources) && known.EveryChange == this.everyPartChange) return known;
        var planner = new PartInventoryPlanner(settings, this.catalog.MaximumRank, sources);
        var watched = this.configuration.PartWatchlist.Resolve(current?.FreeCompanies ?? []).ToArray();
        var plans = watched.Where(item => this.configuration.IsFcVisible(item.Fleet.FcIdKey))
            .Select(item => planner.Plan(item.Fleet, this.configuration.GetFcPreferences(item.Fleet.FcIdKey), this.everyPartChange, item.TargetSize)
                with { WaitingForTracker = item.Waiting }).ToArray();
        return this.partPlans = new(current, settings, sources, this.everyPartChange, plans,
            this.configuration.PartWatchlist.Companies.Where(company => company.Watching).Zip(watched, (company, item) => (company, item.Fleet)).ToArray());
    }

    private void DrawPartsPage()
    {
        DrawPartsControls();
        if (this.partInventory.StorageStatus.Notice("Part records") is { } notice) PlannerUi.WrappedText(notice, PlannerTheme.Amber);
        ImGui.Dummy(new Vector2(1, 0));
        var pointed = this.pointedFc;
        this.pointedFc = null;
#if PLANNER_DEV
        this.drawFleetCount = GetPartPlans().Shown.Length;
#endif
        if (this.partsView == PartsView.ToCraft) DrawPartsNeeded(pointed);
        else if (this.partsView == PartsView.Stored) DrawPartsStored(pointed);
        else DrawPlannedCompanies();
        this.revealFc = null;
        DrawPartsQuestion();
    }

    private void DrawPartsControls()
    {
        var s = Kit.S;
        ImGui.SameLine(0, 18f * s);
        this.partsView = (PartsView)Kit.Segments("parts-view", (int)this.partsView, "To craft", "In storage", "Planned FCs");
        ImGui.SameLine();
        var right = ImGui.GetWindowWidth();
        var search = Math.Clamp(right - ImGui.GetCursorPosX(), 90f * s, 210f * s);
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), right - search));
        ImGui.SetNextItemWidth(search);
        ImGui.InputTextWithHint("##parts-search", "Find an FC or owner", ref this.partsSearch, 100);
        PlannerUi.Tooltip("Search by FC tag, world, submarine, character or retainer. The total then counts only what matches.");
    }

    private bool PartsMatch(FcState fleet, IEnumerable<PartObservation> sources)
        => FleetPresentationFiltering.MatchesSearch(fleet, this.partsSearch) || this.partsSearch.Trim() is { Length: > 0 } search &&
            sources.Any(source => source.CharacterName.Contains(search, StringComparison.OrdinalIgnoreCase) || source.RetainerName.Contains(search, StringComparison.OrdinalIgnoreCase));

    /// <summary>What stands in place of the list when there is nothing to plan for.</summary>
    /// <returns>True when the view ends here.</returns>
    private bool DrawNoPlannedParts(PartPlans plans)
    {
        if (plans.Shown.Length > 0) return false;
        var hidden = plans.Watched.Length;
        PlannerUi.WrappedText(hidden == 0 ? "No FC is on the list yet. You can plan parts before you have a house or a submarine."
            : $"{(hidden == 1 ? "The FC" : $"All {hidden} FCs")} on the list {(hidden == 1 ? "is" : "are")} hidden in FC setup, so no parts are counted.", PlannerTheme.Muted);
        if (Kit.Link("parts-choose", hidden == 0 ? "Choose the FCs to plan for" : "Look at the planned FCs", PlannerTheme.Teal)) this.partsView = PartsView.Planned;
        return true;
    }

    private void OpenPartsWatchlist()
    {
        this.currentPage = PlannerPage.Parts;
        this.partsView = PartsView.Planned;
        this.partsSearch = string.Empty;
        this.fleetReturn = null;
    }

    private static float PartBoardHeight(PartBoard board)
        => ImGui.GetFrameHeight() + 2f * Kit.S + Kit.Line + 5f * Kit.S + board.Rows.Length * (PartCellHeight + PartCellGap) * Kit.S + 7f * Kit.S;

    private const float PartCellHeight = 30f;
    private const float PartCellGap = 5f;

    /// <summary>Hull types down the side and the four places across, in the order of a build code. Choosing a part narrows the list to it.</summary>
    /// <param name="marked">The FC whose share is shown in every bar.</param>
    private void DrawPartBoard(PartBoard board, FcLayout layout, string? marked, Action<PartBoardCell> tooltip)
    {
        var s = Kit.S;
        var top = ImGui.GetCursorScreenPos().Y;
        var letters = layout.Left + 2f * s;
        var names = letters + board.Rows.Max(row => Kit.W(row.Letter)) + 9f * s;
        var left = names + board.Rows.Max(row => Kit.W(row.Name)) + 18f * s;
        var width = (layout.Right - left - 3 * 6f * s) / 4;
        var pad = 11f * s;
        string[] places = ["Hull", "Stern", "Bow", "Bridge"];
        for (var place = 0; place < 4; place++) Kit.Text(left + place * (width + 6f * s) + pad, top, places[place], Kit.Faint);
        var numbers = board.Rows.SelectMany(row => row.Cells).Max(cell => Kit.W((cell?.Total ?? 0).ToString("N0")));
        var y = top + Kit.Line + 5f * s;
        PartBoardCell? pointed = null;
        foreach (var row in board.Rows)
        {
            var text = MathF.Round(y + (PartCellHeight * s - Kit.Line) / 2);
            Kit.Text(letters, text, row.Letter, PlannerTheme.Text);
            Kit.Text(names, text, row.Name, PlannerTheme.Muted);
            for (var place = 0; place < 4; place++)
            {
                var min = new Vector2(left + place * (width + 6f * s), y);
                var max = min + new Vector2(width, PartCellHeight * s);
                if (row.Cells[place] is not { } cell)
                {
                    Kit.Fill(min, max, PlannerTheme.WithAlpha(PlannerTheme.Panel, .4f), 6);
                    continue;
                }
                var chosen = this.chosenPart == cell.PartId;
                if (Kit.Hit($"##part-{cell.PartId}", min, max - min)) this.chosenPart = chosen ? null : cell.PartId;
                var hovered = ImGui.IsItemHovered();
                if (hovered) pointed = cell;
                Kit.Fill(min, max, chosen || hovered ? PlannerTheme.Hover : PlannerTheme.Panel, 6);
                if (chosen) Kit.Outline(min, max, PlannerTheme.Muted, 6);
                Kit.Focus(min, max, 6);

                var share = marked is null ? cell.Total : cell.ByFc.GetValueOrDefault(marked);
                Kit.Text(min.X + pad, text, share == 0 ? "–" : share.ToString("N0"), share == 0 ? Kit.Faint : PlannerTheme.Text);
                var bar = min.X + pad + numbers + 10f * s;
                var room = max.X - pad - bar;
                if (room < 12f * s) continue;
                var middle = (min.Y + max.Y) / 2;
                void Bar(long count, Vector4 color) => Kit.Fill(new Vector2(bar, middle - 4f * s),
                    new Vector2(bar + Math.Max(2f * s, room * count / Math.Max(1, board.Highest)), middle + 4f * s), color, 2);
                Bar(cell.Total, marked is null ? PlannerTheme.Part : PlannerTheme.PartHeld);
                if (marked is not null && share > 0) Bar(share, PartMark);
            }
            y += (PartCellHeight + PartCellGap) * s;
        }
        if (pointed is not null) tooltip(pointed);
        ImGui.SetCursorScreenPos(new Vector2(layout.Left, y + 7f * s));
        ImGui.Dummy(new Vector2(1, 0));
    }

    /// <summary>What the board shows at the moment: one part, one FC's share, or how to get there.</summary>
    private void DrawPartBoardTitle(FcLayout layout, PartBoard board, IReadOnlyCollection<PartPlan> plans, string? marked, string verb)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var height = ImGui.GetFrameHeight();
        var x = origin.X;
        if (this.chosenPart is { } part)
        {
            ImGui.SetCursorScreenPos(origin);
            if (Kit.Clearable("chosen-part", SubmarineParts.Name(part), "Show every part again")) this.chosenPart = null;
            x = ImGui.GetItemRectMax().X + 12f * s;
        }
        var y = MathF.Round(origin.Y + (height - Kit.Line) / 2);
        if (marked is not null && plans.FirstOrDefault(plan => plan.Fleet.FcIdKey == marked) is { } fc)
        {
            Kit.Fill(new Vector2(x + 2f * s, y + Kit.Line / 2 - 4f * s), new Vector2(x + 10f * s, y + Kit.Line / 2 + 4f * s), PartMark, 2);
            x = Kit.Text(x + 17f * s, y, PartsText.Tags([fc])[0], PlannerTheme.Text);
            var count = board.Rows.SelectMany(row => row.Cells).Sum(cell => cell?.ByFc.GetValueOrDefault(marked) ?? 0);
            Kit.Text(x + 6f * s, y, $"{verb} {count:N0} of {board.Total:N0}", PlannerTheme.Muted);
        }
        else if (this.chosenPart is null)
            Kit.Text(x, y, plans.Count > 1 ? "Pick a part to see its FCs, or point at an FC to see its parts" : "Pick a part to see only that one", Kit.Faint);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, origin.Y + height + 2f * s));
    }

    private static void DrawPartShares(PartBoardCell cell, string total, IReadOnlyCollection<PartPlan> plans, string? marked)
    {
        PlannerUi.BeginTooltip(250f * Kit.S);
        PlannerUi.WrappedText(SubmarineParts.Name(cell.PartId));
        PlannerUi.WrappedText(total, PlannerTheme.Muted);
        ImGui.Spacing();
        var tags = plans.ToDictionary(plan => plan.Fleet.FcIdKey, plan => PartsText.Tags([plan])[0]);
        var rows = cell.ByFc.OrderByDescending(item => item.Value).ThenBy(item => tags[item.Key], StringComparer.OrdinalIgnoreCase).ToArray();
        var shown = rows.Take(5).Concat(rows.Skip(5).Where(item => item.Key == marked)).ToArray();
        var width = ImGui.GetContentRegionAvail().X;
        foreach (var (id, count) in shown)
        {
            var color = id == marked ? PlannerTheme.Text : PlannerTheme.Muted;
            var left = ImGui.GetCursorPosX();
            ImGui.TextColored(color, tags[id]);
            ImGui.SameLine(left + width - Kit.W(count.ToString("N0")));
            ImGui.TextColored(color, count.ToString("N0"));
        }
        if (rows.Length > shown.Length) PlannerUi.WrappedText($"and {Kit.Count(rows.Length - shown.Length, "more FC")}", Kit.Faint);
        PlannerUi.EndTooltip();
    }

    /// <summary>The FC the board should show: the one pointed at, or the only one that is open.</summary>
    private string? MarkedPartsFc(string page, PartBoard board, IReadOnlyCollection<PartPlan> plans, string? pointed)
    {
        if (plans.Count < 2) return null;
        var open = plans.Where(plan => this.expandedSubmarines.Contains($"{page}:{plan.Fleet.FcIdKey}")).Select(plan => plan.Fleet.FcIdKey).Take(2).ToArray();
        var marked = pointed ?? (open.Length == 1 ? open[0] : null);
        return marked is not null && board.Rows.Any(row => row.Cells.Any(cell => cell?.ByFc.ContainsKey(marked) == true)) ? marked : null;
    }

    private const float PartTileHeight = 20f;

    /// <summary>A build code as four tiles. The ones that have to be fitted are filled, so a change reads at a glance.</summary>
    /// <returns>The right edge.</returns>
    private static float DrawBuildTiles(float x, float middle, IReadOnlyList<int> slots, IReadOnlyCollection<int>? fitted = null)
    {
        var s = Kit.S;
        foreach (var id in slots)
        {
            var (type, modified) = SubmarineParts.TypeOf(id);
            var letter = id is >= 1 and <= 40 ? SubmarineParts.Letter(type, modified) : "?";
            var width = Math.Max(17f * s, Kit.W(letter) + 7f * s);
            var changed = fitted?.Contains(id) == true;
            var min = new Vector2(x, middle - PartTileHeight * s / 2);
            var max = new Vector2(x + width, middle + PartTileHeight * s / 2);
            Kit.Fill(min, max, changed ? PlannerTheme.PartHeld : PlannerTheme.Hover, 3);
            Kit.TextCenter((min.X + max.X) / 2, MathF.Round(middle - Kit.Line / 2), letter, changed ? PlannerTheme.Text : PlannerTheme.Muted);
            x += width + 2f * s;
        }
        return x;
    }

    private void AskAboutParts(PartsQuestion question)
    {
        this.partsQuestion = question;
        this.openPartsQuestion = true;
    }

    private void DrawPartsQuestion()
    {
        // Opened here rather than inside a row, so the popup and the dialog share one place in ImGui's ID stack.
        if (this.openPartsQuestion) ImGui.OpenPopup("Parts###parts-question");
        this.openPartsQuestion = false;
        ImGui.SetNextWindowSize(new Vector2(430f * Kit.S, 0), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("Parts###parts-question", ImGuiWindowFlags.AlwaysAutoResize)) return;
        if (this.partsQuestion is not { } question)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        PlannerUi.WrappedText(question.Text);
        PlannerUi.WrappedText(question.Detail, PlannerTheme.Muted);
        var blocked = question.Blocked();
        if (blocked is not null) PlannerUi.WrappedText(blocked, PlannerTheme.Amber);
        ImGui.Spacing();
        ImGui.BeginDisabled(blocked is not null);
        var confirmed = PlannerUi.IconButtonWithText("parts-confirm", question.Icon, question.Confirm);
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (PlannerUi.IconButtonWithText("parts-cancel", FontAwesomeIcon.Times, "Cancel") || confirmed)
        {
            if (confirmed) question.Do();
            this.partsQuestion = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }
}
