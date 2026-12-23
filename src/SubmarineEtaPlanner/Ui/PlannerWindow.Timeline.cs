using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>Every FC on one clock, to choose when a round is worth it.</summary>
public sealed partial class PlannerWindow
{
    private DateTimeOffset? timelinePinned;
    // Found while drawing the rows and used from the next frame: the line above them needs it first.
    private DateTimeOffset? timelinePointed;

    private readonly record struct TimelineLayout(float Left, float Name, float World, float Start, float End, float Right, DateTimeOffset Now, TimeSpan Span)
    {
        /// <summary>Text stops short of the row's edge, where the focus outline is.</summary>
        internal float TextRight => Right - 9f * Kit.S;
        internal float X(DateTimeOffset at) => Math.Clamp(Start + (float)((at - Now) / Span) * (End - Start), Start, End);
        /// <summary>Null for now, which is as wide as the marker that sits there. The nearest quarter hour is otherwise minutes away.</summary>
        internal DateTimeOffset? At(float x) => x <= Start + 9f * Kit.S ? null
            : ReturnTimeline.Snap(Now + Span * Math.Min((x - Start) / (End - Start), 1), Now);
        /// <summary>The marker for submarines that are ready sits on the first line of the chart, half of it before the axis.</summary>
        internal bool Contains(float x) => x >= Start - 12f * Kit.S && x <= End + 6f * Kit.S;
    }

    private void DrawTimeline(FleetVisit[] visits)
    {
        var s = Kit.S;
        var now = this.fleetNow;
        if (this.timelinePinned <= now) this.timelinePinned = null;
        var chosen = this.timelinePointed > now ? this.timelinePointed : this.timelinePinned;
        this.timelinePointed = null;
        visits = ReturnTimeline.Order(visits);
        DrawTimelineAnswer(ReturnTimeline.At(visits, chosen ?? now), chosen);

        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 8f * s;
        float Widest(Func<FleetVisit, string> text, float minimum, float maximum)
            => Math.Clamp(visits.Max(visit => Kit.W(text(visit))) + 12f * s, minimum * s, maximum * s);
        var name = origin.X + 22f * s;
        var world = name + Widest(visit => visit.Fleet.State.FreeCompanyTag, 46f, 80f);
        var start = world + Widest(visit => visit.Fleet.State.World, 60f, 104f) + 16f * s;
        // The axis covers every FC, not only the ones a search leaves, so looking for one does not rescale it.
        var layout = new TimelineLayout(origin.X, name, world, start, right - Kit.W("Wed 00:00") - 31f * s, right, now, ReturnTimeline.Span(this.fleetVisits, now));
        // A mark too close to "Now" for its label would be a line without a meaning.
        var ticks = ReturnTimeline.Ticks(now, layout.Span, Math.Max(2, (int)((layout.End - layout.Start) / (62f * s))))
            .Where(tick => layout.X(tick.At) - layout.Start > (Kit.W(tick.Label) + Kit.W("Now")) / 2 + 6f * s).ToArray();
        DrawTimelineAxis(layout, ticks, chosen);

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        if (ImGui.BeginChild("fleet-timeline", new Vector2(-1, -1), false, ImGuiWindowFlags.NavFlattened))
        {
            // Rows tighten before they scroll: the point of this view is to compare every FC at once.
            var room = ImGui.GetContentRegionAvail().Y;
            var height = MathF.Floor(Math.Clamp(room / visits.Length, 25f * s, 32f * s));
            foreach (var visit in visits) DrawTimelineRow(visit, layout, ticks, chosen, height);
            var rest = ImGui.GetCursorScreenPos();
            var bottom = ImGui.GetWindowPos().Y + ImGui.GetWindowHeight();
            if (ImGui.GetScrollMaxY() <= 0 && bottom - rest.Y >= 1f)
            {
                DrawTimelineGrid(layout, ticks, chosen, rest.Y, bottom);
                TimelineSurface("timeline-rest", layout, rest.Y, bottom);
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
    }

    /// <summary>The answer first: how many, on how many FCs, and what waiting a little longer adds.</summary>
    private void DrawTimelineAnswer(RoundSummary round, DateTimeOffset? chosen)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 17f * s;
        var side = ImGui.GetFrameHeight();
        var label = Kit.W("Wed 00:00") + 10f * s;
        var stepper = new Vector2(side * 2 + label, side);
        var y = origin.Y + (side - Kit.Line) / 2;
        Kit.Fill(origin, origin + stepper, PlannerTheme.Sidebar, 6);
        Kit.Outline(origin, origin + stepper, PlannerTheme.Border, 6);
        if (Kit.IconButton("timeline-earlier", FontAwesomeIcon.ChevronLeft, round.PreviousAt is { } before ? $"Previous return, {PlannerTime.When(before, this.fleetNow)}"
                : chosen is null ? "This is now" : "Back to now", enabled: chosen is not null))
            this.timelinePinned = round.PreviousAt;
        Kit.TextCenter(origin.X + stepper.X / 2, y, chosen is { } at ? PlannerTime.When(at, this.fleetNow) : "Now", PlannerTheme.Text);
        ImGui.SetCursorScreenPos(origin + new Vector2(side + label, 0));
        if (Kit.IconButton("timeline-later", FontAwesomeIcon.ChevronRight, round.NextAt is { } after ? $"Next return, {PlannerTime.When(after, this.fleetNow)}"
                : "Everyone is back by then", enabled: round.NextAt is not null))
            this.timelinePinned = round.NextAt;

        // What is always shown on the right is placed first, then the sentence gets the room that is left.
        if (this.timelinePinned is not null)
        {
            right -= Kit.W("Back to now");
            ImGui.SetCursorScreenPos(new Vector2(right, origin.Y));
            if (Kit.Link("timeline-now", "Back to now", height: side)) this.timelinePinned = null;
        }
        var x = origin.X + stepper.X + 14f * s;
        x = Kit.Text(x, y, round.Submarines == 0 ? "Nothing is ready." : $"{Kit.Count(round.Submarines, "submarine")} ready on {Kit.Count(round.Companies, "FC")}" +
            (round.Complete == 0 ? "." : round.Complete == round.Companies ? ", everyone back." : $", everyone back on {round.Complete}."), PlannerTheme.Text);
        if (round.NextAt is { } next)
        {
            var more = $"{(round.Submarines == 0 ? Kit.Count(round.NextCount, "submarine") : $"{round.NextCount} more")} by {PlannerTime.When(next, this.fleetNow)}.";
            if (x + 8f * s + Kit.W(more) < right - 12f * s) x = Kit.Text(x + 8f * s, y, more, PlannerTheme.Muted);
        }
        var hint = this.timelinePinned is not null ? "" : chosen is null ? "Point at the chart to look ahead" : "Click to keep this time";
        if (hint.Length > 0 && x + 24f * s + Kit.W(hint) < right) Kit.TextRight(right, y, hint, Kit.Faint);
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(1, side));
    }

