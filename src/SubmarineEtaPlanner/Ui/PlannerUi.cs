using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

internal static class PlannerUi
{
    internal static readonly Vector4 PanelBackground = PlannerTheme.Panel;
    internal static readonly Vector4 Cyan = PlannerTheme.Cyan;
    internal static readonly Vector4 Amber = PlannerTheme.Amber;
    internal static readonly Vector4 Green = PlannerTheme.Green;
    internal static readonly Vector4 Red = PlannerTheme.Red;
    internal static readonly Vector4 Muted = PlannerTheme.Muted;

    internal static void DrawBalanceTooltip(GilBalanceOverview balances)
    {
        BeginTooltip();
        WrappedText($"{balances.RecordedGil:N0} gil{(balances.IsPartial ? " or more" : "")}");
        if (balances.WalletGil is { } wallets)
            WrappedText($"{wallets:N0} in {balances.ObservedWalletCount} character wallet{(balances.ObservedWalletCount == 1 ? "" : "s")}", Muted);
        WrappedText(balances.ChestGil is { } chests
            ? $"{chests:N0} in {balances.ObservedChestCount} of {balances.VisibleFcCount} FC chests" : "No FC chest opened yet", Muted);
        if (balances.OldestObservationAtUtc is { } oldest)
            WrappedText($"Oldest count: {PlannerTime.When(oldest, DateTimeOffset.UtcNow)}. Hidden FCs and retainers are not included.", Muted);
        ImGui.Spacing();
        WrappedText("Click to open Income → Balances");
        EndTooltip();
    }

    internal static void SameLineIfFits(string label, float extraWidth = 0)
    {
        var style = ImGui.GetStyle();
        var width = ImGui.CalcTextSize(label).X + style.FramePadding.X * 2 + extraWidth;
        var right = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;
        if (ImGui.GetItemRectMax().X + style.ItemSpacing.X + width <= right)
            ImGui.SameLine();
    }

    internal static void WrappedText(string text, Vector4? color = null)
    {
        if (color is { } value) ImGui.PushStyleColor(ImGuiCol.Text, value);
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        if (color is not null) ImGui.PopStyleColor();
    }

    internal static void Callout(string id, FontAwesomeIcon icon, string title, string body, Vector4 accent)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var padding = ImGui.GetStyle().WindowPadding;
        var wrapWidth = Math.Max(1f, ImGui.GetContentRegionAvail().X - padding.X * 2);
        float iconWidth;
        using (Plugin.PluginInterface.UiBuilder.IconFontHandle.Push())
            iconWidth = ImGui.CalcTextSize(icon.ToIconString()).X;
        var titleHeight = ImGui.CalcTextSize(title, false, Math.Max(1f, wrapWidth - iconWidth - ImGui.GetStyle().ItemSpacing.X)).Y;
        var bodyHeight = ImGui.CalcTextSize(body, false, wrapWidth).Y;
        var height = Math.Max(68f * scale, padding.Y * 2 + titleHeight + ImGui.GetStyle().ItemSpacing.Y + bodyHeight);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Lerp(PanelBackground, accent, 0.035f));
        ImGui.PushStyleColor(ImGuiCol.Border, PlannerTheme.WithAlpha(accent, 0.3f));
        if (ImGui.BeginChild(id, new Vector2(-1, height), true, ImGuiWindowFlags.NoScrollbar))
        {
            Icon(icon, accent);
            ImGui.SameLine();
            WrappedText(title, accent);
            WrappedText(body);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);
    }

    internal static bool IconButton(string id, FontAwesomeIcon icon, string tooltip)
    {
        var clicked = ImGuiComponents.IconButton(id, icon);
        Tooltip(tooltip);
        return clicked;
    }

    internal static bool IconButtonWithText(string id, FontAwesomeIcon icon, string label)
        => ImGuiComponents.IconButtonWithText(icon, $"{label}##{id}", Vector2.Zero);

    internal static void Icon(FontAwesomeIcon icon, Vector4 color)
    {
        using var font = Plugin.PluginInterface.UiBuilder.IconFontHandle.Push();
        ImGui.TextColored(color, icon.ToIconString());
    }

    internal static bool PrimaryButton(string label)
    {
        using var style = PlannerTheme.PrimaryButton();
        return ImGui.Button(label);
    }

    internal static void BeginTooltip(float? preferredWidth = null)
    {
        var viewportWidth = ImGui.GetWindowViewport().WorkSize.X;
        var width = Math.Min(preferredWidth ?? 380f * ImGuiHelpers.GlobalScale,
            Math.Max(1f, viewportWidth - 24f * ImGuiHelpers.GlobalScale));
        ImGui.SetNextWindowSizeConstraints(new(width, 0f), new(width, float.MaxValue));
        ImGui.PushStyleColor(ImGuiCol.Text, PlannerTheme.Text);
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(0);
    }

    internal static void EndTooltip()
    {
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
        ImGui.PopStyleColor();
    }

    internal static void Tooltip(string text)
    {
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) return;
        var preferredWidth = Math.Min(380f * ImGuiHelpers.GlobalScale,
            ImGui.CalcTextSize(text).X + ImGui.GetStyle().WindowPadding.X * 2);
        BeginTooltip(preferredWidth);
        WrappedText(text);
        EndTooltip();
    }
}
