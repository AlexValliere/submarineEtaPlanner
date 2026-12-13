using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private OperationsAttentionFilter attentionFilter;
    private bool returnTimeline;

    private void DrawOperationsPage()
    {
        var currentSnapshot = EnsureFleetSnapshot();
        if (currentSnapshot is null) return;
        DrawFleetNotices(currentSnapshot);
        if (DrawNoVisibleFreeCompanies(currentSnapshot)) return;
        DrawSearch("Search FC, world, or submarine…");
        PlannerUi.SameLineIfFits("All fleets");
        DrawOperationsViewButton("All fleets", OperationsView.AllFleets);
        PlannerUi.SameLineIfFits("Leveling");
        DrawOperationsViewButton("Leveling", OperationsView.Leveling);
        PlannerUi.SameLineIfFits("Farming");
        DrawOperationsViewButton("Farming", OperationsView.Farming);
        PlannerUi.SameLineIfFits("", 200f * ImGuiHelpers.GlobalScale);
        if (this.returnTimeline && this.attentionFilter == OperationsAttentionFilter.ReturningSoon)
            ImGui.TextColored(PlannerUi.Muted, "Earliest return first");
        else
            DrawOperationsSortCombo();

        var now = DateTimeOffset.UtcNow;
        // Capture once so a dropdown change takes effect together across the next render.
        var returnWindowHours = this.configuration.OperationsReturnWindowHours;
        var returnWindow = TimeSpan.FromHours(returnWindowHours);
        var all = CreateProjections(currentSnapshot, now);
        var requiredMode = this.configuration.OperationsView switch
        {
            OperationsView.Leveling => FleetMode.Leveling,
            OperationsView.Farming => FleetMode.Farming,
            _ => (FleetMode?)null,
        };
        var matched = all.Where(fc => MatchesSearch(fc.State))
            .Where(fc => FleetPresentationFiltering.Includes(fc, requiredMode)).ToArray();
        var fuel = matched.ToDictionary(fc => fc.State.FcIdKey, fc => GetFuelPresentation(fc, now));
        DrawAttentionCounters(OperationsAttentionSummary.Create(matched, fuel, now, returnWindow), returnWindowHours);
        var filtered = matched.Where(fc => OperationsAttentionSummary.MatchesFleet(
            fc, fuel[fc.State.FcIdKey], this.attentionFilter, now, returnWindow)).ToArray();
        PlannerUi.WrappedText($"{filtered.Length} fleets shown of {all.Count} visible", PlannerUi.Muted);
        if (filtered.Length == 0)
        {
            PlannerUi.WrappedText("No fleets match these filters.");
            if (ImGui.Button("Clear filters"))
            {
                this.attentionFilter = OperationsAttentionFilter.None;
                this.fcSearch = string.Empty;
                this.configuration.OperationsView = OperationsView.AllFleets;
                this.saveConfiguration();
            }
            return;
        }
        if (this.attentionFilter == OperationsAttentionFilter.ReturningSoon)
        {
            var label = this.returnTimeline ? "Show fleet rows" : "Show return timeline";
            PlannerUi.SameLineIfFits(label);
            if (ImGui.SmallButton(label)) this.returnTimeline = !this.returnTimeline;
        }

        var timeline = this.attentionFilter == OperationsAttentionFilter.ReturningSoon && this.returnTimeline;
        // Keep the search and counters available while scrolling. Let the whole page
        // scroll instead when notices or a large UI scale leave too little room.
        var separateList = ImGui.GetContentRegionAvail().Y - ImGui.GetScrollY() >= 5 * ImGui.GetFrameHeightWithSpacing();
        if (!separateList || ImGui.BeginChild(timeline ? "return-timeline" : "operation-fleets", new Vector2(-1, -1), false))
        {
            if (timeline) DrawReturnTimeline(filtered, now, returnWindow);
            else DrawOperationsFleetList(filtered, fuel, now, returnWindow);
        }
        if (separateList) ImGui.EndChild();
    }

    private void DrawOperationsFleetList(IReadOnlyList<FcOperationalProjection> filtered,
        IReadOnlyDictionary<string, FleetFuelPresentation> fuel, DateTimeOffset now, TimeSpan returnWindow)
    {
        var fleets = this.configuration.OperationsSort switch
        {
            OperationsSort.FarmReadyEta => FleetPresentationOrdering.FarmReadyEta(filtered, IsFavorite),
            OperationsSort.FcName => FleetPresentationOrdering.ByName(filtered, IsFavorite),
            _ => FleetPresentationOrdering.ActionsFirst(filtered, IsFavorite),
        };
        var headers = fleets.ToDictionary(fc => fc.State.FcIdKey,
            fc => OperationsFcHeaderPresentation.Create(fc, false, now));
        var layout = CalculateCompactOperationsHeaderLayout(headers.Values, fuel.Values,
            ImGui.GetContentRegionAvail().X - FavoriteControlWidth);
        DrawCompactFcHeaderLegend(layout, ["FC tag", "World", "Role", "Ranks", "Returns · local time", "Fuel"]);
        foreach (var fc in fleets)
            DrawOperationsFleetGroup(fc, fuel[fc.State.FcIdKey], now, returnWindow, headers[fc.State.FcIdKey], layout);
    }

    private static void DrawReturnTimeline(IReadOnlyList<FcOperationalProjection> fleets,
        DateTimeOffset now, TimeSpan returnWindow)
    {
        if (!ImGui.BeginTable("arrivals", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp |
                ImGuiTableFlags.NoSavedSettings)) return;
        ImGui.TableSetupColumn("Local return", ImGuiTableColumnFlags.WidthStretch, 1.1f);
        ImGui.TableSetupColumn("In", ImGuiTableColumnFlags.WidthStretch, .8f);
        ImGui.TableSetupColumn("FC · World", ImGuiTableColumnFlags.WidthStretch, 1.25f);
        ImGui.TableSetupColumn("Submarine", ImGuiTableColumnFlags.WidthStretch, 1.45f);
        ImGui.TableHeadersRow();
        foreach (var arrival in OperationsReturn.Timeline(fleets, now, returnWindow))
        {
            var at = arrival.ReturnAtUtc!.Value;
            var sub = arrival.Submarine;
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            PlannerUi.WrappedText($"{at.LocalDateTime:ddd HH:mm}", PlannerUi.Cyan);
            if (ImGui.IsItemHovered()) PlannerUi.Tooltip($"{at.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}");
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(CurrentVoyageProgressFormatter.FormatCountdown(at - now));
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(arrival.Fleet.DisplayName);
            ImGui.TableNextColumn();
            PlannerUi.WrappedText($"{sub.Name} · {sub.EffectiveRole}" +
                (sub.State == OperationalState.Syncing ? " · Syncing" : ""));
        }
        ImGui.EndTable();
    }

    private void DrawAttentionCounters(OperationsAttentionSummary counts, int returnWindowHours)
    {
        ImGui.Spacing();
        var items = new[]
        {
            (OperationsAttentionFilter.Collect, "Ready to collect: ", counts.Collect, "subs"),
            (OperationsAttentionFilter.ReturningSoon, $"Returning within {returnWindowHours}h: ", counts.ReturningSoon, "subs"),
            (OperationsAttentionFilter.LowFuel, "Low fuel: ", counts.LowFuel, "FCs"),
            (OperationsAttentionFilter.NeedsSetup, "Needs setup: ", counts.NeedsSetup, "FCs"),
        };
        var style = ImGui.GetStyle();
        var comboWidth = ImGui.CalcTextSize("24h").X + style.FramePadding.X * 2 + ImGui.GetFrameHeight();
        var first = true;
        foreach (var (filter, prefix, count, unit) in items)
        {
            var label = $"{prefix}{count} {unit}";
            var hasReturnWindow = filter == OperationsAttentionFilter.ReturningSoon;
            if (!first) PlannerUi.SameLineIfFits(label, hasReturnWindow ? style.ItemSpacing.X + comboWidth : 0);
            var availableWidth = ImGui.GetContentRegionAvail().X;
            ImGui.BeginGroup();
            if (PlannerUi.SegmentedButton($"attention-{filter}", label, this.attentionFilter == filter, count.ToString(), prefix.Length))
                this.attentionFilter = this.attentionFilter == filter ? OperationsAttentionFilter.None : filter;
            if (hasReturnWindow)
            {
                PlannerUi.Tooltip($"Filter fleets returning in the next {returnWindowHours} hours, then choose the return timeline for individual arrivals.");
                var counterWidth = ImGui.CalcTextSize(label).X + style.FramePadding.X * 2;
                if (counterWidth + style.ItemSpacing.X + comboWidth <= availableWidth) ImGui.SameLine();
                DrawReturnWindowCombo(returnWindowHours, comboWidth);
            }
            ImGui.EndGroup();
            first = false;
        }
        if (this.attentionFilter != OperationsAttentionFilter.None)
        {
            PlannerUi.SameLineIfFits("Clear attention filter");
            if (ImGui.SmallButton("Clear attention filter")) this.attentionFilter = OperationsAttentionFilter.None;
        }
        ImGui.Spacing();
    }

    private void DrawReturnWindowCombo(int returnWindowHours, float width)
    {
        ImGui.SetNextItemWidth(Math.Max(1f, Math.Min(width, ImGui.GetContentRegionAvail().X)));
        var open = ImGui.BeginCombo("##operations-return-window", $"{returnWindowHours}h");
        PlannerUi.Tooltip("Choose the return window. Saved automatically.");
        if (!open) return;
        foreach (var hours in OperationsReturnWindowPreferences.SupportedHours)
        {
            var selected = hours == returnWindowHours;
            if (ImGui.Selectable($"{hours}h", selected) && !selected)
            {
                this.configuration.OperationsReturnWindowHours = hours;
                this.saveConfiguration();
            }
            if (selected) ImGui.SetItemDefaultFocus();
        }
        ImGui.EndCombo();
    }

    private void DrawOperationsFleetGroup(FcOperationalProjection fc, FleetFuelPresentation fuel, DateTimeOffset now,
        TimeSpan returnWindow, OperationsFcHeaderPresentation presentation, CompactFcHeaderLayout layout)
    {
        ImGui.Spacing();
        DrawFavoriteControl(fc.State.FcIdKey);
        var open = DrawCompactOperationsHeader(fc, presentation, fuel, layout, now, returnWindow);
        if (!open) return;
        DrawFcShortcuts(fc.State.FcIdKey);
        if (fc.Notice is { } notice)
            PlannerUi.WrappedText(notice.Detail, PlannerUi.Amber);
        PlannerUi.WrappedText(OperationsCompletionPresentation.Create(fc).Label, PlannerUi.Muted);
        DrawFuelRunway(fc, fuel, now);
        ImGui.Spacing();
        var narrow = ImGui.GetContentRegionAvail().X < 680f * ImGuiHelpers.GlobalScale;
        if (BeginOperationsTable($"operations-legend-{fc.State.FcIdKey}", narrow))
        {
            ImGui.TableHeadersRow();
            ImGui.EndTable();
        }
        foreach (var submarine in fc.Submarines)
            DrawOperationsEntry(fc, submarine, fuel, now, returnWindow, narrow);
    }

    private static CompactFcHeaderLayout CalculateCompactOperationsHeaderLayout(
        IEnumerable<OperationsFcHeaderPresentation> presentations, IEnumerable<FleetFuelPresentation> fuels,
        float availableWidth)
    {
        var values = presentations.ToArray();
        return CalculateCompactFcHeaderLayout(
            [
                MeasureHeaderColumn(values.Select(value => value.FreeCompany), "FC tag", 70f, 135f),
                MeasureHeaderColumn(values.Select(value => value.World), "World", 90f, 150f),
                MeasureHeaderColumn(values.Select(value => value.Mode), "Role", 85f, 145f),
                MeasureHeaderColumn(values.Select(value => value.Ranks), "Ranks", 110f, 160f),
                ImGui.CalcTextSize("00:00+1").X * 4 + 30f * ImGuiHelpers.GlobalScale,
                MeasureHeaderColumn(fuels.Select(fuel => CompactFuelLabel(fuel, true)), "Fuel", 155f, 210f),
            ],
            [0.5f, 0.8f, 0.6f, 0.5f, 1.5f, 1f], 4, availableWidth);
    }

    private bool DrawCompactOperationsHeader(FcOperationalProjection fc, OperationsFcHeaderPresentation presentation,
        FleetFuelPresentation fuel, CompactFcHeaderLayout layout, DateTimeOffset now, TimeSpan returnWindow)
    {
        var origin = ImGui.GetCursorScreenPos();
        PlannerUi.DrawProgressBackground(origin, new Vector2(ImGui.GetContentRegionAvail().X, layout.HeaderHeight),
            null, PlannerUi.Cyan, PlannerUi.PanelBackground, 5f * ImGuiHelpers.GlobalScale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X,
            (layout.HeaderHeight - ImGui.GetTextLineHeight()) / 2));
        ImGui.PushStyleColor(ImGuiCol.Header, Vector4.Zero);
        var open = ImGui.CollapsingHeader($"###operations-fc-{fc.State.FcIdKey}");
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
        if (!ImGui.IsItemVisible()) return open;
        var normal = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
        DrawCompactFcHeaderCell(origin, layout, 0, presentation.FreeCompany, normal);
        DrawCompactFcHeaderCell(origin, layout, 1, presentation.World, normal);
        DrawCompactFcHeaderCell(origin, layout, 2, presentation.Mode, normal);
        DrawCompactFcHeaderCell(origin, layout, 3, presentation.Ranks, normal);
        var slots = OperationsReturn.ForHeader(fc);
        DrawSubmarineReturns(origin, layout, slots, now, returnWindow);
        DrawCompactFcHeaderCell(origin, layout, 5, CompactFuelLabel(fuel, true), FuelStatusColor(fuel));
        if (ImGui.IsItemHovered())
        {
            var details = slots.Select(slot =>
            {
                var sub = slot.Submarine;
                var when = slot.ReturnAtUtc is { } at ? $" · {at.ToLocalTime():ddd d MMM HH:mm zzz}" : "";
                return $"{sub.Name} · R{sub.Rank} · {sub.EffectiveRole} · {sub.StateLabel}{when}";
            });
            PlannerUi.Tooltip($"{presentation.FreeCompany} · {presentation.World}\n{presentation.Mode}" +
                (presentation.Notice is { } notice ? "\n" + notice.Detail : "") +
                (fuel.HasFarming ? "\n" + CompactFuelLabel(fuel) : "") +
                "\n\n" + string.Join("\n", details));
        }
        return open;
    }

    private static void DrawSubmarineReturns(Vector2 origin, CompactFcHeaderLayout layout, OperationsReturn[] slots,
        DateTimeOffset now, TimeSpan returnWindow)
    {
        var column = layout.Columns[4];
        if (slots.Length == 0)
        {
            DrawCompactFcHeaderCell(origin, layout, 4, "—", PlannerUi.Muted);
            return;
        }

        var scale = ImGuiHelpers.GlobalScale;
        var lineHeight = ImGui.GetTextLineHeight();
        var gap = 3f * scale;
        var width = (column.Width - gap * (slots.Length + 1)) / slots.Length;
        var labels = slots.Select(s => s.Label(now, TimeZoneInfo.Local)).ToArray();
        // Never clip a day suffix off a clock time. The tooltip still lists every voyage.
        if (labels.Any(label => ImGui.CalcTextSize(label).X + gap > width))
        {
            var ready = slots.Count(s => s.Submarine.State == OperationalState.ReadyToCollect);
            var idle = slots.Count(s => s.Submarine.State == OperationalState.Idle &&
                s.Submarine.EffectiveRole != EffectiveSubmarineRole.Paused);
            var upcoming = slots.Where(s => s.IsUpcoming(now)).OrderBy(s => s.ReturnAtUtc).ToArray();
            var parts = new List<string>();
            if (ready > 0) parts.Add($"{ready} ready");
            if (idle > 0) parts.Add($"{idle} idle");
            if (upcoming.Length > 0)
                parts.Add(upcoming[0].Label(now, TimeZoneInfo.Local) + (upcoming.Length > 1 ? $" +{upcoming.Length - 1} more" : ""));
            var summary = parts.Count > 0 ? string.Join(" · ", parts) : "No known return";
            if (upcoming.Length > 0 && ImGui.CalcTextSize(summary).X + 8f * scale > column.Width)
            {
                parts[^1] = $"{upcoming.Length} away";
                summary = string.Join(" · ", parts);
            }
            DrawCompactFcHeaderCell(origin, layout, 4, summary, ready > 0 ? PlannerUi.Amber : PlannerUi.Muted);
            return;
        }

        var lineStride = lineHeight + 2f * scale;
        var top = origin.Y + (layout.HeaderHeight - lineHeight - (layout.LineCount - 1) * lineStride) / 2 +
            column.Line * lineStride;
        var draw = ImGui.GetWindowDrawList();
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var color = slot.Submarine.State == OperationalState.ReadyToCollect ? PlannerUi.Amber :
                slot.IsWithin(now, returnWindow) ? PlannerUi.Cyan :
                slot.Submarine.State == OperationalState.Idle && slot.Submarine.EffectiveRole != EffectiveSubmarineRole.Paused
                    ? PlannerUi.Teal : PlannerUi.Muted;
            var x = origin.X + column.Offset + gap + i * (width + gap);
            draw.AddRectFilled(new(x, top - scale), new(x + width, top + lineHeight + scale),
                ImGui.ColorConvertFloat4ToU32(PlannerTheme.WithAlpha(color, .12f)), 3f * scale);
            var textWidth = ImGui.CalcTextSize(labels[i]).X;
            draw.AddText(new(x + (width - textWidth) / 2, top), ImGui.ColorConvertFloat4ToU32(color), labels[i]);
            if (slot.IsUpcoming(now) && slot.Submarine.CurrentVoyageFraction is > 0f and var fraction)
                draw.AddRectFilled(new(x, top + lineHeight), new(x + width * fraction, top + lineHeight + scale),
                    ImGui.ColorConvertFloat4ToU32(color));
        }
    }

    private static bool BeginOperationsTable(string id, bool narrow)
    {
        if (!ImGui.BeginTable(id, narrow ? 3 : 5, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings))
            return false;
        ImGui.TableSetupColumn("Submarine", ImGuiTableColumnFlags.WidthStretch, narrow ? 1.5f : 1.25f);
        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch, .9f);
        ImGui.TableSetupColumn("Return time", ImGuiTableColumnFlags.WidthStretch, 1.1f);
        if (!narrow)
        {
            ImGui.TableSetupColumn("Route", ImGuiTableColumnFlags.WidthStretch, 1.7f);
            ImGui.TableSetupColumn("Next action", ImGuiTableColumnFlags.WidthStretch, 1.65f);
        }
        return true;
    }

    private void DrawOperationsEntry(FcOperationalProjection fc, SubmarineOperationalProjection submarine,
        FleetFuelPresentation fuel, DateTimeOffset now, TimeSpan returnWindow, bool narrow)
    {
        var tracked = fc.State.Submarines.First(sub => sub.SubmarineId == submarine.SubmarineId);
        var plan = fuel.Routes.FirstOrDefault(route => route.SubmarineId == submarine.SubmarineId);
        var row = CompactSubmarinePresentation.Create(submarine, tracked, plan);
        var key = $"operations:{fc.State.FcIdKey}:{submarine.SubmarineId}";
        var expanded = this.expandedSubmarines.Contains(key);
        var highlighted = OperationsAttentionSummary.MatchesSubmarine(submarine, fc.State, this.attentionFilter, now, returnWindow) ||
            (this.attentionFilter == OperationsAttentionFilter.LowFuel && submarine.EffectiveRole == EffectiveSubmarineRole.Farming && fuel.LowFuel) ||
            (this.attentionFilter == OperationsAttentionFilter.NeedsSetup && submarine.EffectiveRole == EffectiveSubmarineRole.Farming &&
                (plan?.IsUsable != true || !fuel.Stock.IsAvailable));
        if (BeginOperationsTable(key, narrow))
        {
            ImGui.TableNextRow();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, ImGui.ColorConvertFloat4ToU32(
                highlighted ? PlannerTheme.Selected : PlannerUi.PanelBackground with { W = .5f }));
            ImGui.TableNextColumn();
            var start = ImGui.GetCursorScreenPos();
            var lineHeight = ImGui.GetTextLineHeight();
            var nameOffset = lineHeight + ImGui.GetStyle().ItemInnerSpacing.X;
            var available = Math.Max(1f, ImGui.GetContentRegionAvail().X);
            var nameWidth = Math.Max(1f, available - nameOffset);
            var nameHeight = Math.Max(lineHeight, ImGui.CalcTextSize(submarine.Name, false, nameWidth).Y);
            if (ImGui.Selectable($"##expand-{key}", false, ImGuiSelectableFlags.SpanAllColumns, new Vector2(0, nameHeight)))
            {
                if (!this.expandedSubmarines.Add(key)) this.expandedSubmarines.Remove(key);
                expanded = !expanded;
            }
            PlannerUi.Tooltip(expanded ? "Hide submarine details" : "Show submarine details");
            var after = ImGui.GetCursorScreenPos();
            PlannerUi.DrawDisclosureArrow(start, lineHeight, expanded);
            ImGui.SetCursorScreenPos(start + new Vector2(nameOffset, 0f));
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + nameWidth);
            ImGui.TextUnformatted(submarine.Name);
            ImGui.PopTextWrapPos();
            ImGui.SetCursorScreenPos(after);
            ImGui.TableNextColumn(); PlannerUi.WrappedText(row.Status);
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(submarine.State == OperationalState.Idle ? "—" :
                tracked.ReturnAtUtc > now ? $"In {FormatDuration(tracked.ReturnAtUtc - now)}" :
                submarine.State == OperationalState.ReadyToCollect ? "Ready" : "Awaiting tracker");
            if (tracked.ReturnAtUtc != DateTimeOffset.MinValue) PlannerUi.Tooltip($"Return: {tracked.ReturnAtUtc.LocalDateTime:g}");
            if (!narrow)
            {
                ImGui.TableNextColumn(); DrawOperationsRoutes(row);
                ImGui.TableNextColumn(); DrawOperationsAction(row);
            }
            ImGui.EndTable();
        }
        if (narrow)
        {
            DrawOperationsRoutes(row);
            DrawOperationsAction(row);
        }
        if (expanded)
        {
            ImGui.Indent(8f * ImGuiHelpers.GlobalScale);
            PlannerUi.WrappedText($"Rank {submarine.Rank} · Build {submarine.CurrentBuild.Code} · Purpose {submarine.RoutePurpose}");
            PlannerUi.WrappedText($"Expected EXP: {(submarine.ExpectedExp is { } exp ? exp.ToString("N0") : "Unavailable")}");
            var target = submarine.IsTargetComplete ? "Target reached" : submarine.TargetEtaAtUtc is { } eta
                ? eta.LocalDateTime.ToString("g") : "Unavailable";
            PlannerUi.WrappedText($"Target R{submarine.EffectiveTargetRank}: {target}");
            var result = fc.Result?.PerSubResults.FirstOrDefault(sub => sub.SubmarineId == submarine.SubmarineId);
            if (result is { IncludedInLevelingTarget: true, EtaForecast: { } range })
                PlannerUi.WrappedText($"Likely range: {range.P10AtUtc.LocalDateTime:g} – {range.P90AtUtc.LocalDateTime:g}", PlannerUi.Muted);
            foreach (var reason in new[] { submarine.CurrentBuild.UnavailableReason, row.Reason, result?.IncompleteReason }
                .Where(reason => !string.IsNullOrWhiteSpace(reason)).Distinct())
                PlannerUi.WrappedText(reason!, PlannerUi.Amber);
            if (submarine.AlternativeRoutes.Count > 1)
                PlannerUi.WrappedText("Conditional recommendation: the next route depends on sector discovery outcomes.", PlannerUi.Muted);
            ImGui.Unindent(8f * ImGuiHelpers.GlobalScale);
        }
        ImGui.Spacing();
    }

    private void DrawOperationsRoutes(CompactSubmarinePresentation row)
    {
        PlannerUi.WrappedText($"Current: {(row.CurrentRoute.Count > 0 ? FormatCompactRoute(row.CurrentRoute) : "—")}");
        if (row.NextRoute.Count > 0)
            PlannerUi.WrappedText($"{row.NextRouteLabel}: {FormatCompactRoute(row.NextRoute)}", PlannerUi.Muted);
    }

    private static void DrawOperationsAction(CompactSubmarinePresentation row)
    {
        PlannerUi.WrappedText(row.ActionLabel);
        PlannerUi.Tooltip(RecommendedActionFormatter.Format(row.Action) +
            (row.Reason is null ? "" : "\n" + row.Reason) + "\nPlanning guidance; perform workshop actions in game.");
    }

    private void DrawOperationsViewButton(string label, OperationsView view)
    {
        if (PlannerUi.SegmentedButton($"operations-view-{view}", label, this.configuration.OperationsView == view))
        {
            this.configuration.OperationsView = view;
            this.saveConfiguration();
        }
    }

    private void DrawOperationsSortCombo()
    {
        string[] labels = ["Next return · actions first", "Farm-ready ETA", "FC name"];
        ImGui.SetNextItemWidth(Math.Min(200f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        var value = this.configuration.OperationsSort;
        if (DrawEnumCombo("##operations-sort", labels, ref value, 200f))
        {
            this.configuration.OperationsSort = value;
            this.saveConfiguration();
        }
    }
}
