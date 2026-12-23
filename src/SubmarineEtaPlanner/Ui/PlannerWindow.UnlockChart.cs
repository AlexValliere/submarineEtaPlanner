using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>One map of sectors, either as a tree of discoveries or where they lie in the sea.</summary>
public sealed partial class PlannerWindow
{
    private (UnlockGuide Guide, uint Map, bool Remaining, uint? Kept) unlockTreeKey;
    private RouteDestination[] unlockTreeSectors = [];
    private UnlockTreeLayout? unlockTree;
    private (uint Map, IReadOnlyList<RouteDestination> Catalog, Vector2 Size, float Radius) unlockPositionsKey;
    private IReadOnlyDictionary<uint, UnlockMapCanvasPoint> unlockPositions = new Dictionary<uint, UnlockMapCanvasPoint>();

    private void DrawUnlockChart(UnlockGuide guide, UnlockMapPresentation map)
    {
        var only = this.remainingUnlocksOnly && map.RemainingDestinations > 0;
        if (this.unlockView == UnlockView.Map) DrawUnlockSeaMap(guide, map, only);
        else DrawUnlockTree(guide, map, only);
        this.revealUnlockSector = false;
    }

    private void DrawUnlockTree(UnlockGuide guide, UnlockMapPresentation map, bool only)
    {
        var s = Kit.S;
        var key = (guide, map.MapId, only, only ? this.selectedUnlockSectorId : null);
        if (this.unlockTree is null || this.unlockTreeKey != key)
        {
            var visible = guide.Selection.TreeVisible(only, this.selectedUnlockSectorId);
            this.unlockTreeSectors = map.Destinations.Select(item => item.Destination).Where(sector => visible.Contains(sector.SectorId)).ToArray();
            this.unlockTree = UnlockTreeLayout.Calculate(this.unlockTreeSectors, map.Connections);
            this.unlockTreeKey = key;
        }
        var layout = this.unlockTree;
        var sectors = this.unlockTreeSectors;
        if (sectors.Length == 0) return;
        bool Shown(uint id) => layout.Positions.ContainsKey(id);

        // A map has one entrance and one exit. Each label stays beside its own sector, even on a shorter branch.
        var entry = map.Connections.FirstOrDefault(edge => edge.CrossesMaps && edge.TargetMapId == map.MapId && Shown(edge.TargetPoint));
        var exit = map.Connections.FirstOrDefault(edge => edge.CrossesMaps && edge.SourceMapId == map.MapId && Shown(edge.SourcePoint));
        var previous = entry is null ? "" : guide.Rows[entry.SourcePoint].Target.Destination.MapName;
        var next = exit is null ? "" : guide.Rows[exit.TargetPoint].Target.Destination.MapName;
        var code = Vector2.Zero;
        foreach (var sector in sectors) code = Vector2.Max(code, ImGui.CalcTextSize(sector.Code));
        var room = ImGui.GetContentRegionAvail();
        UnlockTreeCanvas Fit(float width) => UnlockTreeCanvas.Fit(layout, width, room.Y, s, code, MapLabelSize(previous, "From"), MapLabelSize(next, "To"));
        var canvas = Fit(room.X);
        if (canvas.Size.Y > room.Y) canvas = Fit(room.X - ImGui.GetStyle().ScrollbarSize);

        var origin = ImGui.GetCursorScreenPos();
        Vector2 Center(uint id) => origin + canvas.Center(layout.Positions[id]);
        RevealUnlock(guide, map, id => layout.Positions.TryGetValue(id, out var point) ? canvas.Center(point) : null, canvas.Size);
        foreach (var sector in sectors) HitUnlockNode(sector.SectorId, Center(sector.SectorId), canvas.Radius);
        HitUnlockBackground(origin, canvas.Size);

        var focus = this.pointedUnlockSectorId ?? this.selectedUnlockSectorId;
        var path = guide.Selection.TreePath(focus);
        // Children share a stem. The dimmest is drawn first so a sibling never covers a highlighted way.
        for (var pass = 0; pass <= 2; pass++)
            foreach (var sector in sectors)
            {
                var id = sector.SectorId;
                if (guide.Rows[id].Target.IncomingRule is not { } rule || !layout.Positions.TryGetValue(rule.SourcePoint, out var parent) ||
                    parent.Column + 1 != layout.Positions[id].Column) continue;
                var look = UnlockEdge(guide, rule.SourcePoint, id, focus, path);
                if (look.Order != pass) continue;
                DrawTreeBranch(canvas, Center(rule.SourcePoint), Center(id), focus == id ? 4.5f * s : 0, look.Color, look.Thickness);
            }
        foreach (var sector in sectors)
            DrawUnlockNode(Center(sector.SectorId), canvas.Radius, guide.Rows[sector.SectorId], PlannerTheme.Panel, focus is not null && !path.Contains(sector.SectorId), focus == sector.SectorId, true);
        if (entry is not null) DrawTreeMapLabel(canvas, Center(entry.TargetPoint), previous, true);
        if (exit is not null) DrawTreeMapLabel(canvas, Center(exit.SourcePoint), next, false);

        static Vector2 MapLabelSize(string name, string word) => name.Length == 0 ? Vector2.Zero
            : Vector2.Max(ImGui.CalcTextSize($"{word} {name}"), ImGui.CalcTextSize($"{name} →"));
    }