    private void DrawTimelineAxis(TimelineLayout layout, IReadOnlyList<TimelineTick> ticks, DateTimeOffset? chosen)
    {
        var s = Kit.S;
        var top = ImGui.GetCursorScreenPos().Y;
        var height = Kit.Line + 12f * s;
        var y = top + (height - Kit.Line) / 2 - s;
        Kit.Text(layout.Name, y, "FC", Kit.Faint);
        Kit.TextRight(layout.TextRight, y, "All back", Kit.Faint);

        // The chosen time covers the marks it lands on instead of overprinting them.
        var pill = chosen is { } at ? PlannerTime.When(at, this.fleetNow) : null;
        var center = chosen is { } time ? layout.X(time) : layout.Start;
        var half = pill is null ? Kit.W("Now") / 2 : Kit.W(pill) / 2 + 8f * s;
        bool Clear(float x, float width) => Math.Abs(x - center) > half + width / 2 + 6f * s;
        if (pill is null || Clear(layout.Start, Kit.W("Now"))) Kit.TextCenter(layout.Start, y, "Now", pill is null ? PlannerTheme.Text : PlannerTheme.Muted);
        foreach (var tick in ticks)
        {
            var x = layout.X(tick.At);
            var width = Kit.W(tick.Label);
            if (Clear(x, width)) Kit.TextCenter(x, y, tick.Label, tick.Midnight ? PlannerTheme.Text : PlannerTheme.Muted);
        }
        if (pill is not null)
        {
            Kit.Fill(new Vector2(center - half, y - 3f * s), new Vector2(center + half, y + Kit.Line + 3f * s), PlannerTheme.Teal, 5);
            Kit.TextCenter(center, y, pill, PlannerTheme.Sidebar);
        }
        TimelineSurface("timeline-axis", layout, top, top + height);
        ImGui.SetCursorScreenPos(new Vector2(layout.Left, top));
        ImGui.Dummy(new Vector2(1, height));
    }

