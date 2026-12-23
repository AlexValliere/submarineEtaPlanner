using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>What one FC can discover next, then every sector on one map with the way to it.</summary>
public sealed partial class PlannerWindow
{
    private enum UnlockView { Tree, Map, List }

    private string? selectedUnlockFcId;
    private uint? selectedUnlockMapId;
    private uint? selectedUnlockSectorId;
    private uint? pointedUnlockSectorId;
    private string unlockSearch = string.Empty;
    private string unlockFcSearch = string.Empty;
    private bool remainingUnlocksOnly;
    private bool showAllNextUnlocks;
    private bool revealUnlockSector;
    private UnlockView unlockView;
    private UnlockGuide? unlockGuide;
    private (FcState State, int ToCollect, double Chance) unlockGuideKey;

    private readonly record struct UnlockColumns(float Left, float From, float To, float LeadsTo, float Status, float Right);

    private void DrawUnlocksPage()
    {
        var fleets = this.fleetVisits
            .OrderByDescending(visit => IsFavorite(visit.Fleet))
            .ThenBy(visit => visit.Fleet.State.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var guide = fleets.Length == 0 ? null : GetUnlockGuide(fleets);
        if (guide is not null) DrawUnlockTitle(fleets, guide);
        var current = EnsureFleetSnapshot();
        if (current is null) return;
        DrawFleetNotices(current);
        if (DrawNoVisibleFreeCompanies(current) || guide is null) return;
        if (guide.Presentation.Maps.Count == 0)
        {
            PlannerUi.Callout("unlock-no-maps", FontAwesomeIcon.Map, "No map data", "No submarine sectors are available in the current game data.", PlannerUi.Amber);
            return;
        }

        this.pointedUnlockSectorId = null;
        if (this.selectedUnlockSectorId is { } kept && !guide.Rows.ContainsKey(kept)) this.selectedUnlockSectorId = null;
        var map = SelectedUnlockMap(guide);
        var s = Kit.S;
        var searching = !string.IsNullOrWhiteSpace(this.unlockSearch);
        // One set of columns for every list on the page, with room for a scrollbar whether or not there is one.
        var left = ImGui.GetCursorScreenPos().X;
        var columns = CreateUnlockColumns(left, left + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 2f * s);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        DrawNextUnlocks(guide, columns);
        DrawUnlockBar(guide, map, searching);
        ImGui.Dummy(new Vector2(1, 6f * s));

        var footer = Kit.Line * 3 + 24f * s;
        var list = searching || this.unlockView == UnlockView.List;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, list ? Vector4.Zero : PlannerTheme.Panel);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, PlannerTheme.PanelRounding * s);
        if (ImGui.BeginChild(list ? "unlock-list" : "unlock-chart", new Vector2(-1, Math.Max(90f * s, ImGui.GetContentRegionAvail().Y - footer - 6f * s)), false,
                ImGuiWindowFlags.HorizontalScrollbar | ImGuiWindowFlags.NavFlattened))
        {
            if (searching) DrawUnlockSearch(guide, columns);
            else if (list) DrawUnlockList(guide, map, columns);
            else DrawUnlockChart(guide, map);
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
        ImGui.Dummy(new Vector2(1, 6f * s));
        DrawUnlockFooter(guide, searching ? guide.Rows.Values : map.Destinations.Select(item => guide.Rows[item.Destination.SectorId]), footer);
        ImGui.PopStyleVar();
    }

    private UnlockGuide GetUnlockGuide(IReadOnlyList<FleetVisit> fleets)
    {
        var visit = fleets.FirstOrDefault(item => item.Id == this.selectedUnlockFcId);
        if (visit is null)
        {
            // An FC with nothing left to find has no reason to be the first one shown.
            visit = fleets.FirstOrDefault(item => SectorsLeft(item.Fleet.State) > 0) ?? fleets[0];
            SelectUnlockFc(visit.Id);
        }
        var state = visit.Fleet.State;
        var waiting = visit.Slots.Where(slot => slot.Kind == VisitSlotKind.Ready).Select(slot => slot.Submarine.SubmarineId).ToHashSet();
        var key = (state, waiting.Aggregate(waiting.Count, (sum, id) => sum ^ HashCode.Combine(id)), this.configuration.Settings.UnlockSuccessProbability);
        if (this.unlockGuide is null || !ReferenceEquals(this.unlockGuideKey.State, state) || this.unlockGuideKey != key)
        {
            var presentation = UnlockMapPresentationBuilder.Build(state, this.routeSelectionCatalog.RouteDestinations, this.catalog.UnlockRules, this.fleetNow, waiting);
            this.unlockGuide = new UnlockGuide(state, presentation, this.configuration.Settings.UnlockSuccessProbability);
            this.unlockGuideKey = key;
        }
        return this.unlockGuide;
    }

