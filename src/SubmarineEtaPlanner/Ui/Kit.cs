using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;

namespace SubmarineEtaPlanner.Ui;

/// <summary>
/// Drawing shared by the pages. Each colour has one meaning: teal can be acted on now, amber needs
/// attention, red is urgent, violet blue is gil, orchid is submarine parts. Everything else, selection and favorites included, stays neutral.
/// </summary>
internal static class Kit
{
    internal static float S => ImGuiHelpers.GlobalScale;
    internal static float Line => ImGui.GetTextLineHeight();
    /// <summary>Column headings and other text that is only read once. Still above 4.5:1 on every surface.</summary>
    internal static Vector4 Faint => PlannerTheme.WithAlpha(PlannerTheme.Muted, .74f);
    internal static ImDrawListPtr Draw => ImGui.GetWindowDrawList();
    internal static uint U(Vector4 color) => ImGui.ColorConvertFloat4ToU32(color);
    internal static float W(string text) => ImGui.CalcTextSize(text).X;

    internal static float Text(float x, float y, string text, Vector4 color)
    {
        Draw.AddText(new Vector2(x, y), U(color), text);
        return x + W(text);
    }

    internal static void TextRight(float right, float y, string text, Vector4 color) => Text(right - W(text), y, text, color);
    internal static void TextCenter(float x, float y, string text, Vector4 color) => Text(MathF.Round(x - W(text) / 2), y, text, color);

    internal static string Fit(string text, float width)
    {
        if (W(text) <= width) return text;
        var length = text.Length;
        while (length > 1 && W(text[..length].TrimEnd() + "…") > width) length--;
        return text[..length].TrimEnd() + "…";
    }

