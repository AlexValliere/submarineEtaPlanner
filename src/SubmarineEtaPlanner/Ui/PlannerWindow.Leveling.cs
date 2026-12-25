using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>Every leveling FC on one rank axis, with the date its slowest submarine gets there.</summary>
public sealed partial class PlannerWindow
{
    private string levelingSearch = string.Empty;

    private readonly record struct LevelingLayout(float Left, float Name, float Start, float End, float Date, float Right, int Target)
    {
        /// <summary>Text stops short of the chevron at the end of the row.</summary>
        internal float TextRight => Right - 26f * Kit.S;
        internal float X(int rank) => Start + (End - Start) * Math.Clamp((rank - 1) / Math.Max(1f, Target - 1), 0, 1);
    }

    private void DrawLevelingPage()
    {
        if (this.fleetVisits.Length > 0) DrawLevelingControls();
        var current = EnsureFleetSnapshot();
        if (current is null) return;
        DrawFleetNotices(current);
        if (DrawNoVisibleFreeCompanies(current)) return;

        var fleets = LevelingFleet.Order(this.fleetVisits, visit => IsFavorite(visit.Fleet));
        var found = fleets.Where(fleet => FleetPresentationFiltering.MatchesSearch(fleet.Fleet.State, this.levelingSearch)).ToArray();
        if (found.Length > 0)
        {
            if (DrawResendHint("leveling", GetResendRhythm().Leveling, "Dates count", "Your leveling submarines", ImGui.GetContentRegionAvail().X - 8f * Kit.S)) ImGui.Dummy(new Vector2(1, 4f * Kit.S));
            DrawLevelingList(fleets, found);
            return;
        }
        ImGui.Dummy(new Vector2(0, 16f * Kit.S));
        if (fleets.Length == 0)
            PlannerUi.WrappedText("No submarine is leveling. They are all at their target rank, farming or paused.", PlannerTheme.Muted);
        else
        {
            ImGui.TextColored(PlannerTheme.Muted, "No leveling FC matches this search.");
            if (Kit.Link("leveling-clear", "Show every leveling FC", PlannerTheme.Teal)) this.levelingSearch = string.Empty;
        }
    }

    // On the title's row: what "ready" means here, and where to change it.
    private void DrawLevelingControls()
    {
        var s = Kit.S;
        const string change = "Change";
        ImGui.SameLine(0, 16f * s);
        var origin = ImGui.GetCursorScreenPos();
        var right = ImGui.GetWindowPos().X + ImGui.GetWindowWidth();
        var goal = $"To rank {this.configuration.Settings.TargetRank}, {EtaModelLabels[(int)this.configuration.Settings.EtaModel].ToLowerInvariant()}";
        var search = Math.Clamp(right - origin.X - Kit.W(goal) - Kit.W(change) - 40f * s, 90f * s, 210f * s);
        goal = Kit.Fit(goal, right - search - origin.X - Kit.W(change) - 24f * s);
        var x = Kit.Text(origin.X, origin.Y + (ImGui.GetFrameHeight() - Kit.Line) / 2, goal, PlannerTheme.Muted) + 10f * s;
        ImGui.SetCursorScreenPos(new Vector2(x, origin.Y));
        if (Kit.Link("leveling-settings", change, height: ImGui.GetFrameHeight()))
            OpenSettings(SettingsView.Forecast);
        PlannerUi.Tooltip("The target rank and strategy for every FC, in Settings. An FC can have its own in FC setup.");
        ImGui.SetCursorScreenPos(new Vector2(right - search, origin.Y));
        ImGui.SetNextItemWidth(search);
        ImGui.InputTextWithHint("##leveling-search", "Find an FC or submarine", ref this.levelingSearch, 100);
        PlannerUi.Tooltip("Search by FC tag, world or submarine name");
    }