    private void SelectUnlockFc(string fcId)
    {
        this.selectedUnlockFcId = fcId;
        this.selectedUnlockMapId = null;
        this.selectedUnlockSectorId = null;
        this.unlockSearch = string.Empty;
        this.showAllNextUnlocks = false;
        this.revealUnlockSector = true;
    }

    /// <summary>Opens where the next discovery is, so the first look already answers the question.</summary>
    private UnlockMapPresentation SelectedUnlockMap(UnlockGuide guide)
    {
        var maps = guide.Presentation.Maps;
        if (maps.FirstOrDefault(map => map.MapId == this.selectedUnlockMapId) is { } chosen) return chosen;
        var first = guide.Next.Count > 0 ? maps.FirstOrDefault(map => map.MapId == guide.Next[0].Target.Destination.MapId) : null;
        first ??= maps.FirstOrDefault(map => map.RemainingDestinations > 0) ?? maps[guide.Presentation.UnlockDataKnown ? ^1 : 0];
        this.selectedUnlockMapId = first.MapId;
        this.revealUnlockSector = true;
        return first;
    }

    /// <summary>Keeps a sector in view wherever it is, as if it had been clicked on its map.</summary>
    private void OpenUnlockSector(UnlockMapDestinationPresentation sector)
    {
        this.selectedUnlockSectorId = sector.Destination.SectorId;
        this.selectedUnlockMapId = sector.Destination.MapId;
        this.unlockSearch = string.Empty;
        this.revealUnlockSector = true;
    }

    private int? SectorsLeft(FcState state) => state.UnlockDataKnown
        ? this.routeSelectionCatalog.RouteDestinations.Count(sector => !state.UnlockedPoints.Contains(sector.SectorId) && !state.ExploredPoints.Contains(sector.SectorId))
        : null;

    private void DrawUnlockTitle(IReadOnlyList<FleetVisit> fleets, UnlockGuide guide)
    {
        var s = Kit.S;
        ImGui.SameLine(0, 16f * s);
        var origin = ImGui.GetCursorScreenPos();
        var right = ImGui.GetWindowPos().X + ImGui.GetWindowWidth();
        var height = ImGui.GetFrameHeight();
        var state = this.unlockGuideKey.State;
        var y = origin.Y + (height - Kit.Line) / 2;

        var min = origin;
        var world = Kit.Fit(state.World, 110f * s);
        var size = new Vector2(Kit.W(state.FreeCompanyTag) + (world.Length > 0 ? 8f * s + Kit.W(world) : 0) + 40f * s, height);
        if (Kit.Hit("##unlock-fc", min, size)) ImGui.OpenPopup("unlock-fc-list");
        var hovered = ImGui.IsItemHovered();
        Kit.Fill(min, min + size, hovered ? PlannerTheme.Hover : PlannerTheme.Input, 6);
        Kit.Focus(min, min + size, 6);
        PlannerUi.Tooltip("Choose another FC");
        var x = Kit.Text(min.X + 11f * s, y, state.FreeCompanyTag, PlannerTheme.Text);
        Kit.Text(x + 8f * s, y, world, PlannerTheme.Muted);
        Kit.Icon(new Vector2(min.X + size.X - 14f * s, min.Y + height / 2), FontAwesomeIcon.ChevronDown, PlannerTheme.Muted, .7f);
        DrawUnlockFcList(fleets, new Vector2(min.X, min.Y + height + 4f * s));

        var known = guide.Presentation.UnlockDataKnown;
        var progress = known ? $"{guide.Presentation.UnlockedDestinations} of {guide.Presentation.TotalDestinations} sectors open" : "";
        var left = min.X + size.X + 14f * s;
        var search = Math.Clamp(right - left - Kit.W(progress) - 20f * s, 110f * s, 210f * s);
        progress = Kit.Fit(progress, right - search - left - 12f * s);
        if (progress.Length > 1)
        {
            var end = new Vector2(Kit.Text(left, y, progress, PlannerTheme.Muted), y + Kit.Line);
            if (known && Kit.Pointed(new Vector2(left, y), end))
            {
                PlannerUi.BeginTooltip();
                PlannerUi.WrappedText($"{guide.Presentation.UnlockedDestinations} of {guide.Presentation.TotalDestinations} sectors open, {guide.Presentation.ExploredDestinations} visited, {guide.Presentation.RemainingDestinations} left to discover");
                PlannerUi.EndTooltip();
            }
        }
        ImGui.SetCursorScreenPos(new Vector2(right - search, origin.Y));
        ImGui.SetNextItemWidth(search);
        ImGui.InputTextWithHint("##unlock-search", "Find a sector", ref this.unlockSearch, 100);
        PlannerUi.Tooltip("Search every map by sector letter or name");
    }