    internal static void Icon(Vector2 center, FontAwesomeIcon icon, Vector4 color, float scale = 1)
    {
        using var font = Plugin.PluginInterface.UiBuilder.IconFontHandle.Push();
        var glyph = icon.ToIconString();
        var size = ImGui.CalcTextSize(glyph) * scale;
        Draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * scale, new Vector2(MathF.Round(center.X - size.X / 2), MathF.Round(center.Y - size.Y / 2)), U(color), glyph);
    }

    internal static void Fill(Vector2 min, Vector2 max, Vector4 color, float rounding = 0) => Draw.AddRectFilled(min, max, U(color), rounding * S);
    internal static void FillBottom(Vector2 min, Vector2 max, Vector4 color, float rounding)
        => Draw.AddRectFilled(min, max, U(color), rounding * S, ImDrawFlags.RoundCornersBottom);
    internal static void Outline(Vector2 min, Vector2 max, Vector4 color, float rounding = 0) => Draw.AddRect(min, max, U(color), rounding * S, 0, MathF.Max(1, S * .75f));
    internal static void Rule(float left, float right, float y, float alpha = .55f)
        => Draw.AddLine(new Vector2(left, y), new Vector2(right, y), U(PlannerTheme.WithAlpha(PlannerTheme.Border, alpha)), MathF.Max(1, S * .75f));

    /// <summary>A heading centred on the controls beside it, so the first row reads as one line.</summary>
    internal static void Heading(PlannerTypography typography, string text)
    {
        var origin = ImGui.GetCursorScreenPos();
        // Share a baseline with the controls on the same row. The font's ascent is about 80% of its height.
        var baseline = origin.Y + ImGui.GetStyle().FramePadding.Y + MathF.Round(Line * .8f);
        Vector2 size;
        using (typography.Heading())
        {
            size = ImGui.CalcTextSize(text);
            Text(origin.X, baseline - MathF.Round(size.Y * .8f), text, PlannerTheme.Text);
        }
        ImGui.Dummy(new Vector2(size.X, ImGui.GetFrameHeight()));
    }

    /// <summary>Draws wrapped text at an absolute position and returns the line below it.</summary>
    internal static float Wrapped(float x, float y, float width, string text, Vector4 color)
    {
        var size = ImGui.CalcTextSize(text, false, MathF.Max(1f, width));
        ImGui.SetCursorScreenPos(new Vector2(x, y));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + MathF.Max(1f, width));
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();
        return y + size.Y;
    }

    /// <summary>A hit area without a look of its own. The caller draws it, then calls <see cref="Focus"/>.</summary>
    internal static bool Hit(string id, Vector2 origin, Vector2 size)
    {
        ImGui.SetCursorScreenPos(origin);
        return ImGui.InvisibleButton(id, Vector2.Max(size, Vector2.One));
    }

    /// <summary>A hit area behind controls that are submitted after it. It is for the mouse only: the arrow keys would
    /// otherwise jump between this area and the first control on it, and never reach the others.</summary>
    internal static bool HitBeneath(string id, Vector2 origin, Vector2 size)
    {
        ImGui.SetCursorScreenPos(origin);
        ImGuiP.PushItemFlag(ImGuiItemFlags.NoNav, true);
        var clicked = ImGui.InvisibleButton(id, Vector2.Max(size, Vector2.One), (ImGuiButtonFlags)ImGuiButtonFlagsPrivate.AllowItemOverlap);
        ImGui.SetItemAllowOverlap();
        ImGuiP.PopItemFlag();
        return clicked;
    }

    /// <summary>For tooltips on parts of a row. A mouse left resting there does not count once keyboard or gamepad takes over.</summary>
    internal static bool Pointed(Vector2 min, Vector2 max) =>
        ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max) && !ImGui.GetCurrentContext().NavDisableMouseHover;

    /// <summary>Shows where keyboard or gamepad focus is on the last hit area. ImGui only does this for its own controls.</summary>
    internal static void Focus(Vector2 min, Vector2 max, float rounding = 5)
    {
        if (ImGui.IsItemFocused() && ImGui.GetIO().NavVisible) Outline(min, max, PlannerTheme.Text, rounding);
    }

    internal static float SegmentsWidth(params string[] labels) => labels.Sum(label => W(label) + 22f * S);

    /// <summary>One container for mutually exclusive views, used the same way on every page.</summary>
    internal static int Segments(string id, int selected, params string[] labels)
    {
        var height = ImGui.GetFrameHeight();
        var pad = 11f * S;
        var origin = ImGui.GetCursorScreenPos();
        var total = SegmentsWidth(labels);
        Fill(origin, origin + new Vector2(total, height), PlannerTheme.Sidebar, 6);
        Outline(origin, origin + new Vector2(total, height), PlannerTheme.Border, 6);
        var x = origin.X;
        for (var index = 0; index < labels.Length; index++)
        {
            var min = new Vector2(x, origin.Y);
            var size = new Vector2(W(labels[index]) + pad * 2, height);
            if (Hit($"##{id}-{index}", min, size)) selected = index;
            var active = index == selected;
            var inset = new Vector2(2.5f * S);
            if (active || ImGui.IsItemHovered()) Fill(min + inset, min + size - inset, active ? PlannerTheme.Hover : PlannerTheme.Input, 4);
            Text(x + pad, origin.Y + (height - Line) / 2, labels[index], active ? PlannerTheme.Text : PlannerTheme.Muted);
            Focus(min, min + size, 6);
            x += size.X;
        }
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(total, height));
        return selected;
    }

    /// <summary>A filter that says how many rows it will leave. A zero count recedes and cannot be pressed.</summary>
    internal static bool Chip(string id, string label, int count, bool selected, Vector4 accent)
    {
        var height = ImGui.GetFrameHeight();
        var pad = 10f * S;
        var gap = 6f * S;
        var number = count.ToString();
        var size = new Vector2(W(label) + W(number) + pad * 2 + gap, height);
        var origin = ImGui.GetCursorScreenPos();
        var empty = count == 0 && !selected;
        var clicked = Hit($"##{id}", origin, size) && !empty;
        var hovered = ImGui.IsItemHovered() && !empty;
        if (selected || hovered) Fill(origin, origin + size, selected ? PlannerTheme.Hover : PlannerTheme.Input, 6);
        Outline(origin, origin + size, selected ? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Border, empty ? .5f : 1f), 6);
        var y = origin.Y + (height - Line) / 2;
        var x = Text(origin.X + pad, y, label, empty ? Faint : selected ? PlannerTheme.Text : PlannerTheme.Muted);
        Text(x + gap, y, number, empty ? Faint : accent);
        Focus(origin, origin + size, 6);
        return clicked;
    }

    internal static float ClearableWidth(string label) => W(label) + 20f * S + Line;

    /// <summary>A filter that is on. It says what is left out of view, and one click brings it back.</summary>
    internal static bool Clearable(string id, string label, string tooltip)
    {
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(ClearableWidth(label), ImGui.GetFrameHeight());
        var clicked = Hit($"##{id}", origin, size);
        Fill(origin, origin + size, ImGui.IsItemHovered() ? PlannerTheme.Hover : PlannerTheme.Input, 6);
        Text(origin.X + 10f * S, origin.Y + (size.Y - Line) / 2, label, PlannerTheme.Text);
        Icon(origin + new Vector2(size.X - 9f * S - Line * .3f, size.Y / 2), FontAwesomeIcon.Times, PlannerTheme.Muted);
        Focus(origin, origin + size, 6);
        PlannerUi.Tooltip(tooltip);
        return clicked;
    }

    /// <summary>One that is not enabled stays focusable, so stepping to an end does not drop keyboard or gamepad focus.</summary>
    internal static bool IconButton(string id, FontAwesomeIcon icon, string tooltip, Vector4? color = null, bool enabled = true)
    {
        var side = ImGui.GetFrameHeight();
        var origin = ImGui.GetCursorScreenPos();
        var clicked = Hit($"##{id}", origin, new Vector2(side)) && enabled;
        var hovered = ImGui.IsItemHovered() && enabled;
        if (hovered) Fill(origin, origin + new Vector2(side), PlannerTheme.Hover, 5);
        Icon(origin + new Vector2(side / 2), icon, hovered ? PlannerTheme.Text : enabled ? color ?? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Muted, .35f));
        Focus(origin, origin + new Vector2(side));
        PlannerUi.Tooltip(tooltip);
        return clicked;
    }

    /// <summary>A small question mark after a label, so an explanation is there to find without taking a line of its own.</summary>
    internal static void Help(string id, string text)
    {
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(Line, ImGui.GetFrameHeight());
        Hit($"##help-{id}", origin, size);
        Icon(origin + size / 2, FontAwesomeIcon.QuestionCircle, ImGui.IsItemHovered() ? PlannerTheme.Text : PlannerTheme.WithAlpha(PlannerTheme.Muted, .5f), .72f);
        Focus(origin, origin + size, 3);
        PlannerUi.Tooltip(text);
    }

    /// <summary>Underlined text that goes somewhere. A height centres it beside taller controls.</summary>
    internal static bool Link(string id, string text, Vector4? color = null, float? height = null)
    {
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(W(text), height ?? Line + 4 * S);
        var clicked = Hit($"##{id}", origin, size);
        var hovered = ImGui.IsItemHovered();
        var top = MathF.Round(origin.Y + (size.Y - Line) / 2);
        Text(origin.X, top, text, hovered ? PlannerTheme.Text : color ?? PlannerTheme.Muted);
        Draw.AddLine(new Vector2(origin.X, top + Line), new Vector2(origin.X + size.X, top + Line),
            U(PlannerTheme.WithAlpha(color ?? PlannerTheme.Muted, hovered ? .9f : .4f)), MathF.Max(1, S * .75f));
        Focus(origin - new Vector2(3f * S, 0), origin + size + new Vector2(3f * S, 0), 3);
        return clicked;
    }

    internal static void Bar(float x, float y, float width, float height, float fraction, Vector4 color)
    {
        Fill(new Vector2(x, y), new Vector2(x + width, y + height), PlannerTheme.WithAlpha(PlannerTheme.Muted, .16f), height / S / 2);
        if (fraction <= 0) return;
        Fill(new Vector2(x, y), new Vector2(x + MathF.Max(height, width * Math.Clamp(fraction, 0, 1)), y + height), color, height / S / 2);
    }

    internal static string Count(int count, string one) => $"{count} {one}{(count == 1 ? "" : "s")}";
}