    private void DrawLevelingList(LevelingFleet[] fleets, LevelingFleet[] found)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 8f * s;
        var name = origin.X + 28f * s;
        var tag = Math.Clamp(found.Max(fleet => Kit.W(fleet.Fleet.State.FreeCompanyTag)) + 10f * s, 46f * s, 80f * s);
        var start = name + Math.Clamp(found.Max(fleet => Math.Max(tag + Kit.W(fleet.Fleet.State.World), LevelingCount(fleet).Width)) + 18f * s, 132f * s, 190f * s);
        var date = right - 190f * s;
        // The axis covers every leveling FC, not only the ones a search leaves, so looking for one does not rescale it.
        var layout = new LevelingLayout(origin.X, name, start, date - 38f * s, date, right, fleets.Max(fleet => fleet.TargetRank));
        var marks = LevelingFleet.RankMarks(layout.Target, layout.End - layout.Start, 40f * s);
        var y = origin.Y + 2f * s;
        Kit.Text(name, y, "FC", Kit.Faint);
        foreach (var mark in marks)
            Kit.TextCenter(layout.X(mark), y, mark == layout.Target ? $"Rank {mark}" : mark.ToString(), mark == layout.Target ? PlannerTheme.Muted : Kit.Faint);
        Kit.Text(date, y, "Ready to farm", Kit.Faint);
        ImGui.Dummy(new Vector2(1, Kit.Line + 4f * s));

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        if (ImGui.BeginChild("leveling-list", new Vector2(-1, -1), false, ImGuiWindowFlags.NavFlattened))
        {
            foreach (var fleet in found) DrawLevelingRow(fleet, layout, marks, tag);
            ImGui.Dummy(new Vector2(1, 8f * s));
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
    }

    private static (string Text, string Now, float Width) LevelingCount(LevelingFleet fleet)
    {
        var total = fleet.Fleet.Submarines.Count;
        var text = fleet.Leveling.Count < total ? $"{fleet.Leveling.Count} of {total} submarines" : Kit.Count(total, "submarine");
        var now = fleet.ReadyCount > 0 ? $"{fleet.ReadyCount} ready" : fleet.CheckCount > 0 ? $"{fleet.CheckCount} to check" : "";
        return (text, now, Kit.W(text) + (now.Length > 0 ? 8f * Kit.S + Kit.W(now) : 0));
    }

    private void DrawLevelingRow(LevelingFleet fleet, LevelingLayout layout, IReadOnlyList<int> marks, float tag)
    {
        var s = Kit.S;
        var height = 52f * s;
        var id = fleet.Visit.Id;
        var origin = ImGui.GetCursorScreenPos();
        var end = new Vector2(layout.Right, origin.Y + height);
        var key = $"leveling:{id}";
        var open = this.expandedSubmarines.Contains(key);
        if (!ImGui.IsRectVisible(origin, end) && !open)
        {
            // Only the drawing is skipped out of sight. Focus needs the target there to scroll to it.
            if (RowTarget()) this.expandedSubmarines.Add(key);
            ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
            return;
        }
        var hovered = Kit.Pointed(origin, end);
        var surface = open ? PlannerTheme.Input : hovered ? PlannerTheme.Panel : PlannerTheme.Window;
        if (open || hovered) Kit.Fill(origin, end, surface, 6);
        else Kit.Rule(layout.Name, layout.Right, end.Y, .38f);
        foreach (var mark in marks)
            if (mark > 1 && mark < layout.Target)
                Kit.Draw.AddLine(new Vector2(MathF.Round(layout.X(mark)), origin.Y), new Vector2(MathF.Round(layout.X(mark)), end.Y),
                    Kit.U(PlannerTheme.WithAlpha(PlannerTheme.Border, .4f)), MathF.Max(1, .75f * s));
        DrawPin(id, origin + new Vector2(2f * s, 0), height, hovered, "at the top");
        if (RowTarget() && !this.expandedSubmarines.Add(key)) this.expandedSubmarines.Remove(key);
        Kit.Focus(origin, end);

        var state = fleet.Fleet.State;
        var first = origin.Y + height / 2 - Kit.Line - 1f * s;
        var second = origin.Y + height / 2 + 2f * s;
        Kit.Text(layout.Name, first, Kit.Fit(state.FreeCompanyTag, tag - 6f * s), PlannerTheme.Text);
        Kit.Text(layout.Name + tag, first, Kit.Fit(string.IsNullOrWhiteSpace(state.World) ? "–" : state.World, layout.Start - layout.Name - tag - 12f * s), PlannerTheme.Muted);
        var count = LevelingCount(fleet);
        var x = Kit.Text(layout.Name, second, count.Text, Kit.Faint);
        Kit.Text(x + 8f * s, second, count.Now, fleet.ReadyCount > 0 ? PlannerTheme.Teal : PlannerTheme.Amber);
        DrawRankLane(fleet, fleet.Leveling, layout, origin.Y + height / 2 + 8f * s, surface, labels: true);
        DrawLevelingDate(fleet, layout, first, second);
        Kit.Icon(new Vector2(layout.Right - 11f * s, origin.Y + height / 2), open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight,
            hovered || open ? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Muted, .35f));
        ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
        if (open) DrawLevelingDetail(fleet, layout);