    /// <summary>The chart outside the rows. It takes clicks, which would otherwise drag the window, but never keyboard focus.</summary>
    private void TimelineSurface(string id, TimelineLayout layout, float top, float bottom)
    {
        var min = new Vector2(layout.Start - 12f * Kit.S, top);
        var max = new Vector2(layout.End + 6f * Kit.S, bottom);
        ImGuiP.PushItemFlag(ImGuiItemFlags.NoNav, true);
        Kit.Hit($"##{id}", min, max - min);
        ImGuiP.PopItemFlag();
        if (MouseOnItem()) PointTimeline(layout.At(ImGui.GetMousePos().X), ImGui.IsItemDeactivated());
    }

    // Still true while the button is held and when it is let go elsewhere, unlike a hovered window. A drag keeps the time it ends on.
    private static bool MouseOnItem() => (ImGui.IsItemHovered() || ImGui.IsItemActive() || ImGui.IsItemDeactivated()) && !ImGui.GetCurrentContext().NavDisableMouseHover;

    private void PointTimeline(DateTimeOffset? at, bool released)
    {
        this.timelinePointed = at;
        if (released) this.timelinePinned = at;
    }

    private void DrawTimelineGrid(TimelineLayout layout, IReadOnlyList<TimelineTick> ticks, DateTimeOffset? chosen, float top, float bottom)
    {
        var s = Kit.S;
        Vertical(layout.Start, PlannerTheme.WithAlpha(PlannerTheme.Border, chosen is null ? 1f : .7f), 1f);
        foreach (var tick in ticks) Vertical(layout.X(tick.At), PlannerTheme.WithAlpha(PlannerTheme.Border, tick.Midnight ? .9f : .4f), tick.Midnight ? 1f : .75f);
        // The kept time stays in sight while the pointer tries another one.
        if (this.timelinePinned is { } kept && kept != chosen) Vertical(layout.X(kept), PlannerTheme.WithAlpha(PlannerTheme.Teal, .35f), 1.5f);
        if (chosen is { } at) Vertical(layout.X(at), PlannerTheme.Teal, 1.5f);

        void Vertical(float x, Vector4 color, float width)
            => Kit.Draw.AddLine(new Vector2(MathF.Round(x), top), new Vector2(MathF.Round(x), bottom), Kit.U(color), MathF.Max(1, width * s));
    }

    private void DrawTimelineRow(FleetVisit visit, TimelineLayout layout, IReadOnlyList<TimelineTick> ticks, DateTimeOffset? chosen, float height)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var end = new Vector2(layout.Right, origin.Y + height);
        var key = $"timeline:{visit.Id}";
        var open = this.expandedSubmarines.Contains(key);
        // One target for the whole row, so keyboard and gamepad move from FC to FC. Where a click lands decides what it does.
        var clicked = Kit.Hit($"##{key}", origin, end - origin);
        // Only the drawing is skipped out of sight. Focus needs the target there to scroll to it.
        if (!ImGui.IsItemVisible() && !open)
        {
            ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
            return;
        }
        var hovered = MouseOnItem();
        var released = ImGui.IsItemDeactivated();
        var pointer = ImGui.GetMousePos().X;
        var onChart = hovered && layout.Contains(pointer);
        var surface = open ? PlannerTheme.Input : hovered ? PlannerTheme.Panel : PlannerTheme.Window;
        if (open || hovered) Kit.Fill(origin, end, surface, 6);
        DrawTimelineGrid(layout, ticks, chosen, origin.Y, end.Y);
        Kit.Focus(origin, end);
        var snapped = DrawTimelineMarkers(visit, layout, chosen, origin.Y + height / 2, onChart ? pointer : null, surface);
        if (onChart) PointTimeline(snapped ?? layout.At(pointer), released);
        if (clicked && !onChart && !this.expandedSubmarines.Add(key)) this.expandedSubmarines.Remove(key);