    private void DrawUnlockFcList(IReadOnlyList<FleetVisit> fleets, Vector2 origin)
    {
        var s = Kit.S;
        ImGui.SetNextWindowPos(origin);
        ImGui.SetNextWindowSize(new Vector2(300f * s, 0));
        if (!ImGui.BeginPopup("unlock-fc-list")) return;
        if (ImGui.IsWindowAppearing())
        {
            this.unlockFcSearch = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##unlock-fc-search", "Find an FC or submarine", ref this.unlockFcSearch, 100);
        var left = ImGui.IsItemDeactivated();
        var enter = left && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter));
        // Escape would only leave the field, and need a second press for the list.
        if (left && ImGui.IsKeyPressed(ImGuiKey.Escape)) ImGui.CloseCurrentPopup();
        var search = this.unlockFcSearch.Trim();
        // The ones with sectors left come first. Most of a farming fleet has none.
        var rows = fleets.Where(visit => FleetPresentationFiltering.MatchesSearch(visit.Fleet.State, search))
            .Select(visit => (visit.Fleet.State, Left: SectorsLeft(visit.Fleet.State)))
            .OrderBy(row => row.Left switch { > 0 => 0, null => 1, _ => 2 })
            .ToArray();
        string? chosen = enter && search.Length > 0 && rows.Length > 0 ? rows[0].State.FcIdKey : null;
        var height = 28f * s;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        if (ImGui.BeginChild("unlock-fc-rows", new Vector2(-1, height * Math.Clamp(rows.Length, 1, 11)), false, ImGuiWindowFlags.NavFlattened))
        {
            foreach (var (state, remaining) in rows)
            {
                var min = ImGui.GetCursorScreenPos();
                var end = min + new Vector2(ImGui.GetContentRegionAvail().X, height);
                if (Kit.Hit($"##unlock-pick-{state.FcIdKey}", min, end - min)) chosen = state.FcIdKey;
                var hovered = ImGui.IsItemHovered();
                if (hovered || state.FcIdKey == this.selectedUnlockFcId) Kit.Fill(min, end, hovered ? PlannerTheme.Hover : PlannerTheme.Input, 5);
                Kit.Focus(min, end);
                var y = min.Y + (height - Kit.Line) / 2;
                if (this.configuration.GetFcPreferences(state.FcIdKey).Favorite)
                    Kit.Icon(new Vector2(min.X + 13f * s, min.Y + height / 2), FontAwesomeIcon.Star, PlannerTheme.WithAlpha(PlannerTheme.Text, .8f), .8f);
                var progress = remaining switch { null => "No data", 0 => "All open", _ => $"{remaining} left" };
                var name = min.X + 26f * s;
                Kit.Text(name, y, Kit.Fit(state.FreeCompanyTag, 50f * s), PlannerTheme.Text);
                Kit.Text(name + 56f * s, y, Kit.Fit(state.World, end.X - name - Kit.W(progress) - 74f * s), PlannerTheme.Muted);
                Kit.TextRight(end.X - 8f * s, y, progress, remaining > 0 ? PlannerTheme.Text : Kit.Faint);
                ImGui.SetCursorScreenPos(new Vector2(min.X, end.Y));
            }
            if (rows.Length == 0) ImGui.TextColored(PlannerTheme.Muted, "No FC matches.");
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        if (chosen is not null)
        {
            if (chosen != this.selectedUnlockFcId) SelectUnlockFc(chosen);
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private void DrawNextUnlocks(UnlockGuide guide, UnlockColumns columns)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos() + new Vector2(0, 2f * s);
        var width = ImGui.GetContentRegionAvail().X;
        if (guide.Next.Count == 0)
        {
            var never = guide.Rows.Values.Count(row => row.Kind == UnlockRowKind.NotVisited);
            var (text, color) = !guide.Presentation.UnlockDataKnown
                ? ("SubmarineTracker has not recorded which sectors this FC has open, so what comes next is unknown.", PlannerTheme.Amber)
                : guide.Presentation.RemainingDestinations > 0 ? ("Nothing can be discovered from the sectors that are open.", PlannerTheme.Muted)
                : (never > 0 ? $"Every sector is open. {(never == 1 ? "One was" : $"{never} were")} never visited." : "Every sector is open and visited.", PlannerTheme.Muted);
            var y = Kit.Wrapped(origin.X, origin.Y, width, text, color);
            ImGui.SetCursorScreenPos(new Vector2(origin.X, y + 10f * s));
            return;
        }

        // A small window keeps most of its height for the map.
        var few = ImGui.GetContentRegionAvail().Y < 520f * s ? 2 : 3;
        var hidden = guide.Next.Count - few;
        Kit.Text(columns.From, origin.Y, "Visit", Kit.Faint);
        Kit.Text(columns.To, origin.Y, "To discover", Kit.Faint);
        Kit.Text(columns.LeadsTo, origin.Y, "Leads to", Kit.Faint);
        Kit.Text(columns.Status, origin.Y, "Status", Kit.Faint);
        if (hidden > 0)
        {
            var label = this.showAllNextUnlocks ? "Show fewer" : $"{hidden} more";
            ImGui.SetCursorScreenPos(new Vector2(columns.Right - Kit.W(label), origin.Y - 2f * s));
            if (Kit.Link("unlock-next-more", label)) this.showAllNextUnlocks = !this.showAllNextUnlocks;
        }
        ImGui.SetCursorScreenPos(origin + new Vector2(0, Kit.Line + 3f * s));
        var all = this.showAllNextUnlocks && hidden > 0;
        var room = Math.Max(few * UnlockRowHeight, MathF.Floor(ImGui.GetContentRegionAvail().Y * .4f / UnlockRowHeight) * UnlockRowHeight);
        if (all) ImGui.BeginChild("unlock-next", new Vector2(-1, Math.Min(room, guide.Next.Count * UnlockRowHeight)), false, ImGuiWindowFlags.NavFlattened);
        foreach (var row in all ? guide.Next : guide.Next.Take(few)) DrawUnlockRow("next", guide, row, columns);
        if (all) ImGui.EndChild();
        ImGui.Dummy(new Vector2(1, 8f * s));
    }

    private static float UnlockRowHeight => 30f * Kit.S;

    private static UnlockColumns CreateUnlockColumns(float left, float right)
    {
        var width = right - left;
        return new(left, left + 8f * Kit.S, left + width * .26f, left + width * .53f, left + width * .76f, right - 8f * Kit.S);
    }

    /// <summary>The same row wherever a sector is listed. The two circles are the ones on the map.</summary>
    private void DrawUnlockRow(string list, UnlockGuide guide, UnlockRow row, UnlockColumns columns)
    {
        var s = Kit.S;
        var min = ImGui.GetCursorScreenPos();
        var end = new Vector2(columns.Right + 8f * s, min.Y + UnlockRowHeight);
        if (Kit.Hit($"##unlock-{list}-{row.Id}", min, end - min))
        {
            if (this.selectedUnlockSectorId == row.Id) this.selectedUnlockSectorId = null;
            else OpenUnlockSector(row.Target);
        }
        var hovered = ImGui.IsItemHovered();
        if (hovered) this.pointedUnlockSectorId = row.Id;
        ImGui.SetCursorScreenPos(new Vector2(min.X, end.Y));
        if (!ImGui.IsRectVisible(min, end)) return;
        var selected = this.selectedUnlockSectorId == row.Id;
        var surface = selected ? PlannerTheme.Input : hovered ? PlannerTheme.Panel : PlannerTheme.Window;
        if (selected || hovered) Kit.Fill(min, end, surface, 6);
        else Kit.Rule(columns.From, columns.Right, end.Y, .38f);
        Kit.Focus(min, end, 6);

        var y = min.Y + (UnlockRowHeight - Kit.Line) / 2;
        var center = min.Y + UnlockRowHeight / 2;
        var radius = 11.5f * s;
        var text = radius * 2 + 8f * s;
        var visit = row.Kind == UnlockRowKind.Visit;
        if (row.From is { } from)
        {
            DrawUnlockNode(new Vector2(columns.From + radius, center), radius, guide.Rows[from.Destination.SectorId], surface);
            var name = from.Destination.MapId == row.Target.Destination.MapId ? "" : $"{from.Destination.MapName}, ";
            Kit.Text(columns.From + text, y, Kit.Fit(name + UnlockGuide.Name(from.Destination), columns.To - columns.From - text - (visit ? 0 : 28f * s)), PlannerTheme.Text);
        }
        if (visit) Kit.Text(columns.To, y, "First visit", PlannerTheme.Muted);
        else
        {
            if (row.From is not null) Kit.Icon(new Vector2(columns.To - 14f * s, center), FontAwesomeIcon.LongArrowAltRight, Kit.Faint, .8f);
            DrawUnlockNode(new Vector2(columns.To + radius, center), radius, row, surface);
            Kit.Text(columns.To + text, y, Kit.Fit(UnlockGuide.Name(row.Target.Destination), columns.LeadsTo - columns.To - text - 10f * s), PlannerTheme.Text);
        }
        Kit.Text(columns.LeadsTo, y, Kit.Fit(row.LeadsTo.Length == 0 && row.Target.IsRemaining ? "–" : row.LeadsTo, columns.Status - columns.LeadsTo - 10f * s), PlannerTheme.Muted);
        var status = guide.Status(row, this.fleetNow);
        // The time says more than the word before it.
        if (Kit.W(status) > columns.Right - columns.Status) status = status.Replace(", back ", ", ");
        Kit.Text(columns.Status, y, Kit.Fit(status, columns.Right - columns.Status), row.CanAct ? PlannerTheme.Teal : PlannerTheme.Muted);
    }

    /// <summary>How far each map is, and how to look at the chosen one.</summary>
    private void DrawUnlockBar(UnlockGuide guide, UnlockMapPresentation selected, bool searching)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X;
        var height = Kit.Line + 17f * s;
        var frame = origin.Y + (height - ImGui.GetFrameHeight()) / 2;
        const string remaining = "Remaining only";
        var check = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + Kit.W(remaining);
        var segments = right - Kit.SegmentsWidth("Tree", "Map", "List");
        var filter = segments - check - 14f * s;
        var maps = guide.Presentation.Maps;
        var width = Math.Min(118f * s, (filter - 14f * s - origin.X) / maps.Count);
        for (var index = 0; index < maps.Count; index++)
        {
            var map = maps[index];
            var min = new Vector2(origin.X + width * index, origin.Y);
            var end = min + new Vector2(width - 3f * s, height);
            var active = map == selected && !searching;
            if (Kit.Hit($"##unlock-map-{map.MapId}", min, end - min) && !active)
            {
                this.selectedUnlockMapId = map.MapId;
                this.selectedUnlockSectorId = null;
                this.unlockSearch = string.Empty;
                this.revealUnlockSector = true;
            }
            var hovered = ImGui.IsItemHovered();
            if (active || hovered) Kit.Fill(min, end, active ? PlannerTheme.Hover : PlannerTheme.Input, 6);
            Kit.Focus(min, end, 6);
            var left = min.X + 7f * s;
            var y = min.Y + 5f * s;
            var x = Kit.Text(left, y, Kit.Fit(map.MapName, end.X - left - 5f * s), active ? PlannerTheme.Text : PlannerTheme.Muted);
            var now = guide.Next.Count(row => row.CanAct && row.Target.Destination.MapId == map.MapId);
            if (now > 0 && x + 9f * s < end.X) Kit.Draw.AddCircleFilled(new Vector2(x + 7f * s, y + Kit.Line / 2 + s), 3f * s, Kit.U(PlannerTheme.Teal), 12);
            if (map is { RemainingDestinations: { } count, UnlockedDestinations: { } open })
            {
                var number = count.ToString();
                if (count > 0 && x + 14f * s + Kit.W(number) <= end.X - 6f * s) Kit.TextRight(end.X - 7f * s, y, number, Kit.Faint);
                Kit.Bar(left, end.Y - 7f * s, end.X - left - 7f * s, 3f * s, open / (float)Math.Max(1, map.TotalDestinations), PlannerTheme.WithAlpha(PlannerTheme.Muted, active ? .9f : .6f));
                PlannerUi.Tooltip($"{open} of {map.TotalDestinations} sectors open, {map.ExploredDestinations} visited{(now > 0 ? $", {now} can be discovered now" : "")}");
            }
        }

        ImGui.SetCursorScreenPos(new Vector2(filter, frame));
        var filterable = selected.RemainingDestinations > 0 && !searching;
        var only = filterable && this.remainingUnlocksOnly;
        ImGui.BeginDisabled(!filterable);
        if (ImGui.Checkbox(remaining, ref only))
        {
            this.remainingUnlocksOnly = only;
            this.revealUnlockSector = true;
        }
        ImGui.EndDisabled();
        PlannerUi.Tooltip(selected.RemainingDestinations switch
        {
            null => "Needs the sector progress of this FC",
            0 => "Every sector on this map is open",
            _ => "Hide the sectors that are open, except the ones to visit for the rest",
        });
        ImGui.SetCursorScreenPos(new Vector2(segments, frame));
        var view = (UnlockView)Kit.Segments("unlock-view", (int)this.unlockView, "Tree", "Map", "List");
        if (view != this.unlockView)
        {
            this.unlockView = view;
            this.unlockSearch = string.Empty;
            this.revealUnlockSector = true;
        }
        ImGui.SetCursorScreenPos(new Vector2(origin.X, origin.Y + height));
        ImGui.Dummy(Vector2.One);
    }

