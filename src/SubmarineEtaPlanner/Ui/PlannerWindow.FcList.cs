using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>A list with one row per FC, numbers under headings that sort it, and details that open in place. Income and Parts are built on it.</summary>
public sealed partial class PlannerWindow
{
    private string? revealFc;
    // Found while drawing the rows and used from the next frame: the picture above them needs it first.
    private string? pointedFc;
    private string? openedFc;

    private readonly record struct FcColumn(string Label, float Width, string Help = "", Vector4? Swatch = null);

    /// <param name="Page">Which list the row belongs to, so the same FC can be open in one and closed in another.</param>
    /// <param name="Cells">The right edge of each number column.</param>
    private readonly record struct FcLayout(string Page, float Left, float Name, float World, float Bar, float BarEnd, float[] Cells, float Right);

    private readonly record struct FcRow(bool Visible, bool Open, float Text, Vector2 Min, Vector2 Max);

    /// <summary>The answer in large type, and what it covers right behind it.</summary>
    /// <returns>Where the sentence under it starts.</returns>
    private float DrawAnswer(string figure, string context, string help)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        Vector2 size;
        using (this.typography.Value())
        {
            size = ImGui.CalcTextSize(figure);
            Kit.Text(origin.X, origin.Y, figure, PlannerTheme.Text);
        }
        // Both sizes share a baseline. The font's ascent is about 80% of its height.
        var y = origin.Y + MathF.Round(size.Y * .8f) - MathF.Round(Kit.Line * .8f);
        var x = Kit.Text(origin.X + size.X + 9f * s, y, context, PlannerTheme.Muted);
        ImGui.SetCursorScreenPos(new Vector2(x + 3f * s, y + Kit.Line / 2 - ImGui.GetFrameHeight() / 2));
        Kit.Help("answer", help);
        ImGui.SetCursorScreenPos(origin);
        return origin.Y + MathF.Max(size.Y, ImGui.GetFrameHeight()) + 5f * s;
    }

    private static FcLayout CreateFcLayout(string page, IReadOnlyCollection<FcState> fleets, params FcColumn[] columns)
    {
        var s = Kit.S;
        var left = ImGui.GetCursorScreenPos().X;
        var right = left + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 8f * s;
        var name = left + 28f * s;
        float Widest(Func<FcState, string> text, float minimum, float maximum)
            => Math.Clamp(fleets.Select(fc => Kit.W(text(fc))).DefaultIfEmpty().Max(), minimum * s, maximum * s);
        var world = name + Widest(fc => fc.FreeCompanyTag, 40f, 74f) + 12f * s;
        // Submarine names share this space, so it never gets narrower than one of those.
        var bar = Math.Max(world + Widest(fc => fc.World, 56f, 104f), name + 142f * s) + 16f * s;
        var cells = new float[columns.Length];
        var edge = right - 32f * s;
        for (var index = columns.Length - 1; index >= 0; index--)
        {
            cells[index] = edge;
            edge -= columns[index].Width + 24f * s;
        }
        return new(page, left, name, world, bar, Math.Max(bar + 20f * s, edge + 4f * s), cells, right);
    }

    private static FcColumn Column(string label, IEnumerable<string> values, string help = "", Vector4? swatch = null)
        => new(label, Math.Max(Kit.W(label) + (swatch is null ? 0 : 14f * Kit.S), values.Select(Kit.W).DefaultIfEmpty().Max()), help, swatch);

    private static void DrawNoMatch(ref string search)
    {
        ImGui.Dummy(new Vector2(0, 16f * Kit.S));
        ImGui.TextColored(PlannerTheme.Muted, "No FC matches this search.");
        if (Kit.Link("search-clear", "Show every FC", PlannerTheme.Teal)) search = string.Empty;
    }

    /// <summary>The headings sort the list. The one in use is written in full colour, with an arrow.</summary>
    /// <param name="sorted">The column the list is ordered by, or -1 for the FC.</param>
    /// <returns>The heading that was clicked, or the current one.</returns>
    private static int DrawFcHeadings(FcLayout layout, FcColumn[] columns, int sorted, bool sortable = true)
    {
        var s = Kit.S;
        var top = ImGui.GetCursorScreenPos().Y;
        var height = Kit.Line + 8f * s;
        var chosen = sorted;
        if (Heading(-1, "FC", layout.Name, "Sort by name")) chosen = -1;
        for (var index = 0; index < columns.Length; index++)
        {
            var (label, _, help, _) = columns[index];
            if (Heading(index, label, layout.Cells[index] - Kit.W(label), help)) chosen = index;
        }
        ImGui.SetCursorScreenPos(new Vector2(layout.Left, top));
        ImGui.Dummy(new Vector2(1, height));
        return chosen;

        bool Heading(int index, string label, float x, string help)
        {
            var active = index == sorted;
            var arrow = active && sortable ? 13f * s : 0;
            var min = new Vector2(x - 5f * s - arrow, top);
            var size = new Vector2(Kit.W(label) + 10f * s + arrow, height);
            var clicked = false;
            var hovered = false;
            if (sortable)
            {
                clicked = Kit.Hit($"##sort-{index}", min, size);
                hovered = ImGui.IsItemHovered();
                Kit.Focus(min, min + size, 3);
                if (help.Length > 0) PlannerUi.Tooltip(help);
            }
            var y = top + (height - Kit.Line) / 2;
            Kit.Text(x, y, label, hovered ? PlannerTheme.Text : active && sortable ? PlannerTheme.Muted : Kit.Faint);
            if (arrow > 0) Kit.Icon(new Vector2(x - (index < 0 ? -Kit.W(label) - 9f * s : 9f * s), y + Kit.Line / 2), FontAwesomeIcon.CaretDown, PlannerTheme.Muted, .8f);
            if (index >= 0 && columns[index].Swatch is { } swatch)
                Kit.Fill(new Vector2(x - arrow - 14f * s, y + Kit.Line / 2 - 4f * s), new Vector2(x - arrow - 6f * s, y + Kit.Line / 2 + 4f * s), swatch, 2);
            return clicked;
        }
    }

    private const float FcRowHeight = 33f;

    /// <summary>The part every view draws the same way: the star, the FC, and opening the row in place.</summary>
    /// <param name="holdsControls">For rows with buttons of their own, which then come before opening the row.</param>
    private FcRow BeginFcRow(FcState fc, FcLayout layout, bool holdsControls = false)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var end = new Vector2(layout.Right, origin.Y + FcRowHeight * s);
        var key = $"{layout.Page}:{fc.FcIdKey}";
        // A link from another page arrives with its FC open and in view.
        if (this.revealFc == fc.FcIdKey)
        {
            this.expandedSubmarines.Add(key);
            ImGui.SetScrollFromPosY(origin.Y - ImGui.GetWindowPos().Y, .2f);
        }
        var open = this.expandedSubmarines.Contains(key);
        var visible = ImGui.IsRectVisible(origin, end);
        var hovered = visible && Kit.Pointed(origin, end);
        if (visible)
        {
            if (open || hovered) Kit.Fill(origin, end, open ? PlannerTheme.Input : PlannerTheme.Panel, 6);
            else Kit.Rule(layout.Name, layout.Right, end.Y, .38f);
            DrawPin(fc.FcIdKey, origin + new Vector2(2f * s, 0), end.Y - origin.Y, hovered, "at the top");
        }
        // Only the drawing is skipped out of sight. Focus needs the target there to scroll to it.
        // With controls in the row, its name takes the focus and what is around them only the mouse.
        var split = holdsControls ? layout.Bar - 8f * s : layout.Right;
        var clicked = Kit.Hit($"##{key}", origin + new Vector2(PinWidth * s, 0), new Vector2(split - origin.X - PinWidth * s, end.Y - origin.Y));
        if (hovered || ImGui.IsItemFocused() && ImGui.GetIO().NavVisible) this.pointedFc = fc.FcIdKey;
        var text = MathF.Round(origin.Y + (end.Y - origin.Y - Kit.Line) / 2);
        if (visible) Kit.Focus(origin, end);
        if (holdsControls) clicked |= Kit.HitBeneath($"##rest-{key}", origin with { X = split }, end - origin with { X = split });
        if (clicked)
        {
            if (this.expandedSubmarines.Add(key)) this.openedFc = fc.FcIdKey;
            else this.expandedSubmarines.Remove(key);
        }
        if (visible)
        {
            Kit.Text(layout.Name, text, Kit.Fit(fc.FreeCompanyTag, layout.World - layout.Name - 8f * s), PlannerTheme.Text);
            Kit.Text(layout.World, text, Kit.Fit(string.IsNullOrWhiteSpace(fc.World) ? "–" : fc.World, layout.Bar - layout.World - 8f * s), PlannerTheme.Muted);
            Kit.Icon(new Vector2(layout.Right - 11f * s, (origin.Y + end.Y) / 2), open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight,
                hovered || open ? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Muted, .35f));
        }
        ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
        return new(visible, open, text, origin, end);
    }

    /// <summary>The panel is drawn behind text whose height is only known afterwards.</summary>
    /// <returns>The first line below the sentence and the links.</returns>
    private float BeginFcDetail(string fcId, FcLayout layout, string sentence, Vector4 color)
    {
        var s = Kit.S;
        var top = ImGui.GetCursorScreenPos().Y + 9f * s;
        Kit.Draw.ChannelsSplit(2);
        Kit.Draw.ChannelsSetCurrent(1);
        var right = layout.Right - 14f * s;
        // The other pages only know FCs that SubmarineTracker has.
        var linked = this.snapshot?.FreeCompanies.Any(fc => fc.FcIdKey == fcId) == true;
        var y = Kit.Wrapped(layout.Name, top, (linked ? FcLinksLeft(right) - 20f * s : right) - layout.Name, sentence, color);
        if (linked) DrawFcLinks(fcId, right, top);
        return y + 8f * s;
    }

    private void EndFcDetail(string fcId, float start, float y, FcLayout layout)
    {
        y += 5f * Kit.S;
        Kit.Draw.ChannelsSetCurrent(0);
        Kit.FillBottom(new Vector2(layout.Left, start), new Vector2(layout.Right, y), PlannerTheme.Panel, 6);
        Kit.Draw.ChannelsMerge();
        // The list is short under the chart, so a row opened near its end brings its details into view.
        if (this.openedFc == fcId)
        {
            this.openedFc = null;
            var window = ImGui.GetWindowPos().Y;
            var top = start - FcRowHeight * Kit.S;
            var below = y + 6f * Kit.S - window - ImGui.GetWindowHeight();
            if (below > 0) ImGui.SetScrollY(ImGui.GetScrollY() + Math.Min(below, top - window));
        }
        ImGui.SetCursorScreenPos(new Vector2(layout.Left, y + 6f * Kit.S));
        ImGui.Dummy(new Vector2(1, 0));
    }

    private static void DrawFcCell(FcLayout layout, int column, float y, string text, Vector4 color)
        => Kit.TextRight(layout.Cells[column], y, text, color);

    /// <summary>One bar per row on one scale. Several parts sit end to end, with a gap between them.</summary>
    private static void DrawFcBar(FcLayout layout, float middle, float height, double scale, params ReadOnlySpan<(double Value, Vector4 Color)> parts)
    {
        var s = Kit.S;
        var x = layout.Bar;
        foreach (var (value, color) in parts)
        {
            if (value <= 0) continue;
            var width = Math.Max(2f * s, (float)(value / scale) * (layout.BarEnd - layout.Bar));
            Kit.Fill(new Vector2(x, middle - height * s / 2), new Vector2(x + width, middle + height * s / 2), color, 2);
            x += width + 2f * s;
        }
    }

    private static bool BeginFcList(string id)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        return ImGui.BeginChild(id, new Vector2(-1, -1), false, ImGuiWindowFlags.NavFlattened);
    }

    private static void EndFcList()
    {
        ImGui.Dummy(new Vector2(1, 8f * Kit.S));
        ImGui.EndChild();
        ImGui.PopStyleVar();
    }
}