        var state = visit.Fleet.State;
        var at = chosen ?? layout.Now;
        var y = origin.Y + (height - Kit.Line) / 2;
        var ready = ReturnTimeline.ReadyAt(visit, at) > 0;
        Kit.Icon(new Vector2(origin.X + 10f * s, origin.Y + height / 2), open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight,
            open || hovered && !onChart ? PlannerTheme.Text : PlannerTheme.WithAlpha(PlannerTheme.Muted, .35f), .8f);
        Kit.Text(layout.Name, y, Kit.Fit(state.FreeCompanyTag, layout.World - layout.Name - 6f * s), ready ? PlannerTheme.Text : PlannerTheme.Muted);
        Kit.Text(layout.World, y, Kit.Fit(string.IsNullOrWhiteSpace(state.World) ? "–" : state.World, layout.Start - layout.World - 20f * s), ready ? PlannerTheme.Muted : Kit.Faint);
        Kit.TextRight(layout.TextRight, y, visit.LastReturnAtUtc is { } last ? PlannerTime.When(last, this.fleetNow) : visit.ReadyCount > 0 ? "now" : "–",
            ReturnTimeline.CompleteAt(visit, at) ? PlannerTheme.Text : Kit.Faint);
        if (hovered && pointer > layout.End + 6f * s) DrawTimelineLastTooltip(visit);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
        if (open) DrawFleetDetail(visit, layout.Name, layout.Right);
    }

    /// <summary>Returns the time to aim at when the pointer is on a marker: when all of it is back, not the pixel under the pointer.</summary>
    private DateTimeOffset? DrawTimelineMarkers(FleetVisit visit, TimelineLayout layout, DateTimeOffset? chosen, float middle, float? pointer, Vector4 surface)
    {
        var s = Kit.S;
        var draw = Kit.Draw;
        var working = visit.Slots.Where(slot => slot.CanAct).ToArray();
        var underway = visit.Slots.Where(slot => slot.Kind == VisitSlotKind.Underway).ToArray();
        if (working.Length + underway.Length == 0)
        {
            Kit.Text(layout.Start + 16f * s, middle - Kit.Line / 2, "Nothing under way", Kit.Faint);
            return null;
        }
        var positions = underway.Select(slot => layout.X(slot.Return.ReturnAtUtc!.Value)).ToArray();
        // A return in the next minutes would hide behind the submarines that are ready.
        var first = layout.Start + (working.Length > 0 ? 17f * s : 0);
        var markers = ReturnTimeline.Cluster(positions, 14f * s).Select(cluster => (
            Slots: underway[cluster.First..(cluster.First + cluster.Count)],
            X: MathF.Round(Math.Max(first, (positions[cluster.First] + positions[cluster.First + cluster.Count - 1]) / 2)))).ToArray();
        var cursor = chosen is { } time ? layout.X(time) : layout.Start;

        // The bar is the wait between the first submarine and the last. No bar means one trip gets them all.
        var from = working.Length > 0 ? layout.Start : markers[0].X;
        var to = markers.Length > 0 ? markers[^1].X : from;
        if (to > from)
        {
            draw.AddLine(new Vector2(from, middle), new Vector2(to, middle), Kit.U(PlannerTheme.WithAlpha(PlannerTheme.Muted, .4f)), 3f * s);
            if (chosen is not null && cursor > from)
                draw.AddLine(new Vector2(from, middle), new Vector2(Math.Min(cursor, to), middle), Kit.U(PlannerTheme.WithAlpha(PlannerTheme.Teal, .6f)), 3f * s);
        }

        DateTimeOffset? aim = null;
        foreach (var (slots, x) in markers)
        {
            var center = new Vector2(x, middle);
            var radius = (slots.Length > 1 ? 9f : 5f) * s;
            var back = chosen is { } at ? slots.Count(slot => slot.Return.ReturnAtUtc <= at) : 0;
            Dot(center, radius, back == slots.Length ? PlannerTheme.Teal : slots.Length > 1 ? PlannerTheme.Border : PlannerTheme.Muted);
            if (back > 0 && back < slots.Length)
            {
                // Some of them are back: fill the marker as far as the line has come.
                draw.PushClipRect(center - new Vector2(radius), new Vector2(Math.Clamp(cursor, x - radius / 2, x + radius / 2), middle + radius), true);
                draw.AddCircleFilled(center, radius, Kit.U(PlannerTheme.WithAlpha(PlannerTheme.Teal, .55f)), 24);
                draw.PopClipRect();
            }
            if (slots.Length > 1) Kit.TextCenter(x, middle - Kit.Line / 2, slots.Length.ToString(), back == slots.Length ? PlannerTheme.Sidebar : PlannerTheme.Text);
            if (slots[^1].Return.ReturnAtUtc > layout.Now + layout.Span)
                Kit.Icon(center + new Vector2(radius + 7f * s, 0), FontAwesomeIcon.ChevronRight, PlannerTheme.Muted, .6f);
            if (!Over(x, radius)) continue;
            aim = ReturnTimeline.RoundUp(slots[^1].Return.ReturnAtUtc!.Value);
            if (aim > layout.Now + layout.Span) aim = null;
            DrawTimelineTooltip(visit, slots);
        }
        if (working.Length > 0)
        {
            var urgent = working.Any(slot => slot.Kind is VisitSlotKind.Ready or VisitSlotKind.Send);
            Dot(new Vector2(layout.Start, middle), 9f * s, urgent ? PlannerTheme.Teal : PlannerTheme.Amber);
            Kit.TextCenter(layout.Start, middle - Kit.Line / 2, working.Length.ToString(), PlannerTheme.Sidebar);
            if (aim is null && Over(layout.Start, 9f * s)) DrawTimelineTooltip(visit, working);
        }
        return aim;

        bool Over(float x, float radius) => pointer is { } mouse && Math.Abs(mouse - x) <= radius + 3f * s;
        void Dot(Vector2 center, float radius, Vector4 color)
        {
            // A ring of background keeps neighbours apart where they touch.
            draw.AddCircleFilled(center, radius + 2f * s, Kit.U(surface with { W = 1 }), 24);
            draw.AddCircleFilled(center, radius, Kit.U(color), 24);
        }
    }

    private void DrawTimelineTooltip(FleetVisit visit, VisitSlot[] slots)
    {
        if (slots.Length == 1)
        {
            DrawSubmarineTooltip(visit, slots[0]);
            return;
        }
        var lines = slots.Select(slot =>
        {
            var (text, color) = slot.Kind switch
            {
                VisitSlotKind.Underway => ($"Back {PlannerTime.When(slot.Return.ReturnAtUtc!.Value, this.fleetNow)}", PlannerTheme.Muted),
                VisitSlotKind.Ready => (slot.Return.ReturnAtUtc is { } since ? $"Back since {PlannerTime.When(since, this.fleetNow)}" : "Ready", PlannerTheme.Teal),
                VisitSlotKind.Send => ("Ready to send", PlannerTheme.Teal),
                VisitSlotKind.ChooseRoute => ("Needs a route", PlannerTheme.Amber),
                _ => ("Check in the workshop", PlannerTheme.Amber),
            };
            return (slot.Submarine.Name, Text: text, Color: color);
        }).ToArray();
        var names = lines.Max(line => Kit.W(line.Name)) + 14f * Kit.S;
        PlannerUi.BeginTooltip(names + lines.Max(line => Kit.W(line.Text)) + ImGui.GetStyle().WindowPadding.X * 2 + 1f);
        var x = ImGui.GetCursorPosX();
        foreach (var line in lines)
        {
            ImGui.TextUnformatted(line.Name);
            ImGui.SameLine(x + names);
            ImGui.TextColored(line.Color, line.Text);
        }
        PlannerUi.EndTooltip();
    }

    private void DrawTimelineLastTooltip(FleetVisit visit)
    {
        // Paused, idle and syncing submarines have no place on the chart. Say so where their absence could mislead.
        var missing = visit.Slots.Where(slot => !slot.CanAct && slot.Kind != VisitSlotKind.Underway).ToArray();
        if (visit.LastReturnAtUtc is null && missing.Length == 0) return;
        PlannerUi.BeginTooltip(300f * Kit.S);
        if (visit.LastReturnAtUtc is { } last) PlannerUi.WrappedText($"Everyone is back {PlannerTime.Exact(last)}");
        foreach (var slot in missing) PlannerUi.WrappedText($"{slot.Submarine.Name}: {slot.Kind.ToString().ToLowerInvariant()}, not on the chart", PlannerTheme.Muted);
        PlannerUi.EndTooltip();
    }
}