    private void DrawUnlockSearch(UnlockGuide guide, UnlockColumns columns)
    {
        var found = UnlockMapSelection.Search(guide.Presentation, this.unlockSearch);
        if (found.Count == 0)
        {
            ImGui.TextColored(PlannerTheme.Muted, "No sector matches this search.");
            if (Kit.Link("unlock-clear", "Clear the search", PlannerTheme.Teal)) this.unlockSearch = string.Empty;
            return;
        }
        foreach (var map in found.GroupBy(item => (item.Destination.MapId, item.Destination.MapName)))
        {
            DrawUnlockGroup(map.Key.MapName, map.Count(), columns);
            foreach (var item in map) DrawUnlockRow("found", guide, guide.Rows[item.Destination.SectorId], columns);
        }
    }

    private void DrawUnlockList(UnlockGuide guide, UnlockMapPresentation map, UnlockColumns columns)
    {
        var only = this.remainingUnlocksOnly && map.RemainingDestinations > 0;
        foreach (var (title, rows) in UnlockGuide.Group(map.Destinations.Select(item => guide.Rows[item.Destination.SectorId]).Where(row => !only || row.Target.IsRemaining || row.IsNext)))
        {
            DrawUnlockGroup(title, rows.Length, columns);
            foreach (var row in rows)
            {
                if (this.revealUnlockSector && row.Id == this.selectedUnlockSectorId) ImGui.SetScrollHereY(.5f);
                DrawUnlockRow("list", guide, row, columns);
            }
        }
        this.revealUnlockSector = false;
    }

