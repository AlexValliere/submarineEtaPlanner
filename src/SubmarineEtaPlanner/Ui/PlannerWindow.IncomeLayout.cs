using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private bool showIncomeMethod;
    private bool showProjectionMethod;
    private bool showBalanceMethod;

    private void DrawIncomeTabs()
    {
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        ReadOnlySpan<IncomeDisplayMode> modes = [IncomeDisplayMode.History, IncomeDisplayMode.Projection, IncomeDisplayMode.Balances];
        foreach (var mode in modes)
        {
            var label = mode.ToString();
            if (mode != IncomeDisplayMode.History) PlannerUi.SameLineIfFits(label);
            var selected = this.configuration.IncomeDisplayMode == mode;
            ImGui.PushStyleColor(ImGuiCol.Text, selected ? PlannerUi.Teal : PlannerUi.Muted);
            if (ImGui.Button($"{label}##income-mode-{mode}") && !selected)
            {
                this.configuration.IncomeDisplayMode = mode;
                this.saveConfiguration();
            }
            ImGui.PopStyleColor();
            if (!selected) continue;
            var end = ImGui.GetItemRectMax();
            ImGui.GetWindowDrawList().AddRectFilled(
                new Vector2(ImGui.GetItemRectMin().X, end.Y - 2f * ImGuiHelpers.GlobalScale),
                end, ImGui.GetColorU32(PlannerUi.Teal));
        }
        ImGui.PopStyleColor();
    }

    // Keep the entire group together when the space beside the preceding item is too narrow.
    private static void IncomeRightAlignIfFits(float width)
    {
        var left = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X - width;
        if (left >= ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X)
            ImGui.SameLine(0, left - ImGui.GetItemRectMax().X);
    }

    private static void DrawIncomeContext(string text)
    {
        IncomeRightAlignIfFits(ImGui.CalcTextSize(text).X + 2f);
        ImGui.AlignTextToFramePadding();
        PlannerUi.WrappedText(text, PlannerUi.Muted);
    }

    private static void AlignIncomePeriods(params ReadOnlySpan<string> labels)
    {
        var style = ImGui.GetStyle();
        var width = (labels.Length - 1) * style.ItemSpacing.X + 2f;
        foreach (var label in labels)
            width += ImGui.CalcTextSize(label).X + style.FramePadding.X * 2;
        IncomeRightAlignIfFits(width);
    }

    private static bool IncomeDisclosure(string id, string label, bool open, bool right = false)
    {
        var padding = ImGui.GetStyle().FramePadding;
        var width = ImGui.CalcTextSize(label).X + PlannerUi.ButtonIconSpace + padding.X * 2;
        if (right) IncomeRightAlignIfFits(width);
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        var clicked = ImGui.Button($"##{id}", new Vector2(width, ImGui.GetFrameHeight()));
        ImGui.PopStyleColor();
        var origin = ImGui.GetItemRectMin() + padding;
        var color = open || ImGui.IsItemHovered() ? PlannerUi.Teal : PlannerUi.Muted;
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        PlannerUi.DrawDisclosureArrow(origin, ImGui.GetTextLineHeight(), open);
        ImGui.PopStyleColor();
        ImGui.GetWindowDrawList().AddText(origin + new Vector2(PlannerUi.ButtonIconSpace, 0), ImGui.GetColorU32(color), label);
        return clicked;
    }

    private readonly record struct IncomeCard(FontAwesomeIcon Icon, Vector4 Accent,
        string Label, string Value, string Detail, string? Warning = null);

    private void DrawIncomeCards(string id, IncomeCard first, IncomeCard second, IncomeCard third)
    {
        var available = ImGui.GetContentRegionAvail().X;
        var gap = ImGui.GetStyle().ItemSpacing.X;
        var wrap = available < 550f * ImGuiHelpers.GlobalScale;
        var width = MathF.Floor(wrap ? (available - gap) / 2 : (available - gap * 2) / 3);
        var thirdWidth = wrap ? available : available - 2 * (width + gap);
        // Match the panels on each row even when a caption wraps at a larger font size.
        var firstHeight = MeasureIncomeCard(first, width, out var firstInline);
        var secondHeight = MeasureIncomeCard(second, width, out var secondInline);
        var thirdHeight = MeasureIncomeCard(third, thirdWidth, out var thirdInline);
        var rowHeight = Math.Max(firstHeight, secondHeight);
        if (!wrap) rowHeight = Math.Max(rowHeight, thirdHeight);
        ImGui.PushID(id);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, PlannerUi.PanelBackground);
        ImGui.PushStyleColor(ImGuiCol.Border, PlannerUi.Border);
        DrawIncomeCard("first", first, new(width, rowHeight), firstInline);
        ImGui.SameLine();
        DrawIncomeCard("second", second, new(width, rowHeight), secondInline);
        if (!wrap) ImGui.SameLine();
        DrawIncomeCard("third", third, new(thirdWidth, wrap ? thirdHeight : rowHeight), thirdInline);
        ImGui.PopStyleColor(2);
        ImGui.PopID();
    }

    private float MeasureIncomeCard(IncomeCard card, float width, out bool inlineWarning)
    {
        var style = ImGui.GetStyle();
        var gap = 3f * ImGuiHelpers.GlobalScale;
        var inner = Math.Max(1f, width - style.WindowPadding.X * 2 - 2);
        var glyph = card.Icon.ToIconString();
        Vector2 iconSize;
        using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
            iconSize = ImGui.CalcTextSize(glyph);
        var labelWidth = Math.Max(1f, inner - iconSize.X - style.ItemInnerSpacing.X);
        var labelHeight = Math.Max(iconSize.Y, ImGui.CalcTextSize(card.Label, false, labelWidth).Y);
        float valueHeight;
        using (this.typography.Value()) valueHeight = ImGui.CalcTextSize(card.Value, false, inner).Y;
        var detailHeight = ImGui.CalcTextSize(card.Detail, false, inner).Y;
        inlineWarning = card.Warning is { } warning &&
            ImGui.CalcTextSize(card.Detail).X + style.ItemInnerSpacing.X + ImGui.CalcTextSize(warning).X <= inner;
        if (card.Warning is not null && !inlineWarning)
            detailHeight += gap + ImGui.CalcTextSize(card.Warning, false, inner).Y;
        return MathF.Ceiling(style.WindowPadding.Y * 2 + labelHeight + valueHeight + detailHeight + gap * 2 + 2);
    }

    private void DrawIncomeCard(string id, IncomeCard card, Vector2 size, bool inlineWarning)
    {
        if (ImGui.BeginChild(id, size, true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemInnerSpacing.X, 3f * ImGuiHelpers.GlobalScale));
            PlannerUi.Icon(card.Icon, card.Accent);
            ImGui.SameLine();
            PlannerUi.WrappedText(card.Label, PlannerUi.Muted);
            using (this.typography.Value()) PlannerUi.WrappedText(card.Value);
            PlannerUi.WrappedText(card.Detail, PlannerUi.Muted);
            if (card.Warning is not null)
            {
                if (inlineWarning) ImGui.SameLine();
                PlannerUi.WrappedText(card.Warning, PlannerUi.Amber);
            }
            ImGui.PopStyleVar();
        }
        ImGui.EndChild();
    }
}