        bool RowTarget() => Kit.Hit($"##{key}", origin + new Vector2(PinWidth * s, 0), new Vector2(layout.Right - origin.X - PinWidth * s, height));
    }

    /// <summary>The date stays while a new forecast is calculated. Only the line under it says so.</summary>
    private void DrawLevelingDate(LevelingFleet fleet, LevelingLayout layout, float first, float second)
    {
        var notice = fleet.Fleet.Notice;
        var expected = fleet.Reached ? null : fleet.Fleet.CompletionP50AtUtc;
        DrawTargetDate(expected, fleet.Reached ? ReadyNow : "No date yet", layout, first);
        var width = layout.TextRight - layout.Date;
        if (fleet.Reached) Kit.Text(layout.Date, second, Kit.Fit($"Rank {fleet.TargetRank} reached", width), Kit.Faint);
        else if (notice is not null) Kit.Text(layout.Date, second, Kit.Fit(notice.Label, width), notice.IsWaiting ? PlannerTheme.Muted : PlannerTheme.Amber);
        else if (fleet.Fleet is { CompletionP10AtUtc: { } early, CompletionP90AtUtc: { } late } && PlannerTime.Range(early, late, this.fleetNow) is { } range)
            Kit.Text(layout.Date, second, Kit.Fit(range, width), Kit.Faint);
        if (fleet.Reached || !Kit.Pointed(new Vector2(layout.Date, first), new Vector2(layout.TextRight, second + Kit.Line))) return;
        PlannerUi.BeginTooltip(330f * Kit.S);
        PlannerUi.WrappedText(expected is { } at ? $"Rank {fleet.TargetRank} around {PlannerTime.Exact(at)}" : $"No date for rank {fleet.TargetRank} yet");
        PlannerUi.WrappedText(ForecastExplanation.Of(fleet.Fleet), PlannerTheme.Muted);
        if (notice is not null) PlannerUi.WrappedText(notice.Detail, notice.IsWaiting ? PlannerTheme.Muted : PlannerTheme.Amber);
        PlannerUi.EndTooltip();
    }

    private const string ReadyNow = "Now";

    private void DrawTargetDate(DateTimeOffset? expected, string otherwise, LevelingLayout layout, float y)
    {
        if (expected is not { } at)
        {
            Kit.Text(layout.Date, y, otherwise, otherwise == ReadyNow ? PlannerTheme.Text : PlannerTheme.Muted);
            return;
        }
        var left = at - this.fleetNow;
        var x = Kit.Text(layout.Date, y, PlannerTime.When(at, this.fleetNow), PlannerTheme.Text);
        var wait = left <= TimeSpan.Zero ? "any time now" : $"in {PlannerTime.LeftAbout(left)}";
        if (x + 8f * Kit.S + Kit.W(wait) <= layout.TextRight) Kit.TextRight(layout.TextRight, y, wait, PlannerTheme.Muted);
    }

    /// <summary>A dot for each submarine, moving right. The bar is solid up to the slowest one, which decides when the FC is ready.</summary>
    private void DrawRankLane(LevelingFleet fleet, IReadOnlyList<VisitSlot> slots, LevelingLayout layout, float y, Vector4 surface, bool labels)
    {
        var toBuild = labels ? fleet.ToBuild : [];
        var s = Kit.S;
        var track = 2.5f * s;
        var target = layout.X(fleet.TargetRank);
        var ring = surface with { W = 1 };
        Kit.Fill(new Vector2(layout.Start, y - track), new Vector2(target, y + track), PlannerTheme.WithAlpha(PlannerTheme.Muted, .16f), 2.5f);
        Kit.Fill(new Vector2(layout.Start, y - track), new Vector2(Math.Max(layout.Start + track * 2, layout.X(slots[0].Submarine.Rank)), y + track), PlannerTheme.WithAlpha(PlannerTheme.Muted, .6f), 2.5f);
        DrawTargetMark(new Vector2(target, y), ring);
        // What can be done now is drawn last, so a neighbour on the same rank never hides it.
        if (toBuild.Count > 0) DrawToBuildMark(new Vector2(layout.X(1), y), ring);
        foreach (var slot in slots.OrderBy(slot => slot.CanAct))
        {
            var center = new Vector2(layout.X(slot.Submarine.Rank), y);
            Kit.Draw.AddCircleFilled(center, 6.8f * s, Kit.U(ring), 20);
            Kit.Draw.AddCircleFilled(center, 5f * s, Kit.U(slot.Kind is VisitSlotKind.Ready or VisitSlotKind.Send ? PlannerTheme.Teal
                : slot.CanAct ? PlannerTheme.Amber : PlannerTheme.Text), 20);
        }
        if (!labels) return;

        // Ranks too close for a label each share one, so a tight group reads as a range.
        var positions = slots.Select(slot => layout.X(slot.Submarine.Rank)).ToArray();
        var top = y - Kit.Line - 6f * s;
        var free = fleet.TargetRank < layout.Target;
        foreach (var (index, count) in ReturnTimeline.Cluster(positions, 28f * s))
        {
            var (low, high) = (slots[index].Submarine.Rank, slots[index + count - 1].Submarine.Rank);
            var label = low == high ? $"{low}" : $"{low}–{high}";
            var center = (positions[index] + positions[index + count - 1]) / 2;
            Kit.TextCenter(center, top, label, PlannerTheme.Text);
            free &= Math.Abs(center - target) > (Kit.W(label) + Kit.W(fleet.TargetRank.ToString())) / 2 + 6f * s;
            if (!Kit.Pointed(new Vector2(positions[index] - 9f * s, top), new Vector2(positions[index + count - 1] + 9f * s, y + 9f * s))) continue;
            if (count == 1) DrawSubmarineTooltip(fleet.Visit, slots[index]);
            else DrawRankTooltip(slots.Skip(index).Take(count));
        }
        if (toBuild.Count > 0)
        {
            const string next = "new";
            var start = layout.X(1);
            // A submarine that is still at a low rank has its label there already.
            if (positions[0] - start > Kit.W(next) + 8f * s) Kit.TextCenter(start, top, next, PlannerTheme.Part);
            if (Kit.Pointed(new Vector2(start - 9f * s, top), new Vector2(Math.Min(start, positions[0] - 18f * s) + 9f * s, y + 9f * s))) DrawToBuildTooltip(fleet);
        }
        // The axis names the highest target. An FC with a lower one says so itself.
        if (free) Kit.TextCenter(target, top, fleet.TargetRank.ToString(), Kit.Faint);
    }

    private static void DrawTargetMark(Vector2 center, Vector4 ring)
    {
        Kit.Draw.AddCircleFilled(center, 7f * Kit.S, Kit.U(ring), 20);
        Kit.Draw.AddCircle(center, 4.6f * Kit.S, Kit.U(PlannerTheme.Muted), 20, 1.5f * Kit.S);
    }

    /// <summary>A place without a submarine is an outline here, as it is in Parts.</summary>
    private static void DrawToBuildMark(Vector2 center, Vector4 ring)
    {
        Kit.Draw.AddCircleFilled(center, 6.8f * Kit.S, Kit.U(ring), 20);
        Kit.Draw.AddCircle(center, 4.4f * Kit.S, Kit.U(PlannerTheme.Part), 20, 1.6f * Kit.S);
    }

    private void DrawToBuildTooltip(LevelingFleet fleet)
    {
        PlannerUi.BeginTooltip(300f * Kit.S);
        foreach (var item in fleet.ToBuild)
        {
            PlannerUi.WrappedText($"Submarine {item.Number}, not built yet");
            PlannerUi.WrappedText($"{SlotOpens(item)}.{(item.ReadyAtUtc is { } ready ? $" Rank {fleet.TargetRank} around {PlannerTime.When(ready, this.fleetNow)}." : "")}", PlannerTheme.Muted);
        }
        PlannerUi.EndTooltip();
    }

    private string SlotOpens(NewSubmarineForecast item)
        => item.BuiltAtUtc <= this.fleetNow ? "You can build it on your next visit" : $"Its slot opens around {PlannerTime.When(item.BuiltAtUtc, this.fleetNow)}";

    private void DrawRankTooltip(IEnumerable<VisitSlot> slots)
    {
        var lines = slots.Select(slot => (slot.Submarine.Name, Rank: $"Rank {slot.Submarine.Rank}", Status: VisitStatus(slot))).ToArray();
        var gap = 14f * Kit.S;
        var rank = lines.Max(line => Kit.W(line.Name)) + gap;
        var status = rank + lines.Max(line => Kit.W(line.Rank)) + gap;
        PlannerUi.BeginTooltip(status + lines.Max(line => Kit.W(line.Status.Text)) + ImGui.GetStyle().WindowPadding.X * 2 + 1f);
        var x = ImGui.GetCursorPosX();
        foreach (var line in lines)
        {
            ImGui.TextUnformatted(line.Name);
            ImGui.SameLine(x + rank);
            ImGui.TextColored(PlannerTheme.Muted, line.Rank);
            ImGui.SameLine(x + status);
            ImGui.TextColored(line.Status.Color, line.Status.Text);
        }
        PlannerUi.EndTooltip();
    }

    private void DrawLevelingDetail(LevelingFleet fleet, LevelingLayout layout)
    {
        var s = Kit.S;
        var start = ImGui.GetCursorScreenPos();
        var right = layout.Right - 14f * s;
        // The panel is drawn behind text whose height is only known afterwards.
        Kit.Draw.ChannelsSplit(2);
        Kit.Draw.ChannelsSetCurrent(1);

        var top = start.Y + 10f * s;
        var room = FcLinksLeft(right) - layout.Name - 20f * s;
        var summary = fleet.Summary();
        var y = summary.Length > 0 ? Kit.Wrapped(layout.Name, top, room, summary, PlannerTheme.Text) : top + Kit.Line;
        if (OwnLevelingSettings(fleet) is { } own) y = Kit.Wrapped(layout.Name, y + 2f * s, room, own, PlannerTheme.Muted);
        DrawFcLinks(fleet.Visit.Id, right, top);
        if (fleet.Fleet.Notice is { } notice)
            y = Kit.Wrapped(layout.Name, y + 4f * s, right - layout.Name, notice.Detail, notice.IsWaiting ? PlannerTheme.Muted : PlannerTheme.Amber);
        y += 9f * s;

        foreach (var slot in fleet.Leveling) y = DrawLevelingSubmarine(fleet, slot, layout, y);
        foreach (var item in fleet.ToBuild) y = DrawSubmarineToBuild(fleet, item, layout, y);
        if (ForecastExplanation.ToBuild(fleet.Fleet) is { } planned) y = DrawPlannedNumber(fleet, planned, layout, right, y);
        if (fleet.Others.Count > 0)
        {
            Kit.Rule(layout.Name, right, y, .8f);
            Kit.Text(layout.Name, y + 9f * s, "Not leveling", Kit.Faint);
            y += Kit.Line + 15f * s;
            foreach (var slot in fleet.Others) y = DrawFleetSubmarine(fleet.Visit, slot, layout.Name, right, y);
        }
        y += 4f * s;

        Kit.Draw.ChannelsSetCurrent(0);
        Kit.FillBottom(start, new Vector2(layout.Right, y), PlannerTheme.Panel, 6);
        Kit.Draw.ChannelsMerge();
        ImGui.SetCursorScreenPos(new Vector2(start.X, y + 6f * s));
        ImGui.Dummy(new Vector2(1, 0));
    }

    /// <summary>Only where the FC differs from what the title says.</summary>
    private string? OwnLevelingSettings(LevelingFleet fleet)
    {
        var preferences = this.configuration.GetFcPreferences(fleet.Visit.Id);
        var parts = new List<string>();
        if (preferences.TargetRankOverride is not null) parts.Add($"target rank {fleet.TargetRank}");
        if (preferences.StrategyOverride is { } strategy) parts.Add($"strategy \"{FcStrategyLabels[(int)strategy].Replace("Advanced · ", "")}\"");
        return parts.Count == 0 ? null : $"This FC has its own {string.Join(" and ", parts)}.";
    }

    private float DrawSubmarineToBuild(LevelingFleet fleet, NewSubmarineForecast item, LevelingLayout layout, float top)
    {
        var s = Kit.S;
        var bottom = top + 48f * s;
        if (!ImGui.IsRectVisible(new Vector2(layout.Left, top), new Vector2(layout.Right, bottom))) return bottom;
        Kit.Rule(layout.Name, layout.Right - 14f * s, top, .8f);
        var first = top + 6f * s;
        var second = first + Kit.Line + 4f * s;
        Kit.Text(layout.Name, first, $"Submarine {item.Number}", PlannerTheme.Muted);
        Kit.Text(layout.Name, second, "Not built yet", PlannerTheme.Part);
        var lane = first + Kit.Line / 2;
        Kit.Fill(new Vector2(layout.Start, lane - 2.5f * s), new Vector2(layout.X(fleet.TargetRank), lane + 2.5f * s), PlannerTheme.WithAlpha(PlannerTheme.Muted, .16f), 2.5f);
        DrawTargetMark(new Vector2(layout.X(fleet.TargetRank), lane), PlannerTheme.Panel with { W = 1 });
        DrawToBuildMark(new Vector2(layout.X(1), lane), PlannerTheme.Panel with { W = 1 });
        Kit.Text(layout.Start, second, Kit.Fit($"{SlotOpens(item)}. It starts at rank 1.", layout.Date - 14f * s - layout.Start), PlannerTheme.Muted);
        DrawTargetDate(item.ReadyAtUtc, "No date yet", layout, first);
        if (item.VoyageCount > 0) Kit.Text(layout.Date, second, $"{Kit.Count(item.VoyageCount, "voyage")} left", Kit.Faint);
        return bottom;
    }

    /// <summary>Says that the date depends on the number planned, next to the way to change it.</summary>
    private float DrawPlannedNumber(LevelingFleet fleet, string text, LevelingLayout layout, float right, float y)
    {
        var s = Kit.S;
        const string change = "Change how many are planned";
        Kit.Rule(layout.Name, right, y, .8f);
        var link = right - Kit.W(change);
        ImGui.SetCursorScreenPos(new Vector2(link, y + 7f * s));
        if (Kit.Link($"planned-{fleet.Visit.Id}", change))
        {
            OpenPartsWatchlist();
            ShowPlannedCompany(fleet.Visit.Id);
        }
        return Kit.Wrapped(layout.Name, y + 9f * s, link - layout.Name - 20f * s, text, PlannerTheme.Muted) + 9f * s;
    }

    private float DrawLevelingSubmarine(LevelingFleet fleet, VisitSlot slot, LevelingLayout layout, float top)
    {
        var s = Kit.S;
        var sub = slot.Submarine;
        var height = 48f * s;
        var key = $"leveling:{fleet.Visit.Id}:{sub.SubmarineId}";
        var result = sub.IsTargetComplete ? null : fleet.Fleet.Result?.PerSubResults.FirstOrDefault(item => item.SubmarineId == sub.SubmarineId);
        var min = new Vector2(layout.Left + 14f * s, top);
        var max = new Vector2(layout.Right - 4f * s, top + height);
        if (Kit.Hit($"##{key}", min, max - min) && result is not null && !this.expandedSubmarines.Add(key))
        {
            this.expandedSubmarines.Remove(key);
            this.voyageLines.Remove(key);
        }
        var open = result is not null && this.expandedSubmarines.Contains(key);
        if (ImGui.IsRectVisible(min, max))
        {
            var hovered = Kit.Pointed(min, max);
            if (hovered && result is not null) Kit.Fill(min, max, PlannerTheme.Input, 5);
            Kit.Rule(layout.Name, layout.Right - 14f * s, top, .8f);
            Kit.Focus(min, max);
            var first = top + 6f * s;
            var second = first + Kit.Line + 4f * s;
            var edge = layout.Start - 12f * s;
            var build = Kit.W(sub.CurrentBuild.Code);
            var x = Kit.Text(layout.Name, first, Kit.Fit(sub.Name, edge - layout.Name), PlannerTheme.Text) + 8f * s;
            if (x + build <= edge) Kit.Text(x, first, sub.CurrentBuild.Code, Kit.Faint);
            Kit.Text(layout.Name, second, sub.ProjectedRank is { } next && next > sub.Rank ? $"Rank {sub.Rank} → {next}" : $"Rank {sub.Rank}", PlannerTheme.Muted);
            DrawRankLane(fleet, [slot], layout, first + Kit.Line / 2, hovered && result is not null ? PlannerTheme.Input : PlannerTheme.Panel, labels: false);

            var status = VisitStatus(slot);
            x = Kit.Text(layout.Start, second, status.Text, status.Color);
            if (!sub.IsTargetComplete || slot.Row.CurrentRoute.Count > 0)
                DrawVisitRoute(slot, Math.Max(x + 12f * s, layout.Start + 112f * s), layout.Date - 14f * s, second);
            DrawTargetDate(sub.TargetEtaAtUtc, sub.IsTargetComplete ? $"Rank {fleet.TargetRank} reached" : "No date yet", layout, first);
            if (sub.VoyagesRemaining > 0) Kit.Text(layout.Date, second, $"{Kit.Count(sub.VoyagesRemaining, "voyage")} left", Kit.Faint);
            if (result is not null)
                Kit.Icon(new Vector2(layout.Right - 11f * s, top + height / 2), open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight,
                    hovered || open ? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Muted, .35f), .85f);
            if (hovered) DrawSubmarineTooltip(fleet.Visit, slot);
        }
        return open ? DrawVoyages(fleet, slot, result!, key, layout, max.Y) : max.Y;
    }
}
