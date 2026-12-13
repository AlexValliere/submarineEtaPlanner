using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private static float MeasureHeaderColumn(
        IEnumerable<string> values,
        string label,
        float minimum,
        float maximum)
    {
        var widest = values.Append(label).Max(value => ImGui.CalcTextSize(value).X);
        return Math.Clamp(
            widest + (10f * ImGuiHelpers.GlobalScale),
            minimum * ImGuiHelpers.GlobalScale,
            maximum * ImGuiHelpers.GlobalScale);
    }

    private static string FitHeaderText(string text, float availableWidth)
    {
        if (ImGui.CalcTextSize(text).X <= availableWidth)
            return text;

        const string ellipsis = "…";
        if (ImGui.CalcTextSize(ellipsis).X > availableWidth)
            return string.Empty;

        var low = 0;
        var high = text.Length;
        while (low < high)
        {
            var length = (low + high + 1) / 2;
            if (ImGui.CalcTextSize(text[..length] + ellipsis).X <= availableWidth)
                low = length;
            else
                high = length - 1;
        }

        return text[..low].TrimEnd() + ellipsis;
    }

    private static void DrawFcProgressBackground(
        FcCurrentVoyageProgressPresentation currentVoyages,
        float height)
    {
        var primary = currentVoyages.Primary;
        var accent = GetCurrentVoyageColor(primary?.State);
        PlannerUi.DrawProgressBackground(
            ImGui.GetCursorScreenPos(),
            new Vector2(ImGui.GetContentRegionAvail().X, height),
            primary?.Fraction,
            accent,
            PlannerUi.PanelBackground,
            5f * ImGuiHelpers.GlobalScale);
    }

    private static Vector4 GetCurrentVoyageColor(CurrentVoyageProgressState? state)
        => state switch
        {
            CurrentVoyageProgressState.ReadyToCollect or CurrentVoyageProgressState.ReturnDue => PlannerUi.Amber,
            CurrentVoyageProgressState.Syncing => PlannerUi.Muted,
            _ => PlannerUi.Cyan,
        };

    private void DrawCurrentVoyageTooltipContents(
        CurrentVoyageProgressPresentation progress,
        SubmarineState? submarine)
    {
        ImGui.TextColored(PlannerUi.Teal, progress.SubmarineName);
        if (progress.ReturnAtUtc is { } returnAtUtc)
            ImGui.TextUnformatted($"Returns: {returnAtUtc.LocalDateTime:f}");
        if (progress.DepartedAtUtc is { } departedAtUtc)
            ImGui.TextUnformatted($"Departure (inferred): {departedAtUtc.LocalDateTime:g}");
        if (progress.Duration is { } duration)
            ImGui.TextUnformatted($"Total duration: {FormatDuration(duration)}");
        if (submarine?.CurrentRoute.Count > 0)
            ImGui.TextUnformatted($"Current route: {FormatRoute(submarine.CurrentRoute)}");
        if (!string.IsNullOrWhiteSpace(progress.ProgressUnavailableReason))
            ImGui.TextColored(PlannerUi.Amber, progress.ProgressUnavailableReason);
    }

    private void DrawSubDetails(PerSubEtaResult sub, bool showDiagnostics, DateTimeOffset renderNow)
    {
        if (sub.CurrentVoyageUnknown && sub.CurrentReturnAtUtc <= renderNow)
        {
            PlannerUi.Callout("current-voyage", FontAwesomeIcon.Ship, CurrentVoyageProgressFormatter.CheckWorkshopLabel,
                CurrentVoyageProgressFormatter.CheckWorkshopReason, PlannerUi.Amber);
        }
        else if (sub.CurrentRoute.Count > 0 && sub.CurrentReturnAtUtc is not null)
        {
            var readyToCollect = sub.CurrentReturnAtUtc.Value <= renderNow;
            PlannerUi.Callout(
                "current-voyage",
                FontAwesomeIcon.Ship,
                readyToCollect
                    ? "Voyage ready to collect"
                    : $"Current voyage · returns {sub.CurrentReturnAtUtc.Value.LocalDateTime:g}",
                !sub.IncludedInLevelingTarget
                    ? $"{FormatRoute(sub.CurrentRoute)}\nThis current voyage may update shared sector unlocks, but no future leveling voyage will be scheduled."
                    : readyToCollect
                        ? $"{FormatRoute(sub.CurrentRoute)}\nRetrieve it in-game, then wait for SubmarineTracker to record the actual EXP and rank. It remains included in Voyages left until then."
                        : $"{FormatRoute(sub.CurrentRoute)}\nThis underway voyage is included in Voyages left.",
                readyToCollect ? PlannerUi.Amber : PlannerUi.Cyan);
        }

        if (!sub.IsComplete && sub.IncompleteReason is not null)
            PlannerUi.Callout("sub-incomplete", FontAwesomeIcon.ExclamationTriangle, "Incomplete forecast", sub.IncompleteReason, PlannerUi.Amber);

        if (sub.Warnings.Count > 0)
        {
            PlannerUi.Callout(
                "sub-warnings",
                FontAwesomeIcon.ExclamationTriangle,
                "Warnings",
                string.Join("  •  ", sub.Warnings.Distinct()),
                PlannerUi.Amber);
        }

        if (sub.UnlockMilestones.Count > 0 && ImGui.CollapsingHeader("Unlock milestones"))
        {
            foreach (var milestone in sub.UnlockMilestones)
            {
                DrawBulletText(
                    $"{FormatMilestoneKind(milestone.Kind)}: {FormatPoint(milestone.SourcePoint)} → {FormatPoint(milestone.UnlockedPoint)} " +
                    $"at {milestone.ReturnAtUtc.LocalDateTime:g}");
            }
        }

        if (sub.VoyagePreview.Count == 0)
        {
            if (!sub.IsComplete) return;
            var awaitingCollection = sub.CurrentRoute.Count > 0 && sub.CurrentReturnAtUtc is not null;
            PlannerUi.Callout(
                "no-future-voyages",
                FontAwesomeIcon.CheckCircle,
                sub.IncludedInLevelingTarget ? "No further dispatches planned" : "No leveling voyages scheduled",
                sub.IncludedInLevelingTarget
                    ? awaitingCollection
                        ? "The current voyage is expected to reach the target when collected."
                        : "This submarine has reached the target rank."
                    : "This submarine is not included in the leveling target. Its current voyage remains visible because it may affect shared unlocks.",
                sub.IncludedInLevelingTarget ? PlannerUi.Green : PlannerUi.Muted);
            return;
        }

        var columnCount = showDiagnostics ? 10 : 8;
        var previewColumns = new List<ResponsiveTableColumn>
        {
            new("Step", Enumerable.Range(1, sub.VoyagePreview.Count).Select(index => index.ToString()), 42, 60),
            new("Returns", sub.VoyagePreview.Select(plan => plan.ReturnAtUtc.LocalDateTime.ToString("g")), 125, 180),
            new("Route", sub.VoyagePreview.Select(plan => FormatCompactRoute(plan.Route)), 130, 330, Flexible: true, FlexWeight: 1.1f),
            new("Why this route", sub.VoyagePreview.Select(plan => VoyageRoutePurposePresentation.Create(plan, point => this.catalog.PointName(point)).Label), 135, 360, Flexible: true, FlexWeight: 1.25f),
            new("EXP", sub.VoyagePreview.Select(plan => plan.ExpGain.ToString("N0")), 82, 120),
            new("Rank", sub.VoyagePreview.Select(plan => $"{plan.RankBefore}→{plan.RankAfter}"), 78, 110),
            new("Repeats", sub.VoyagePreview.Select(plan => plan.RepeatCount.ToString()), 65, 90),
            new("Build", sub.VoyagePreview.Select(plan => plan.BuildCode), 64, 100),
        };
        if (showDiagnostics)
        {
            previewColumns.Add(new ResponsiveTableColumn(
                "Per voyage",
                sub.VoyagePreview.Select(plan => $"{FormatDuration(plan.PerVoyageDuration == TimeSpan.Zero ? plan.Duration : plan.PerVoyageDuration)} / {(plan.ExpPerVoyage == 0 ? plan.ExpGain : plan.ExpPerVoyage):N0} EXP"),
                150,
                220));
            previewColumns.Add(new ResponsiveTableColumn("EXP/hour", sub.VoyagePreview.Select(plan => plan.ExpPerHour.ToString("N0")), 92, 125));
        }
        var layout = CalculateResponsiveTableLayout(ImGui.GetContentRegionAvail().X, previewColumns.ToArray());
        var needsHorizontalScroll = layout.RequiresHorizontalScroll;
        var needsVerticalScroll = sub.VoyagePreview.Count > 8;
        var flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable |
                    ImGuiTableFlags.SizingFixedFit;
        if (needsHorizontalScroll)
            flags |= ImGuiTableFlags.ScrollX;
        if (needsVerticalScroll)
            flags |= ImGuiTableFlags.ScrollY;

        var visibleRows = Math.Min(sub.VoyagePreview.Count, 8);
        var tableSize = new Vector2(-1, CalculateTableHeight(visibleRows, needsHorizontalScroll));
        if (!ImGui.BeginTable(
                "preview",
                columnCount,
                flags,
                tableSize,
                needsHorizontalScroll ? layout.InnerWidth : 0f))
            return;

        SetupResponsiveTableColumns(layout);
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        for (var i = 0; i < sub.VoyagePreview.Count; i++)
        {
            var plan = sub.VoyagePreview[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted((i + 1).ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(plan.ReturnAtUtc.LocalDateTime.ToString("g"));
            ImGui.TableNextColumn();
            DrawCompactRoute(plan.Route);
            if (plan.DependsOnProjectedUnlocks)
            {
                ImGui.SameLine();
                ImGui.TextColored(PlannerUi.Amber, "projected");
                if (ImGui.IsItemHovered())
                {
                    PlannerUi.Tooltip(
                        $"Available only after the forecasted unlock of " +
                        string.Join(", ", plan.RequiredProjectedUnlocks.Select(FormatPoint)) + ".");
                }
            }
            ImGui.TableNextColumn();
            var purpose = VoyageRoutePurposePresentation.Create(plan, point => this.catalog.PointName(point));
            ImGui.TextUnformatted(purpose.Label);
            PlannerUi.Tooltip(purpose.Tooltip);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(plan.ExpGain.ToString("N0"));
            if (ImGui.IsItemHovered())
                PlannerUi.Tooltip("Total EXP represented by this row. Batched rows combine repeated voyages.");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{plan.RankBefore}→{plan.RankAfter}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(plan.RepeatCount.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(plan.BuildCode);
            PlannerUi.Tooltip("Planned build used for this modeled future voyage.");
            if (showDiagnostics)
            {
                ImGui.TableNextColumn();
                var perDuration = plan.PerVoyageDuration == TimeSpan.Zero ? plan.Duration : plan.PerVoyageDuration;
                var perExp = plan.ExpPerVoyage == 0 ? plan.ExpGain : plan.ExpPerVoyage;
                ImGui.TextUnformatted($"{FormatDuration(perDuration)} / {perExp:N0} EXP");
                if (ImGui.IsItemHovered())
                    PlannerUi.Tooltip("Duration and EXP for one voyage before repeats.");
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(plan.ExpPerHour.ToString("N0"));
                if (ImGui.IsItemHovered())
                    PlannerUi.Tooltip("Expected EXP per real-time hour; this is a route-comparison rate, not EXP awarded per voyage.");
            }
        }

        ImGui.EndTable();
    }

    private static float CalculateTableHeight(
        int rowCount,
        bool hasHorizontalScrollbar,
        bool includeRowItemSpacing = false)
    {
        var style = ImGui.GetStyle();
        var headerHeight = ImGui.GetTextLineHeight() + (style.CellPadding.Y * 2f);
        var rowContentHeight = includeRowItemSpacing
            ? ImGui.GetFrameHeightWithSpacing()
            : ImGui.GetFrameHeight();
        var rowHeight = rowContentHeight + (style.CellPadding.Y * 2f);
        return headerHeight
               + (Math.Max(0, rowCount) * rowHeight)
               + (hasHorizontalScrollbar ? style.ScrollbarSize : 0f)
               + (4f * ImGuiHelpers.GlobalScale);
    }
}
