using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private void DrawReturnAgenda(IReadOnlyList<FcOperationalProjection> fleets,
        IReadOnlyDictionary<string, FleetFuelPresentation> fuel, DateTimeOffset now, TimeSpan returnWindow)
    {
        var (ready, upcoming) = OperationsReturn.Agenda(fleets, now, returnWindow);
        var available = ImGui.GetContentRegionAvail();
        var separateList = available.Y - ImGui.GetScrollY() >= 6 * ImGui.GetFrameHeightWithSpacing();
        var style = ImGui.GetStyle();
        // Keep the header and both sections aligned even when the child needs a scrollbar.
        var width = available.X - (separateList ? style.ScrollbarSize : 0f);
        var grid = AgendaRowLayout.Measure(width, ImGui.GetTextLineHeight(), style.CellPadding.Y, ImGuiHelpers.GlobalScale);
        var columns = new CompactFcHeaderColumn[6];
        for (var field = 0; field < columns.Length; field++)
        {
            var cell = grid.Cell(field);
            columns[field] = new(cell.Offset, cell.Width, cell.Line);
        }
        var layout = new CompactFcHeaderLayout(grid.Height, grid.Lines, columns);
        // ImGui advances the cursor in whole pixels, but a Selectable also claims half
        // of the surrounding spacing. Use the same pixel grid for consecutive hit areas.
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, MathF.Floor(style.ItemSpacing.Y)));
        DrawAgendaLegend(layout, width);
        if (!separateList || ImGui.BeginChild("operation-list-Agenda", new Vector2(-1, -1), false))
        {
            DrawGroup("Ready now", ready, PlannerUi.Amber, "No returns to collect or check.");
            ImGui.Spacing();
            DrawGroup($"Next {returnWindow.TotalHours:0}h", upcoming, PlannerUi.Cyan, "No upcoming returns in this window.");
        }
        if (separateList) ImGui.EndChild();
        ImGui.PopStyleVar();

        void DrawGroup(string heading, OperationsReturn[] arrivals, Vector4 color, string empty)
        {
            using (this.typography.Heading()) PlannerUi.WrappedText($"{heading} · {arrivals.Length}", color);
            ImGui.Separator();
            if (arrivals.Length == 0)
            {
                PlannerUi.WrappedText(empty, PlannerUi.Muted);
                return;
            }

            var shaded = false;
            FcState? previous = null;
            foreach (var arrival in arrivals)
            {
                var changedFleet = previous is not null && !ReferenceEquals(previous, arrival.Fleet);
                if (changedFleet) shaded = !shaded;
                previous = arrival.Fleet;
                var sub = arrival.Submarine;
                var key = $"agenda:{arrival.Fleet.FcIdKey}:{sub.SubmarineId}";
                var start = ImGui.GetCursorScreenPos();
                var expanded = this.expandedSubmarines.Contains(key);
                if (ImGui.Selectable($"##{key}", expanded, ImGuiSelectableFlags.None, new Vector2(0, grid.Height)))
                {
                    expanded = !expanded;
                    if (expanded) this.expandedSubmarines.Add(key);
                    else this.expandedSubmarines.Remove(key);
                }
                if (ImGui.IsItemVisible())
                {
                    var hovered = ImGui.IsItemHovered();
                    var draw = ImGui.GetWindowDrawList();
                    var min = ImGui.GetItemRectMin();
                    var max = ImGui.GetItemRectMax();
                    if (shaded && !expanded && !hovered)
                        draw.AddRectFilled(min, max, ImGui.GetColorU32(PlannerTheme.Panel));
                    if (changedFleet)
                        draw.AddLine(min, new Vector2(max.X, min.Y), ImGui.GetColorU32(PlannerTheme.Border));

                    var lineHeight = ImGui.GetTextLineHeight();
                    PlannerUi.DrawDisclosureArrow(start + new Vector2(0, (grid.Height - lineHeight) / 2), lineHeight, expanded);
                    var (primary, secondary) = arrival.AgendaTimes(this.configuration.OperationsTimeMode, now, TimeZoneInfo.Local);
                    var role = sub.State == OperationalState.Syncing ? $"Syncing · {sub.EffectiveRole}" : sub.AssignmentLabel;
                    DrawCompactFcHeaderCell(start, layout, 0, primary, color);
                    DrawCompactFcHeaderCell(start, layout, 1, secondary, sub.IsReturnDue && ShowLocalReturn ? color : PlannerUi.Muted);
                    DrawCompactFcHeaderCell(start, layout, 2, arrival.Fleet.FreeCompanyTag, PlannerTheme.Text);
                    DrawCompactFcHeaderCell(start, layout, 3, arrival.Fleet.World, PlannerUi.Muted);
                    DrawCompactFcHeaderCell(start, layout, 4, sub.Name, PlannerTheme.Text);
                    DrawCompactFcHeaderCell(start, layout, 5, role, PlannerUi.Muted);
                    if (hovered)
                        PlannerUi.Tooltip($"{arrival.Fleet.DisplayName} · {sub.Name} · {role}\n" +
                            $"{arrival.ReturnAtUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}\n" +
                            (expanded ? "Hide routes" : "Show current and next routes"));
                }

                // Expanded details scroll independently of whether the summary row is visible.
                if (!expanded) continue;
                ImGui.Indent(grid.Gutter);
                DrawOperationsRouteDetails(arrival, fuel[arrival.Fleet.FcIdKey]);
                ImGui.Unindent(grid.Gutter);
                ImGui.Separator();
            }
        }
    }

    private void DrawAgendaLegend(CompactFcHeaderLayout layout, float width)
    {
        if (layout.LineCount == 3) return;
        var origin = ImGui.GetCursorScreenPos();
        var height = ImGui.GetFrameHeight();
        var legend = layout with { HeaderHeight = height, LineCount = 1 };
        ImGui.GetWindowDrawList().AddRectFilled(origin, origin + new Vector2(width, height), ImGui.GetColorU32(PlannerTheme.Input));
        if (layout.LineCount == 1)
        {
            DrawCompactFcHeaderCell(origin, legend, 0, ReturnColumnTitle, PlannerTheme.Text);
            DrawCompactFcHeaderCell(origin, legend, 1, ShowLocalReturn ? "Time left" : "Local return", PlannerUi.Muted);
            DrawCompactFcHeaderCell(origin, legend, 2, "FC", PlannerUi.Muted);
            DrawCompactFcHeaderCell(origin, legend, 3, "World", PlannerUi.Muted);
            DrawCompactFcHeaderCell(origin, legend, 4, "Submarine", PlannerUi.Muted);
            DrawCompactFcHeaderCell(origin, legend, 5, "Role", PlannerUi.Muted);
        }
        else
        {
            DrawCompactFcHeaderCell(origin, legend, 0, "Return", PlannerTheme.Text);
            DrawCompactFcHeaderCell(origin, legend, 2, "FC / World", PlannerUi.Muted);
            DrawCompactFcHeaderCell(origin, legend, 4, "Submarine / Role", PlannerUi.Muted);
        }
        ImGui.Dummy(new Vector2(width, height));
    }
}