    private static void DrawUnlockGroup(string title, int count, UnlockColumns columns)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var height = 28f * s;
        var y = origin.Y + height - Kit.Line - 4f * s;
        var x = Kit.Text(columns.From, y, title, PlannerTheme.Text);
        x = Kit.Text(x + 8f * s, y, count.ToString(), PlannerTheme.Muted);
        Kit.Rule(x + 12f * s, columns.Right, y + Kit.Line / 2 + s, .8f);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, origin.Y + height));
    }

    /// <summary>One fixed place for what a sector needs, so nothing covers the map or moves it.</summary>
    private void DrawUnlockFooter(UnlockGuide guide, IEnumerable<UnlockRow> shown, float height)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - 8f * s;
        var line = Kit.Line + 4f * s;
        var y = origin.Y + 7f * s;
        if ((this.pointedUnlockSectorId ?? this.selectedUnlockSectorId) is not { } id)
        {
            Kit.Text(origin.X + 8f * s, y, "Point at a sector to see what it takes. Click it to keep it here.", PlannerTheme.Muted);
            DrawUnlockLegend(shown.ToArray(), origin.X + 8f * s, right, y + line + 10f * s);
        }
        else
        {
            var row = guide.Rows[id];
            var sector = row.Target.Destination;
            var kept = this.selectedUnlockSectorId == id;
            var radius = 12.5f * s;
            var left = origin.X + 8f * s + radius * 2 + 11f * s;
            DrawUnlockNode(new Vector2(origin.X + 8f * s + radius, y + Kit.Line / 2), radius, row, PlannerTheme.Window);
            var action = kept ? "Clear" : "Click to keep";
            var edge = right - Kit.W(action) - 14f * s;
            var x = Kit.Text(left, y, Kit.Fit(UnlockGuide.Name(sector), edge - left), PlannerTheme.Text) + 12f * s;
            Kit.Text(x, y, Kit.Fit(UnlockFacts(row), edge - x), PlannerTheme.Muted);
            if (kept)
            {
                ImGui.SetCursorScreenPos(new Vector2(right - Kit.W(action), y - 2f * s));
                if (Kit.Link("unlock-drop", action)) this.selectedUnlockSectorId = null;
            }
            else Kit.Text(right - Kit.W(action), y, action, Kit.Faint);
            Kit.Text(left, y + line, Kit.Fit(guide.Explain(row, this.fleetNow), right - left), row.CanAct ? PlannerTheme.Teal : PlannerTheme.Text);
            DrawUnlockPath(guide, row, kept, left, right, y + line * 2);
        }
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(1, height));
    }

    private static string UnlockFacts(UnlockRow row)
    {
        var sector = row.Target.Destination;
        var facts = $"{sector.MapName}, rank {sector.RequiredRank}";
        if (row.LeadsTo.Length > 0) facts += $", leads to {(row.LeadsTo.StartsWith("Submarine", StringComparison.Ordinal) ? "a s" + row.LeadsTo[1..] : row.LeadsTo)}";
        return facts;
    }

    /// <summary>The way there, or what is still to find from here. Each letter opens that sector once this one is kept.</summary>
    private void DrawUnlockPath(UnlockGuide guide, UnlockRow row, bool links, float left, float right, float y)
    {
        IReadOnlyList<UnlockPathStep> steps;
        string intro;
        if (row.Target.IsRemaining) (intro, steps) = ("Path", UnlockPathFormatter.Steps(row.Target, guide.Selection.Destinations));
        else
        {
            steps = guide.StillHiddenFrom(row.Id).Select((item, index) => new UnlockPathStep(index == 0 ? "" : ", then ", item.Id, guide.Label(item.Id, row.Target))).ToArray();
            intro = steps.Count > 0 ? "Still to find from here"
                : row.Kind == UnlockRowKind.Unknown ? "" : guide.RevealsAnything(row.Id) ? "Everything found from here is open." : "No other sector is found from here.";
        }
        var x = Kit.Text(left, y, intro, Kit.Faint) + 9f * Kit.S;
        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            var more = $" … {steps.Count - index} more";
            var room = index == steps.Count - 1 ? 0 : Kit.W(more);
            if (x + Kit.W(step.Separator + step.Label) + room > right)
            {
                Kit.Text(x, y, more, Kit.Faint);
                return;
            }
            x = Kit.Text(x, y, step.Separator, Kit.Faint);
            var target = guide.Rows.GetValueOrDefault(step.Sector);
            if (links && target is not null && step.Sector != row.Id)
            {
                ImGui.SetCursorScreenPos(new Vector2(x, y - 2f * Kit.S));
                ImGui.PushID(index);
                if (Kit.Link("unlock-step", step.Label, target.CanAct ? PlannerTheme.Teal : PlannerTheme.Text)) OpenUnlockSector(target.Target);
                PlannerUi.Tooltip(UnlockGuide.Name(target.Target.Destination));
                ImGui.PopID();
                x += Kit.W(step.Label);
            }
            else x = Kit.Text(x, y, step.Label, target?.CanAct == true ? PlannerTheme.Teal : PlannerTheme.Text);
        }
    }
}
