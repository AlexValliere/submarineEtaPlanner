using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private void DrawUnlockTree(
        FcUnlockMapsPresentation presentation,
        UnlockMapPresentation map,
        IReadOnlyDictionary<uint, UnlockMapDestinationPresentation> all)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var visible = UnlockMapSelection.TreeVisible(presentation,
            this.remainingUnlocksOnly && map.RemainingDestinations > 0, this.selectedUnlockSectorId);
        var sectors = map.Destinations.Select(item => item.Destination)
            .Where(sector => visible.Contains(sector.SectorId)).ToArray();
        if (sectors.Length == 0) return;

        var layout = UnlockTreeLayout.Calculate(sectors, map.Connections);
        var codeSize = Vector2.Zero;
        foreach (var sector in sectors)
            codeSize = Vector2.Max(codeSize, ImGui.CalcTextSize(sector.Code));

        // The catalog has one entrance and one exit per map. Keep each label beside
        // its own sector, even when the exit is on a shorter branch.
        var entry = map.Connections.FirstOrDefault(edge => edge.CrossesMaps && edge.TargetMapId == map.MapId &&
            visible.Contains(edge.SourcePoint) && visible.Contains(edge.TargetPoint));
        var exit = map.Connections.FirstOrDefault(edge => edge.CrossesMaps && edge.SourceMapId == map.MapId &&
            visible.Contains(edge.SourcePoint) && visible.Contains(edge.TargetPoint));
        var previous = entry is null ? null : all[entry.SourcePoint].Destination.MapName;
        var next = exit is null ? null : all[exit.TargetPoint].Destination.MapName;
        var width = Math.Max(1f, ImGui.GetContentRegionAvail().X);
        var entrySize = previous is null ? Vector2.Zero
            : Vector2.Max(ImGui.CalcTextSize($"From {previous}"), ImGui.CalcTextSize($"{previous} →"));
        var exitSize = next is null ? Vector2.Zero
            : Vector2.Max(ImGui.CalcTextSize($"To {next}"), ImGui.CalcTextSize($"→ {next}"));
        var canvas = UnlockTreeCanvas.Fit(layout, width, scale, codeSize, entrySize, exitSize);
        var scroll = canvas.Size.X > width;
        if (scroll && !ImGui.BeginChild("unlock-tree-scroll", new Vector2(-1, canvas.Size.Y + ImGui.GetStyle().ScrollbarSize),
                false, ImGuiWindowFlags.HorizontalScrollbar))
        {
            ImGui.EndChild();
            DrawTreeSummary(map, all, layout, this.selectedUnlockSectorId);
            return;
        }

        var origin = ImGui.GetCursorScreenPos();
        var end = origin + canvas.Size;
        Vector2 Center(uint id) => origin + canvas.Center(layout.Positions[id]);
        ImGui.InvisibleButton($"##unlock-tree-{map.MapId}", canvas.Size);
        UnlockMapDestinationPresentation? hovered = null;
        if (ImGui.IsItemHovered())
        {
            var mouse = ImGui.GetMousePos();
            foreach (var sector in sectors)
            {
                if (Vector2.Distance(mouse, Center(sector.SectorId)) > canvas.Radius + 3f * scale) continue;
                hovered = all[sector.SectorId];
                break;
            }
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                var clicked = hovered?.Destination.SectorId;
                this.selectedUnlockSectorId = clicked == this.selectedUnlockSectorId ? null : clicked;
            }
        }

        var focus = this.selectedUnlockSectorId ?? hovered?.Destination.SectorId;
        var path = UnlockMapSelection.TreePath(presentation, focus);
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(origin, end, true);
        draw.AddRectFilled(origin, end, ImGui.ColorConvertFloat4ToU32(PlannerTheme.Panel), PlannerTheme.PanelRounding * scale);
        draw.AddRect(origin, end, ImGui.ColorConvertFloat4ToU32(PlannerTheme.Border), PlannerTheme.PanelRounding * scale);

        // Shared stems are drawn dimmest first so a sibling can't cover a highlighted route.
        foreach (var sector in sectors.OrderBy(sector => Emphasis(sector.SectorId)))
        {
            var id = sector.SectorId;
            if (all[id].IncomingRule is not { } rule ||
                !layout.Positions.TryGetValue(rule.SourcePoint, out var parent) ||
                parent.Column + 1 != layout.Positions[id].Column) continue;
            var emphasis = Emphasis(id);
            var color = emphasis switch
            {
                2 => PlannerTheme.Amber,
                1 => PlannerTheme.Teal,
                _ => PlannerTheme.WithAlpha(PlannerTheme.Muted, focus is null ? .53f : .19f),
            };
            DrawTreeBranch(draw, canvas, Center(rule.SourcePoint), Center(id), TreeRingOffset(all[id], focus == id), color,
                (emphasis > 0 ? 2.3f : 1.5f) * scale);
        }

        int Emphasis(uint id)
        {
            if (focus is not null && !path.Contains(id)) return 0;
            if (all[id].State == UnlockDestinationState.Discoverable) return 2;
            return focus is null ? 0 : 1;
        }

        foreach (var sector in sectors)
        {
            var id = sector.SectorId;
            DrawTreeSector(draw, all[id], Center(id), canvas.Radius, focus == id, focus is not null && !path.Contains(id));
        }
        if (entry is not null && previous is not null)
            DrawTreeMapLabel(draw, canvas, Center(entry.TargetPoint), previous, true);
        if (exit is not null && next is not null)
            DrawTreeMapLabel(draw, canvas, Center(exit.SourcePoint), next, false);
        draw.PopClipRect();
        if (scroll) ImGui.EndChild();

        if (hovered is not null) DrawUnlockDestinationTooltip(hovered, all);
        DrawTreeSummary(map, all, layout, focus);
    }

    private static float TreeRingOffset(UnlockMapDestinationPresentation item, bool focused)
    {
        var scale = ImGuiHelpers.GlobalScale;
        if (focused) return (item.HasActiveAttempt ? 8f : 5f) * scale;
        return item.HasActiveAttempt ? 4f * scale : 0f;
    }

    private static void DrawTreeBranch(
        ImDrawListPtr draw, UnlockTreeCanvas canvas, Vector2 source, Vector2 target, float ring, Vector4 color, float thickness)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var forward = canvas.Vertical ? Vector2.UnitY : Vector2.UnitX;
        var across = canvas.Vertical ? Vector2.UnitX : Vector2.UnitY;
        var start = source + forward * canvas.Radius;
        var tip = target - forward * (canvas.Radius + ring + 2f * scale);
        var offset = Vector2.Dot(tip - start, across);
        draw.PathLineTo(start);
        if (Math.Abs(offset) > .5f)
        {
            // Both children share a stem. Reserve space for the largest ring and
            // arrowhead on both branches so hovering doesn't move the junction.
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
        var packed = ImGui.ColorConvertFloat4ToU32(color);
        draw.PathStroke(packed, ImDrawFlags.None, thickness);
        var tail = tip - forward * (5f * scale);
        draw.AddLine(tail + across * (3f * scale), tip, packed, thickness);
        draw.AddLine(tail - across * (3f * scale), tip, packed, thickness);
    }

    private static void DrawTreeSector(
        ImDrawListPtr draw, UnlockMapDestinationPresentation item, Vector2 center, float radius, bool focused, bool dim)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var color = UnlockStateColor(item.State);
        var ready = item.State == UnlockDestinationState.Discoverable && !dim;
        var fill = dim || item.State is UnlockDestinationState.Locked or UnlockDestinationState.Unknown
            ? PlannerTheme.Panel
            : ready ? color : Vector4.Lerp(PlannerTheme.Panel, color, .15f);
        var border = dim ? PlannerTheme.Border : item.State == UnlockDestinationState.Explored
            ? Vector4.Lerp(PlannerTheme.Panel, color, .75f) : color;
        var text = ready ? PlannerTheme.Sidebar : dim ? PlannerTheme.Muted : PlannerTheme.Text;
        var ring = TreeRingOffset(item, focused);
        if (ring > 0) draw.AddCircleFilled(center, radius + ring, ImGui.ColorConvertFloat4ToU32(PlannerTheme.Panel), 32);
        draw.AddCircleFilled(center, radius, ImGui.ColorConvertFloat4ToU32(fill), 32);
        draw.AddCircle(center, radius, ImGui.ColorConvertFloat4ToU32(border), 32, 1.5f * scale);
        if (item.HasActiveAttempt)
            draw.AddCircle(center, radius + 4f * scale,
                ImGui.ColorConvertFloat4ToU32(PlannerTheme.WithAlpha(PlannerTheme.Cyan, dim ? .4f : 1f)), 32, 2f * scale);
        if (focused)
            draw.AddCircle(center, radius + ring,
                ImGui.ColorConvertFloat4ToU32(PlannerTheme.Teal), 32, 2f * scale);
        var code = item.Destination.Code;
        draw.AddText(center - ImGui.CalcTextSize(code) / 2, ImGui.ColorConvertFloat4ToU32(text), code);
    }

    private static void DrawTreeMapLabel(
        ImDrawListPtr draw, UnlockTreeCanvas canvas, Vector2 center, string name, bool entry)
    {
        var label = canvas.Vertical
            ? entry ? $"From {name}" : $"To {name}"
            : entry ? $"{name} →" : $"→ {name}";
        var size = ImGui.CalcTextSize(label);
        var axis = canvas.Vertical ? Vector2.UnitY : Vector2.UnitX;
        var offset = canvas.Radius + 10f * ImGuiHelpers.GlobalScale + Vector2.Dot(size, axis) / 2;
        draw.AddText(center + axis * (entry ? -offset : offset) - size / 2,
            ImGui.ColorConvertFloat4ToU32(PlannerTheme.Muted), label);
    }

    private static void DrawTreeSummary(UnlockMapPresentation map, IReadOnlyDictionary<uint, UnlockMapDestinationPresentation> all,
        UnlockTreeLayout layout, uint? focus)
    {
        if (focus is { } id && all.TryGetValue(id, out var item))
        {
            var sector = item.Destination;
            var status = UnlockStateLabel(item.State, item.HasActiveAttempt);
            var source = string.Empty;
            if (item.IncomingRule is { } rule && all.TryGetValue(rule.SourcePoint, out var from))
            {
                var prefix = from.Destination.MapId == map.MapId ? "" : $"{from.Destination.MapName} ";
                source = $" · From {prefix}{from.Destination.Code}";
            }
            var first = item.BlockReason == UnlockDestinationBlockReason.EarlierSibling &&
                        item.BlockingPoint is { } blocker && all.TryGetValue(blocker, out var sibling)
                ? $" after {sibling.Destination.Code}" : string.Empty;
            PlannerUi.WrappedText($"{sector.Code} · {status}{source}{first} · R{sector.RequiredRank}", UnlockStateColor(item.State));
            return;
        }
        if (map.RemainingDestinations is not > 0)
        {
            PlannerUi.WrappedText(map.RemainingDestinations is null
                ? "Unlock progress unavailable."
                : $"All {map.TotalDestinations} destinations unlocked.", PlannerTheme.Muted);
            return;
        }

        var pairs = map.Destinations
            .Where(d => d.State == UnlockDestinationState.Discoverable && d.IncomingRule is not null)
            .OrderBy(d => layout.Positions[d.Destination.SectorId].Row)
            .Select(d => UnlockPathFormatter.Format(d, all));
        var hasPairs = false;
        foreach (var pair in pairs)
        {
            if (!hasPairs) ImGui.TextUnformatted("Next unlocks");
            hasPairs = true;
            PlannerUi.SameLineIfFits(pair);
            ImGui.TextColored(PlannerTheme.Amber, pair);
        }
        if (!hasPairs)
            PlannerUi.WrappedText("No discoveries available on this map yet.", PlannerTheme.Muted);
    }
}
