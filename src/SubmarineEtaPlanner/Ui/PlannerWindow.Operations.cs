using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private OperationsAttentionFilter attentionFilter;
    private enum OperationsLayout { Fleets, Agenda, Shopping }
    private OperationsLayout operationsLayout;
    private bool ShowLocalReturn => this.configuration.OperationsTimeMode == OperationsTimeMode.LocalReturn;
    private string ReturnColumnTitle => ShowLocalReturn ? "Local return" : "Time left";

    private void DrawOperationsPage()
    {
        var currentSnapshot = EnsureFleetSnapshot();
        if (currentSnapshot is null) return;
        DrawFleetNotices(currentSnapshot);
        if (DrawNoVisibleFreeCompanies(currentSnapshot)) return;
        if (PlannerUi.SegmentedButton("ops-fleets", "Fleet rows", this.operationsLayout == OperationsLayout.Fleets))
            this.operationsLayout = OperationsLayout.Fleets;
        PlannerUi.SameLineIfFits("Agenda");
        if (PlannerUi.SegmentedButton("ops-agenda", "Agenda", this.operationsLayout == OperationsLayout.Agenda))
            this.operationsLayout = OperationsLayout.Agenda;
        PlannerUi.Tooltip("See ready and upcoming returns across matching fleets. Expand a submarine to see routes.");
        PlannerUi.SameLineIfFits("Shopping list");
        if (PlannerUi.SegmentedButton("ops-shopping", "Shopping list", this.operationsLayout == OperationsLayout.Shopping))
            this.operationsLayout = OperationsLayout.Shopping;
        PlannerUi.Tooltip("Plan tank purchases across matching farming fleets.");

        DrawSearch("Search FC, world, or submarine…");
        PlannerUi.SameLineIfFits("All fleets");
        DrawOperationsViewButton("All fleets", OperationsView.AllFleets);
        PlannerUi.SameLineIfFits("Leveling");
        DrawOperationsViewButton("Leveling", OperationsView.Leveling);
        PlannerUi.SameLineIfFits("Farming");
        DrawOperationsViewButton("Farming", OperationsView.Farming);
        if (this.operationsLayout == OperationsLayout.Fleets)
        {
            PlannerUi.SameLineIfFits("", 200f * ImGuiHelpers.GlobalScale);
            DrawOperationsSortCombo();
        }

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
        // Attention buttons narrow fleet rows only. A return must stay in the agenda as it becomes due.
        var filtered = matched;
        if (this.operationsLayout == OperationsLayout.Fleets)
        {
            DrawAttentionCounters(OperationsAttentionSummary.Create(matched, fuel, now, returnWindow), returnWindowHours);
            filtered = matched.Where(fc => OperationsAttentionSummary.MatchesFleet(
                fc, fuel[fc.State.FcIdKey], this.attentionFilter, now, returnWindow)).ToArray();
        }
        if (this.operationsLayout != OperationsLayout.Shopping)
        {
            ImGui.AlignTextToFramePadding();
            if (this.operationsLayout == OperationsLayout.Agenda)
            {
                ImGui.TextColored(PlannerUi.Muted, "Returning within");
                PlannerUi.SameLineIfFits("", ReturnWindowComboWidth);
                DrawReturnWindowCombo(returnWindowHours, ReturnWindowComboWidth);
            }
            else ImGui.TextColored(PlannerUi.Muted, $"{filtered.Length} of {all.Count} fleets");
            DrawOperationsTimeToggle();
            PlannerUi.SameLineIfFits("Compact rows", ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X);
            DrawCompactRowsToggle(previewingReset: false);
            PlannerUi.Tooltip("Use less space between Operations rows. Saved automatically.");
        }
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
        // Keep the search and counters available while scrolling. Let the whole page
        // scroll instead when notices or a large UI scale leave too little room.
        var separateList = ImGui.GetContentRegionAvail().Y - ImGui.GetScrollY() >= 5 * ImGui.GetFrameHeightWithSpacing();
        if (!separateList || ImGui.BeginChild($"operation-list-{this.operationsLayout}", new Vector2(-1, -1), false))
        {
            if (this.operationsLayout == OperationsLayout.Shopping) DrawFuelShoppingList(filtered, fuel, now);
            else
            {
                using var rowSpacing = PlannerTheme.OperationsRows(this.configuration.Settings.CompactOperationsRows);
                if (this.operationsLayout == OperationsLayout.Agenda) DrawReturnAgenda(filtered, fuel, now, returnWindow);
                else DrawOperationsFleetList(filtered, fuel, now, returnWindow);
            }
        }
        if (separateList) ImGui.EndChild();
    }

    private void DrawOperationsTimeToggle()
    {
        var style = ImGui.GetStyle();
        PlannerUi.SameLineIfFits("Time left", ImGui.CalcTextSize("Local return").X +
            style.FramePadding.X * 2 + style.ItemInnerSpacing.X);
        ImGui.BeginGroup();
        var local = ShowLocalReturn;
        var clickedTimeLeft = PlannerUi.SegmentedButton("ops-time-left", "Time left", !local);
        PlannerUi.Tooltip("Remaining hours and minutes, including trips over 24 hours. Saved automatically.");
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        var clickedLocal = PlannerUi.SegmentedButton("ops-local-return", "Local return", local);
        PlannerUi.Tooltip("Return day and time in your local time zone. Saved automatically.");
        ImGui.EndGroup();
        if ((clickedTimeLeft && local) || (clickedLocal && !local))
        {
            this.configuration.OperationsTimeMode = clickedLocal ? OperationsTimeMode.LocalReturn : OperationsTimeMode.TimeLeft;
            this.saveConfiguration();
        }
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
        DrawCompactFcHeaderLegend(layout, ["FC tag", "World", "Role", "Ranks", ReturnColumnTitle, "Fuel"]);
        foreach (var fc in fleets)
            DrawOperationsFleetGroup(fc, fuel[fc.State.FcIdKey], now, returnWindow, headers[fc.State.FcIdKey], layout);
    }

    private void DrawReturnAgenda(IReadOnlyList<FcOperationalProjection> fleets,
        IReadOnlyDictionary<string, FleetFuelPresentation> fuel, DateTimeOffset now, TimeSpan returnWindow)
    {
        var (ready, upcoming) = OperationsReturn.Agenda(fleets, now, returnWindow);
        DrawGroup("Ready now", ready, PlannerUi.Amber, "No returns to collect or check.");
        ImGui.Spacing();
        DrawGroup($"Next {returnWindow.TotalHours:0}h", upcoming, PlannerUi.Cyan, "No upcoming returns in this window.");

        void DrawGroup(string heading, OperationsReturn[] arrivals, Vector4 color, string empty)
        {
            using (this.typography.Heading()) PlannerUi.WrappedText($"{heading} · {arrivals.Length}", color);
            ImGui.Separator();
            if (arrivals.Length == 0)
            {
                PlannerUi.WrappedText(empty, PlannerUi.Muted);
                return;
            }

            var times = arrivals.Select(row => row.AgendaTimeLabel(this.configuration.OperationsTimeMode,
                now, TimeZoneInfo.Local)).ToArray();
            var lineHeight = ImGui.GetTextLineHeight();
            var indent = lineHeight + ImGui.GetStyle().ItemInnerSpacing.X;
            var gap = ImGui.GetStyle().ItemSpacing.X;
            var layout = AgendaRowLayout.Measure(ImGui.GetContentRegionAvail().X - indent,
                times.Max(time => ImGui.CalcTextSize(time).X), gap, ImGuiHelpers.GlobalScale);
            for (var index = 0; index < arrivals.Length; index++)
            {
                var arrival = arrivals[index];
                var sub = arrival.Submarine;
                var key = $"agenda:{arrival.Fleet.FcIdKey}:{sub.SubmarineId}";
                var identity = $"{arrival.Fleet.DisplayName} · {sub.Name} · {sub.AssignmentLabel}" +
                    (sub.State == OperationalState.Syncing ? " · Syncing" : "");
                var timeHeight = ImGui.CalcTextSize(times[index], false, layout.TimeWidth).Y;
                var nameHeight = ImGui.CalcTextSize(identity, false, layout.IdentityWidth).Y;
                var height = layout.Stacked ? timeHeight + nameHeight : Math.Max(timeHeight, nameHeight);
                var start = ImGui.GetCursorScreenPos();
                if (ImGui.Selectable($"##{key}", false, ImGuiSelectableFlags.None, new Vector2(0, height)))
                {
                    if (!this.expandedSubmarines.Add(key)) this.expandedSubmarines.Remove(key);
                }
                var expanded = this.expandedSubmarines.Contains(key);
                if (ImGui.IsItemHovered())
                    PlannerUi.Tooltip($"{arrival.ReturnAtUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}\n" +
                        (expanded ? "Hide routes" : "Show current and next routes"));

                var after = ImGui.GetCursorScreenPos();
                PlannerUi.DrawDisclosureArrow(start, lineHeight, expanded);
                ImGui.SetCursorScreenPos(start + new Vector2(indent, 0));
                PlannerUi.WrappedText(times[index], color);
                ImGui.SetCursorScreenPos(start + (layout.Stacked
                    ? new Vector2(indent, timeHeight)
                    : new Vector2(indent + layout.TimeWidth + gap, 0)));
                PlannerUi.WrappedText(identity);
                ImGui.SetCursorScreenPos(after);
                if (!expanded) continue;
                ImGui.Indent(indent);
                DrawOperationsRouteDetails(arrival, fuel[arrival.Fleet.FcIdKey]);
                ImGui.Unindent(indent);
                ImGui.Separator();
            }
        }
    }

    private void DrawOperationsRouteDetails(OperationsReturn arrival, FleetFuelPresentation fuel)
    {
        var sub = arrival.Submarine;
        var tracked = arrival.Fleet.Submarines.First(item => item.SubmarineId == sub.SubmarineId);
        var plan = fuel.Routes.FirstOrDefault(item => item.SubmarineId == sub.SubmarineId);
        var row = CompactSubmarinePresentation.Create(sub, tracked, plan);
        DrawOperationsRoutes(row);
        if (row.NextRoute.Count == 0) PlannerUi.WrappedText("Next route: —", PlannerUi.Muted);
        DrawOperationsAction(row);
        if (!string.IsNullOrWhiteSpace(row.Reason)) PlannerUi.WrappedText(row.Reason, PlannerUi.Amber);
    }

    private static float ReturnWindowComboWidth =>
        ImGui.CalcTextSize("24h").X + ImGui.GetStyle().FramePadding.X * 2 + ImGui.GetFrameHeight();

    private void DrawAttentionCounters(OperationsAttentionSummary counts, int returnWindowHours)
    {
        ImGui.Spacing();
        var items = new[]
        {
            (OperationsAttentionFilter.Collect, counts.CheckWorkshopCount > 0 ? "Collect or check: " : "Ready to collect: ",
                counts.Collect, "subs", FontAwesomeIcon.BoxOpen, PlannerUi.Amber),
            (OperationsAttentionFilter.ReturningSoon, $"Returning within {returnWindowHours}h: ", counts.ReturningSoon, "subs", FontAwesomeIcon.Clock, PlannerUi.Cyan),
            (OperationsAttentionFilter.LowFuel, "Low fuel: ", counts.LowFuel, "FCs", FontAwesomeIcon.GasPump, PlannerUi.Red),
            (OperationsAttentionFilter.CheckStock, "Check stock: ", counts.CheckStock, "FCs", FontAwesomeIcon.ExclamationTriangle, PlannerUi.Amber),
            (OperationsAttentionFilter.NeedsSetup, "Needs setup: ", counts.NeedsSetup, "FCs", FontAwesomeIcon.Wrench, PlannerUi.Teal),
        };
        var style = ImGui.GetStyle();
        var comboWidth = ReturnWindowComboWidth;
        var first = true;
        foreach (var (filter, prefix, count, unit, icon, color) in items)
        {
            var label = $"{prefix}{count} {unit}";
            var hasReturnWindow = filter == OperationsAttentionFilter.ReturningSoon;
            if (!first) PlannerUi.SameLineIfFits(label, PlannerUi.ButtonIconSpace +
                (hasReturnWindow ? style.ItemSpacing.X + comboWidth : 0));
            var availableWidth = ImGui.GetContentRegionAvail().X;
            ImGui.BeginGroup();
            if (PlannerUi.SegmentedButton($"attention-{filter}", label, this.attentionFilter == filter,
                    count.ToString(), prefix.Length, icon, color))
                this.attentionFilter = this.attentionFilter == filter ? OperationsAttentionFilter.None : filter;
            if (filter == OperationsAttentionFilter.Collect && counts.CheckWorkshopCount > 0)
                PlannerUi.Tooltip($"{counts.Collect - counts.CheckWorkshopCount} ready to collect · {counts.CheckWorkshopCount} to check in the workshop because the route is unknown.");
            if (filter == OperationsAttentionFilter.CheckStock)
                PlannerUi.Tooltip("Show fleets whose last tank count predates a departure. Expand a fleet to verify stock.");
            if (hasReturnWindow)
            {
                PlannerUi.Tooltip($"Filter fleets returning in the next {returnWindowHours} hours. Agenda lists individual arrivals.");
                var counterWidth = ImGui.GetItemRectSize().X;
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
        if (fuel.NeedsStockCheck) DrawStockCheck(fc, fuel);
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
                Math.Max(ImGui.CalcTextSize("00h 00m").X * 4,
                    ImGui.CalcTextSize("Tomorrow").X + ImGui.CalcTextSize("00:00").X * 4) + 36f * ImGuiHelpers.GlobalScale,
                MeasureHeaderColumn(fuels.Select(fuel => CompactFuelLabel(fuel, true)), "Fuel", 155f, 210f),
            ],
            [0.5f, 0.8f, 0.6f, 0.5f, 1.5f, 1f], 4, availableWidth);
    }

    private bool DrawCompactOperationsHeader(FcOperationalProjection fc, OperationsFcHeaderPresentation presentation,
        FleetFuelPresentation fuel, CompactFcHeaderLayout layout, DateTimeOffset now, TimeSpan returnWindow)
    {
        var origin = ImGui.GetCursorScreenPos();
        var scale = ImGuiHelpers.GlobalScale;
        var lineHeight = ImGui.GetTextLineHeight();
        var slots = OperationsReturn.ForHeader(fc);
        var (day, labels) = OperationsReturn.HeaderLabels(slots, this.configuration.OperationsTimeMode, now, TimeZoneInfo.Local);
        var dayWidth = day.Length == 0 ? 0f : ImGui.CalcTextSize(day).X + 6f * scale;
        var widest = 0f;
        for (var index = 0; index < labels.Length; index++)
            widest = Math.Max(widest, ImGui.CalcTextSize(labels[index]).X +
                (slots[index].IsWithin(now, returnWindow) ? lineHeight : 0f));
        var grid = ReturnSlotLayout.Measure(slots.Length, layout.Columns[4].Width - dayWidth, widest, scale);
        var height = layout.HeaderHeight + (grid.Rows - 1) * (lineHeight + 6f * scale);
        PlannerUi.DrawProgressBackground(origin, new Vector2(ImGui.GetContentRegionAvail().X, height),
            null, PlannerUi.Cyan, PlannerUi.PanelBackground, 5f * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X,
            (height - lineHeight) / 2));
        ImGui.PushStyleColor(ImGuiCol.Header, Vector4.Zero);
        var open = ImGui.CollapsingHeader($"###operations-fc-{fc.State.FcIdKey}");
        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
        if (!ImGui.IsItemVisible()) return open;
        if (open)
        {
            var draw = ImGui.GetWindowDrawList();
            var end = ImGui.GetItemRectMax();
            draw.AddRectFilled(origin, end, ImGui.GetColorU32(PlannerTheme.WithAlpha(PlannerUi.Teal, .09f)), 5f * scale);
            draw.AddRectFilled(origin, new(origin.X + 2f * scale, end.Y), ImGui.GetColorU32(PlannerUi.Teal), scale);
        }
        var normal = ImGui.GetStyle().Colors[(int)ImGuiCol.Text];
        var fields = layout.LineCount == 1 && grid.Rows > 1 ? layout with { HeaderHeight = height } : layout;
        DrawCompactFcHeaderCell(origin, fields, 0, presentation.FreeCompany, open ? PlannerUi.Teal : normal);
        DrawCompactFcHeaderCell(origin, fields, 1, presentation.World, normal);
        DrawCompactFcHeaderCell(origin, fields, 2, presentation.Mode, normal);
        DrawCompactFcHeaderCell(origin, fields, 3, presentation.Ranks, normal);
        DrawSubmarineReturns(origin, layout, slots, labels, day, dayWidth, grid, now, returnWindow);
        DrawCompactFcHeaderCell(origin, fields, 5, CompactFuelLabel(fuel, true), FuelStatusColor(fuel));
        if (ImGui.IsItemHovered())
        {
            var details = slots.Select(slot =>
            {
                var sub = slot.Submarine;
                var when = slot.ReturnAtUtc is { } at ? $" · {at.ToLocalTime():ddd d MMM HH:mm zzz}" : "";
                var status = sub.State == OperationalState.Underway && slot.IsUpcoming(now)
                    ? $"Returns in {slot.TimeLeftLabel(now)}" : sub.StateLabel;
                return $"{sub.Name} · R{sub.Rank} · {sub.EffectiveRole} · {status}{when}";
            });
            PlannerUi.Tooltip($"{presentation.FreeCompany} · {presentation.World}\n{presentation.Mode}" +
                (presentation.Notice is { } notice ? "\n" + notice.Detail : "") +
                (fuel.HasFarming ? "\n" + CompactFuelLabel(fuel) : "") +
                "\n\n" + string.Join("\n", details));
        }
        return open;
    }

    private static Vector4 ReturnColor(OperationsReturn slot, DateTimeOffset now, TimeSpan window)
    {
        if (slot.Submarine.IsReturnDue) return PlannerUi.Amber;
        if (slot.IsUpcoming(now)) return slot.IsWithin(now, window) ? PlannerUi.Cyan : PlannerTheme.Underway;
        return slot.Submarine.NeedsImmediateAction
            ? PlannerUi.Teal : PlannerUi.Muted;
    }

    private static void DrawSubmarineReturns(Vector2 origin, CompactFcHeaderLayout layout, OperationsReturn[] slots,
        string[] labels, string day, float dayWidth, ReturnSlotLayout grid, DateTimeOffset now, TimeSpan returnWindow)
    {
        if (slots.Length == 0)
        {
            DrawCompactFcHeaderCell(origin, layout, 4, "—", PlannerUi.Muted);
            return;
        }

        var column = layout.Columns[4];
        var scale = ImGuiHelpers.GlobalScale;
        var lineHeight = ImGui.GetTextLineHeight();
        var lineStride = lineHeight + 2f * scale;
        var top = origin.Y + (layout.HeaderHeight - lineHeight - (layout.LineCount - 1) * lineStride) / 2 +
            column.Line * lineStride;
        var left = origin.X + column.Offset;
        var draw = ImGui.GetWindowDrawList();
        if (day.Length > 0) draw.AddText(new(left + grid.Gap, top), ImGui.GetColorU32(PlannerTheme.Text), day);
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var color = ReturnColor(slot, now, returnWindow);
            var soon = slot.IsWithin(now, returnWindow);
            var x = left + dayWidth + grid.Gap + (i % grid.Columns) * (grid.Width + grid.Gap);
            var y = top + (i / grid.Columns) * (lineHeight + 6f * scale);
            draw.AddRectFilled(new(x, y - scale), new(x + grid.Width, y + lineHeight + scale),
                ImGui.GetColorU32(PlannerTheme.WithAlpha(color, soon ? .20f : .10f)), 3f * scale);
            var textWidth = ImGui.CalcTextSize(labels[i]).X;
            var startX = x + (grid.Width - textWidth - (soon ? lineHeight : 0)) / 2;
            if (soon)
            {
                var center = new Vector2(startX + lineHeight * .42f, y + lineHeight * .5f);
                var radius = lineHeight * .31f;
                var ink = ImGui.GetColorU32(color);
                draw.AddCircle(center, radius, ink, 16, scale);
                draw.AddLine(center, center - new Vector2(0, radius * .7f), ink, scale);
                draw.AddLine(center, center + new Vector2(radius * .52f, 0), ink, scale);
                startX += lineHeight;
            }
            draw.AddText(new(startX, y), ImGui.GetColorU32(color), labels[i]);
            if (slot.IsUpcoming(now) && slot.Submarine.CurrentVoyageFraction is > 0f and var fraction)
                draw.AddRectFilled(new(x, y + lineHeight), new(x + grid.Width * fraction, y + lineHeight + scale),
                    ImGui.GetColorU32(PlannerTheme.WithAlpha(color, soon ? 1f : .55f)));
        }
    }

    private bool BeginOperationsTable(string id, bool narrow)
    {
        if (!ImGui.BeginTable(id, narrow ? 3 : 5, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoSavedSettings))
            return false;
        ImGui.TableSetupColumn("Submarine", ImGuiTableColumnFlags.WidthStretch, narrow ? 1.5f : 1.25f);
        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch, .9f);
        ImGui.TableSetupColumn(ReturnColumnTitle, ImGuiTableColumnFlags.WidthStretch, 1.25f);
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
            (this.attentionFilter == OperationsAttentionFilter.CheckStock && submarine.EffectiveRole == EffectiveSubmarineRole.Farming && fuel.NeedsStockCheck) ||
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
            var arrival = OperationsReturn.Create(fc.State, submarine);
            var rowHeight = Math.Max(lineHeight, ImGui.CalcTextSize(submarine.Name, false, nameWidth).Y);
            if (arrival.IsUpcoming(now))
                rowHeight = Math.Max(rowHeight, 2 * lineHeight + ImGui.GetStyle().ItemSpacing.Y);
            if (ImGui.Selectable($"##expand-{key}", false, ImGuiSelectableFlags.SpanAllColumns, new Vector2(0, rowHeight)))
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
            var color = ReturnColor(arrival, now, returnWindow);
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(arrival.IsWithin(now, returnWindow) ? $"{row.Status} · Soon" : row.Status, color);
            ImGui.TableNextColumn();
            ImGui.BeginGroup();
            if (arrival.IsUpcoming(now))
            {
                var left = arrival.TimeLeftLabel(now);
                var local = arrival.LocalReturnLabel(now, TimeZoneInfo.Local);
                PlannerUi.WrappedText(ShowLocalReturn ? local : left, color);
                PlannerUi.WrappedText(ShowLocalReturn ? left : local, PlannerUi.Muted);
            }
            else
            {
                PlannerUi.WrappedText(submarine.State switch
                {
                    OperationalState.Idle => "—",
                    OperationalState.ReadyToCollect => "Ready",
                    OperationalState.ReturnDue => "Due",
                    _ => "Awaiting tracker",
                }, color);
            }
            ImGui.EndGroup();
            if (arrival.ReturnAtUtc is { } at && ImGui.IsItemHovered())
                PlannerUi.Tooltip($"Return: {at.ToLocalTime():ddd d MMM yyyy HH:mm:ss zzz}");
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
            PlannerUi.WrappedText($"Rank {submarine.Rank} · Build {submarine.CurrentBuild.Code} · Assignment {submarine.AssignmentLabel}");
            PlannerUi.WrappedText($"Expected EXP: {submarine.ExpectedExpLabel}");
            var target = submarine.TargetLabel(submarine.TargetEtaAtUtc?.LocalDateTime.ToString("g"));
            PlannerUi.WrappedText($"Target R{submarine.EffectiveTargetRank}: {target}");
            var result = submarine.IsLeveling && !submarine.IsTargetComplete
                ? fc.Result?.PerSubResults.FirstOrDefault(sub => sub.SubmarineId == submarine.SubmarineId) : null;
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
            PlannerUi.WrappedText($"{row.NextRouteLabel}: {FormatCompactRoute(row.NextRoute)}",
                row.Action == RecommendedAction.ChooseFarmingRoute ? PlannerUi.Amber : PlannerUi.Muted);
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