    private void DrawUnlockSeaMap(UnlockGuide guide, UnlockMapPresentation map, bool only)
    {
        var s = Kit.S;
        var room = ImGui.GetContentRegionAvail();
        var radius = 17f * s;
        var size = new Vector2(Math.Max(room.X, 480f * s), Math.Max(room.Y, 330f * s));
        if (size.Y > room.Y) size.X = Math.Max(480f * s, room.X - ImGui.GetStyle().ScrollbarSize);
        var key = (map.MapId, this.routeSelectionCatalog.RouteDestinations, size, radius);
        if (this.unlockPositionsKey != key)
        {
            this.unlockPositions = UnlockMapLayoutCalculator.Calculate(map.Destinations.Select(item => item.Destination).ToArray(), map.Connections, size.X, size.Y, 22f * s, radius);
            this.unlockPositionsKey = key;
        }
        var origin = ImGui.GetCursorScreenPos();
        var visible = guide.Selection.Visible(only, this.selectedUnlockSectorId);
        Vector2? Local(uint id) => this.unlockPositions.TryGetValue(id, out var point) ? new Vector2(point.X, point.Y) : null;
        RevealUnlock(guide, map, Local, size);
        foreach (var item in map.Destinations)
            if (visible.Contains(item.Destination.SectorId)) HitUnlockNode(item.Destination.SectorId, origin + Local(item.Destination.SectorId)!.Value, radius);
        HitUnlockBackground(origin, size);

        var focus = this.pointedUnlockSectorId ?? this.selectedUnlockSectorId;
        var path = guide.Selection.Path(focus);
        for (var pass = 0; pass <= 2; pass++)
            foreach (var edge in map.Connections)
            {
                if (!visible.Contains(edge.SourcePoint) || !visible.Contains(edge.TargetPoint)) continue;
                var look = UnlockEdge(guide, edge.SourcePoint, edge.TargetPoint, focus, path);
                if (look.Order != pass) continue;
                var (from, to) = (Local(edge.SourcePoint), Local(edge.TargetPoint));
                if (from is { } start && to is { } end) DrawSeaArrow(origin + start, origin + end, radius, radius + (focus == edge.TargetPoint ? 6f * s : 1.5f * s), look.Color, look.Thickness);
                else if (to is { } arrival)
                {
                    // From the nearest side, so the arrow from another map crosses as little as possible.
                    var fromLeft = arrival.X <= size.X / 2;
                    var side = origin + new Vector2(fromLeft ? 8f * s : size.X - 8f * s, arrival.Y);
                    DrawSeaArrow(side, origin + arrival, 0, radius + 1.5f * s, look.Color, look.Thickness);
                    SeaLabel(guide.Rows[edge.SourcePoint].Target.Destination.MapName, side, fromLeft, "From");
                }
                else if (from is { } departure)
                {
                    var toLeft = departure.X <= size.X / 2;
                    var side = origin + new Vector2(toLeft ? 8f * s : size.X - 8f * s, departure.Y);
                    DrawSeaArrow(origin + departure, side, radius, 0, look.Color, look.Thickness);
                    SeaLabel(guide.Rows[edge.TargetPoint].Target.Destination.MapName, side, toLeft, "To");
                }
            }
        foreach (var item in map.Destinations)
        {
            var id = item.Destination.SectorId;
            if (visible.Contains(id)) DrawUnlockNode(origin + Local(id)!.Value, radius, guide.Rows[id], PlannerTheme.Panel, focus is not null && !path.Contains(id), focus == id, true);
        }

        void SeaLabel(string name, Vector2 side, bool left, string word)
        {
            var label = $"{word} {name}";
            Kit.Text(left ? side.X : side.X - Kit.W(label), side.Y - Kit.Line - 4f * s, label, PlannerTheme.Muted);
        }
    }

    private static void DrawSeaArrow(Vector2 from, Vector2 to, float trimStart, float trimEnd, Vector4 color, float thickness)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length <= trimStart + trimEnd) return;
        var direction = delta / length;
        var tip = to - direction * trimEnd;
        var across = new Vector2(-direction.Y, direction.X) * (3.5f * Kit.S);
        var tail = tip - direction * (6f * Kit.S);
        var packed = Kit.U(color);
        Kit.Draw.AddLine(from + direction * trimStart, tip, packed, thickness);
        Kit.Draw.AddLine(tail + across, tip, packed, thickness);
        Kit.Draw.AddLine(tail - across, tip, packed, thickness);
    }

    /// <summary>Scrolls to what was asked for, or to the next discovery when a map is opened.</summary>
    private void RevealUnlock(UnlockGuide guide, UnlockMapPresentation map, Func<uint, Vector2?> place, Vector2 size)
    {
        if (!this.revealUnlockSector) return;
        var first = guide.Next.FirstOrDefault(row => row.Target.Destination.MapId == map.MapId)?.Id;
        var at = (this.selectedUnlockSectorId is { } kept ? place(kept) : null) ?? (first is { } id ? place(id) : null) ?? Vector2.Zero;
        var view = ImGui.GetWindowSize();
        ImGui.SetScrollX(Math.Clamp(at.X - view.X / 2, 0, Math.Max(0, size.X - view.X)));
        ImGui.SetScrollY(Math.Clamp(at.Y - view.Y / 2, 0, Math.Max(0, size.Y - view.Y)));
    }

    /// <summary>Each sector has a target of its own, so arrow keys and gamepads walk the branches.</summary>
    private void HitUnlockNode(uint id, Vector2 center, float radius)
    {
        var reach = radius + 2f * Kit.S;
        ImGui.PushID((int)id);
        if (Kit.Hit("node", center - new Vector2(reach), new Vector2(reach * 2))) this.selectedUnlockSectorId = this.selectedUnlockSectorId == id ? null : id;
        if (ImGui.IsItemHovered()) this.pointedUnlockSectorId = id;
        ImGui.PopID();
    }

    /// <summary>Clicking beside the sectors lets go of the kept one. Behind them, and never in the way of keyboard focus.</summary>
    private void HitUnlockBackground(Vector2 origin, Vector2 size)
    {
        ImGuiP.PushItemFlag(ImGuiItemFlags.NoNav, true);
        if (Kit.Hit("##unlock-background", origin, Vector2.Max(size, ImGui.GetContentRegionAvail()))) this.selectedUnlockSectorId = null;
        ImGuiP.PopItemFlag();
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(size);
    }

    private static (Vector4 Color, float Thickness, int Order) UnlockEdge(UnlockGuide guide, uint source, uint target, uint? focus, HashSet<uint> path)
    {
        var s = Kit.S;
        var row = guide.Rows[target];
        var onPath = focus is not null && path.Contains(source) && path.Contains(target);
        if (focus is not null && !onPath) return (PlannerTheme.WithAlpha(PlannerTheme.Muted, .16f), 1.5f * s, 0);
        if (row.Kind == UnlockRowKind.Discover) return (row.CanAct ? PlannerTheme.Teal : PlannerTheme.WithAlpha(PlannerTheme.Teal, .7f), 2.2f * s, 2);
        if (onPath) return (PlannerTheme.WithAlpha(PlannerTheme.Text, .85f), 2.2f * s, 1);
        return (PlannerTheme.WithAlpha(PlannerTheme.Muted, row.Target.IsRemaining ? .38f : .55f), 1.5f * s, 0);
    }

    /// <summary>
    /// The one look of a sector. Solid teal can be discovered now, a teal outline is being tried, solid gray is open, with an outline until it was visited.
    /// An empty circle is locked. The shape alone tells them apart.
    /// </summary>
    private static void DrawUnlockNode(Vector2 center, float radius, UnlockRow row, Vector4 surface, bool dim = false, bool focused = false, bool badge = false)
    {
        var s = Kit.S;
        var ground = surface with { W = 1 };
        var act = row.Kind is UnlockRowKind.Discover && row.CanAct;
        var (fill, border, text) = row.Kind switch
        {
            UnlockRowKind.Discover => act ? (PlannerTheme.Teal, PlannerTheme.Teal, PlannerTheme.Sidebar) : (Vector4.Lerp(ground, PlannerTheme.Teal, .16f), PlannerTheme.Teal, PlannerTheme.Text),
            UnlockRowKind.Explored => (PlannerTheme.Hover, PlannerTheme.Hover, PlannerTheme.Text),
            UnlockRowKind.NotVisited or UnlockRowKind.Visit => (PlannerTheme.Hover, PlannerTheme.Muted, PlannerTheme.Text),
            _ => (ground, PlannerTheme.WithAlpha(PlannerTheme.Muted, .55f), PlannerTheme.Muted),
        };
        if (dim)
        {
            fill = Vector4.Lerp(ground, fill, .4f);
            border = PlannerTheme.WithAlpha(border, border.W * .4f);
            text = PlannerTheme.WithAlpha(act ? PlannerTheme.Text : text, .5f);
        }
        Kit.Draw.AddCircleFilled(center, radius, Kit.U(fill), 32);
        Kit.Draw.AddCircle(center, radius, Kit.U(border), 32, 1.5f * s);
        if (focused) Kit.Draw.AddCircle(center, radius + 4f * s, Kit.U(PlannerTheme.Text), 32, 1.8f * s);
        var code = row.Target.Destination.Code;
        var size = ImGui.CalcTextSize(code);
        Kit.Draw.AddText(new Vector2(MathF.Round(center.X - size.X / 2), MathF.Round(center.Y - size.Y / 2)), Kit.U(text), code);
        if (badge && row.Attempts.Count > 0) DrawUnlockBadge(center + new Vector2(radius * .78f, -radius * .78f), ground, dim);
    }

    /// <summary>A submarine is on its way there.</summary>
    private static void DrawUnlockBadge(Vector2 center, Vector4 ground, bool dim)
    {
        var s = Kit.S;
        Kit.Draw.AddCircleFilled(center, 9f * s, Kit.U(ground), 20);
        Kit.Draw.AddCircleFilled(center, 7.5f * s, Kit.U(dim ? Vector4.Lerp(ground, PlannerTheme.Text, .4f) : PlannerTheme.Text), 20);
        Kit.Icon(center, FontAwesomeIcon.Ship, PlannerTheme.Sidebar, .48f);
    }

    private static void DrawTreeBranch(UnlockTreeCanvas canvas, Vector2 source, Vector2 target, float ring, Vector4 color, float thickness)
    {
        var scale = Kit.S;
        var draw = Kit.Draw;
        var forward = canvas.Vertical ? Vector2.UnitY : Vector2.UnitX;
        var across = canvas.Vertical ? Vector2.UnitX : Vector2.UnitY;
        var start = source + forward * canvas.Radius;
        var tip = target - forward * (canvas.Radius + ring + 2f * scale);
        var offset = Vector2.Dot(tip - start, across);
        draw.PathLineTo(start);
        if (Math.Abs(offset) > .5f)
        {
            // Both children share a stem. Reserve space for the ring and arrowhead
            // on both branches so pointing at one does not move the junction.
            var gap = Vector2.Dot(target - source, forward) - 2 * canvas.Radius;
            var stem = (gap - 13f * scale) / 2;
            var bend = Math.Min(9f * scale, Math.Min(stem, Math.Abs(offset) / 2));
            var first = start + forward * stem;
            var last = first + across * offset;
            var turn = across * Math.Sign(offset) * bend;
            draw.PathLineToMergeDuplicate(first - forward * bend);
            draw.PathBezierQuadraticCurveTo(first, first + turn, 5);
            draw.PathLineToMergeDuplicate(last - turn);
            draw.PathBezierQuadraticCurveTo(last, last + forward * bend, 5);
        }
        draw.PathLineToMergeDuplicate(tip);
        var packed = Kit.U(color);
        draw.PathStroke(packed, ImDrawFlags.None, thickness);
        var tail = tip - forward * (5f * scale);
        draw.AddLine(tail + across * (3f * scale), tip, packed, thickness);
        draw.AddLine(tail - across * (3f * scale), tip, packed, thickness);
    }

    private static void DrawTreeMapLabel(UnlockTreeCanvas canvas, Vector2 center, string name, bool entry)
    {
        var label = canvas.Vertical ? entry ? $"From {name}" : $"To {name}" : entry ? $"{name} →" : $"→ {name}";
        var size = ImGui.CalcTextSize(label);
        var axis = canvas.Vertical ? Vector2.UnitY : Vector2.UnitX;
        var offset = canvas.Radius + 10f * Kit.S + Vector2.Dot(size, axis) / 2;
        var at = center + axis * (entry ? -offset : offset) - size / 2;
        Kit.Text(at.X, at.Y, label, PlannerTheme.Muted);
    }

    /// <summary>Only the kinds in view, drawn with the marks themselves.</summary>
    private static void DrawUnlockLegend(UnlockRow[] rows, float left, float right, float y)
    {
        var s = Kit.S;
        var x = left;
        Key(rows.Any(row => row.Kind == UnlockRowKind.Discover && row.CanAct), "Can be discovered now", center => Kit.Draw.AddCircleFilled(center, 6f * s, Kit.U(PlannerTheme.Teal), 20));
        Key(rows.Any(row => row.Attempts.Count > 0), "A submarine is trying", center => DrawUnlockBadge(center, PlannerTheme.Window, false));
        Key(rows.Any(row => row.Kind == UnlockRowKind.Explored), "Visited", center => Open(center, PlannerTheme.Hover));
        Key(rows.Any(row => row.Kind is UnlockRowKind.NotVisited or UnlockRowKind.Visit), "Open, not visited", center => Open(center, PlannerTheme.Muted));
        Key(rows.Any(row => row.Kind is UnlockRowKind.Locked or UnlockRowKind.NeedsRank), "Locked", center => Kit.Draw.AddCircle(center, 6f * s, Kit.U(PlannerTheme.WithAlpha(PlannerTheme.Muted, .7f)), 20, 1.5f * s));

        void Open(Vector2 center, Vector4 border)
        {
            Kit.Draw.AddCircleFilled(center, 6f * s, Kit.U(PlannerTheme.Hover), 20);
            Kit.Draw.AddCircle(center, 6f * s, Kit.U(border), 20, 1.5f * s);
        }

        void Key(bool shown, string label, Action<Vector2> mark)
        {
            if (!shown || x + 18f * s + Kit.W(label) > right) return;
            mark(new Vector2(x + 7f * s, y + Kit.Line / 2));
            x = Kit.Text(x + 20f * s, y, label, PlannerTheme.Muted) + 20f * s;
        }
    }
}
