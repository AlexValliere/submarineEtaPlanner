using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>One submarine's way to its target rank, voyage by voyage.</summary>
public sealed partial class PlannerWindow
{
    private const int VoyageLinesShown = 8;

    private sealed record VoyageLine(string Back, string Rank, string Route, string Times, string Purpose, string Build, bool NewBuild, string Exp,
        string Each, string Rate, Vector4 Color, VoyageStretch? Stretch);
    private readonly Dictionary<string, (PerSubEtaResult Source, VisitSlotKind State, DateTime Day, VoyageLine[] Lines)> voyageLines = [];

    // Text for dozens of voyages, made once for a forecast instead of on every frame. Dates read differently the next day.
    private VoyageLine[] VoyageLines(string key, VisitSlot slot, PerSubEtaResult result)
    {
        var day = this.fleetNow.LocalDateTime.Date;
        if (this.voyageLines.TryGetValue(key, out var kept) && ReferenceEquals(kept.Source, result) && kept.State == slot.Kind && kept.Day == day) return kept.Lines;
        var sub = slot.Submarine;
        var fitted = sub.CurrentBuild.IsAvailable ? sub.CurrentBuild.Code : null;
        var lines = new List<VoyageLine>();
        if (slot.Row.CurrentRoute.Count > 0 && slot.Kind is VisitSlotKind.Ready or VisitSlotKind.Underway)
            lines.Add(new(slot.Kind == VisitSlotKind.Ready ? "Ready" : PlannerTime.When(slot.Return.ReturnAtUtc!.Value, this.fleetNow),
                Ranks(sub.Rank, sub.ProjectedRank ?? sub.Rank), FormatCompactRoute(slot.Row.CurrentRoute), "", "Current voyage", fitted ?? "–", false,
                sub.ExpectedExp?.ToString("N0") ?? "–", "", "", slot.Kind == VisitSlotKind.Ready ? PlannerTheme.Teal : PlannerTheme.Text, null));
        foreach (var stretch in VoyageStretch.Create(result, fitted))
            lines.Add(new(PlannerTime.When(stretch.BackAtUtc, this.fleetNow), Ranks(stretch.RankBefore, stretch.RankAfter), FormatCompactRoute(stretch.First.Route),
                stretch.Voyages > 1 ? $"{stretch.Voyages} times" : "", stretch.Purpose(this.catalog.PointName), CurrentBuildCodeFormatter.Format(stretch.First.BuildCode),
                stretch.ChangesBuild, stretch.Exp.ToString("N0"), PlannerTime.Left(stretch.EachDuration), stretch.First.ExpPerHour.ToString("N0"), PlannerTheme.Text, stretch));
        this.voyageLines[key] = (result, slot.Kind, day, [.. lines]);
        return this.voyageLines[key].Lines;

        static string Ranks(int before, int after) => before == after ? $"{before}" : $"{before} → {after}";
    }

    private float DrawVoyages(LevelingFleet fleet, VisitSlot slot, PerSubEtaResult result, string key, LevelingLayout layout, float top)
    {
        var s = Kit.S;
        var left = layout.Name;
        var right = layout.Right - 14f * s;
        var y = top + 7f * s;
        foreach (var problem in new[] { result.IsComplete ? null : result.IncompleteReason }.Concat(result.Warnings).Where(text => !string.IsNullOrWhiteSpace(text)).Distinct())
            y = Kit.Wrapped(left, y, right - left, problem!, PlannerTheme.Amber) + 4f * s;
        if (slot.Kind == VisitSlotKind.Check) y = Kit.Wrapped(left, y, right - left, CurrentVoyageProgressFormatter.CheckWorkshopReason, PlannerTheme.Amber) + 4f * s;

        var lines = VoyageLines(key, slot, result);
        if (lines.Length > 0)
        {
            var all = lines.Length <= VoyageLinesShown + 2 || this.expandedSubmarines.Contains($"{key}:all");
            var shown = all ? lines : lines[..VoyageLinesShown];
            var columns = VoyageColumns.Measure(left, right, shown, this.configuration.Settings.ShowRouteDiagnostics);
            Kit.Text(columns.Back, y, "Back", Kit.Faint);
            Kit.Text(columns.Rank, y, "Rank", Kit.Faint);
            Kit.Text(columns.Route, y, "Route", Kit.Faint);
            Kit.Text(columns.Purpose, y, "Why", Kit.Faint);
            Kit.Text(columns.Build, y, "Build", Kit.Faint);
            Kit.TextRight(columns.Exp, y, "EXP", Kit.Faint);
            if (columns.Each is { } each) Kit.TextRight(each, y, "Each takes", Kit.Faint);
            if (columns.Rate is { } rate) Kit.TextRight(rate, y, "EXP per hour", Kit.Faint);
            y += Kit.Line + 4f * s;
            for (var index = 0; index < shown.Length; index++) y = DrawVoyageLine(fleet, shown[index], columns, $"{key}:{index}", left, right, y);
            y += 5f * s;
            if (lines.Length > VoyageLinesShown + 2)
            {
                ImGui.SetCursorScreenPos(new Vector2(left, y));
                if (Kit.Link($"{key}-all", all ? "Show fewer" : $"Show all {lines.Length} steps") && !this.expandedSubmarines.Add($"{key}:all"))
                    this.expandedSubmarines.Remove($"{key}:all");
            }
        }
        // The dates above come from many runs, the voyages from one of them.
        var note = result.VoyagePreview.Count == 0
            ? result.IsComplete && slot.Row.CurrentRoute.Count > 0 ? $"The current voyage should reach rank {fleet.TargetRank} when you collect it." : ""
            : result.EtaForecast is { } range && range.P10AtUtc.LocalDateTime.Date != range.P90AtUtc.LocalDateTime.Date
                ? $"One of {result.Coverage?.Attempted ?? range.SampleCount} simulated runs. Unlock luck moves the later dates." : "";
        var link = lines.Length > VoyageLinesShown + 2;
        if (note.Length > 0) Kit.TextRight(right, y + 2f * s, Kit.Fit(note, right - left - (link ? 150f * s : 0)), Kit.Faint);
        return y + (note.Length > 0 || link ? Kit.Line + 12f * s : 4f * s);
    }

    private readonly record struct VoyageColumns(float Back, float Rank, float Route, float Purpose, float Build, float Exp, float? Each, float? Rate)
    {
        // Everything but the purpose has its natural width. The optional figures give way before the purpose is cut.
        internal static VoyageColumns Measure(float left, float right, VoyageLine[] lines, bool diagnostics)
        {
            var gap = 14f * Kit.S;
            float Widest(Func<VoyageLine, string> text, string title) => Math.Max(Kit.W(title), lines.Max(line => Kit.W(text(line))));
            var back = left + Widest(line => line.Back, "Back") + gap;
            var route = back + Widest(line => line.Rank, "Rank") + gap;
            var routeWidth = lines.Max(line => Kit.W(line.Route) + (line.Times.Length > 0 ? 8f * Kit.S + Kit.W(line.Times) : 0));
            var purpose = route + Math.Max(routeWidth, Kit.W("Route")) + gap;
            var exp = Widest(line => line.Exp, "EXP") + gap;
            var build = Widest(line => line.Build, "Build") + gap;
            var each = Widest(line => line.Each, "Each takes") + gap;
            var rate = Widest(line => line.Rate, "EXP per hour") + gap;
            var wanted = Math.Min(Widest(line => line.Purpose, "Why"), 210f * Kit.S) + gap;
            var room = right - purpose - build - exp - wanted;
            var showEach = diagnostics && room >= each;
            var showRate = diagnostics && room >= each + rate;
            float? rateRight = showRate ? right : null;
            float? eachRight = showEach ? right - (showRate ? rate : 0) : null;
            var expRight = right - (showRate ? rate : 0) - (showEach ? each : 0);
            return new(left, back, route, purpose, expRight - exp - build + gap, expRight, eachRight, rateRight);
        }
    }

    private float DrawVoyageLine(LevelingFleet fleet, VoyageLine line, VoyageColumns columns, string id, float left, float right, float top)
    {
        var s = Kit.S;
        var height = Kit.Line + 8f * s;
        var min = new Vector2(left - 6f * s, top);
        var max = new Vector2(right + 6f * s, top + height);
        // A target of its own lets keyboard and gamepad walk down the list, and brings the tooltip with it.
        Kit.Hit($"##{id}", min, max - min);
        if (!ImGui.IsRectVisible(min, max)) return max.Y;
        var hovered = ImGui.IsItemHovered();
        if (hovered) Kit.Fill(min, max, PlannerTheme.Input, 4);
        else Kit.Rule(left, right, top, .4f);
        Kit.Focus(min, max, 4);
        var y = top + (height - Kit.Line) / 2;
        Kit.Text(columns.Back, y, line.Back, line.Color);
        Kit.Text(columns.Rank, y, line.Rank, PlannerTheme.Muted);
        var x = Kit.Text(columns.Route, y, Kit.Fit(line.Route, columns.Purpose - columns.Route - 8f * s), PlannerTheme.Text);
        Kit.Text(x + 8f * s, y, line.Times, PlannerTheme.Muted);
        Kit.Text(columns.Purpose, y, Kit.Fit(line.Purpose, columns.Build - columns.Purpose - 14f * s), PlannerTheme.Muted);
        // A build that stays the same recedes, so the voyage before which parts have to change stands out.
        x = Kit.Text(columns.Build, y, line.Build, line.NewBuild ? PlannerTheme.Text : Kit.Faint);
        if (line.NewBuild) Kit.Draw.AddLine(new Vector2(columns.Build, y + Kit.Line), new Vector2(x, y + Kit.Line), Kit.U(PlannerTheme.Text), MathF.Max(1, s));
        Kit.TextRight(columns.Exp, y, line.Exp, PlannerTheme.Muted);
        if (columns.Each is { } each) Kit.TextRight(each, y, line.Each, Kit.Faint);
        if (columns.Rate is { } rate) Kit.TextRight(rate, y, line.Rate, Kit.Faint);
        if (hovered && line.Stretch is { } stretch) DrawVoyageTooltip(fleet, stretch);
        return max.Y;
    }

    private void DrawVoyageTooltip(LevelingFleet fleet, VoyageStretch stretch)
    {
        const int listed = 6;
        var first = stretch.First;
        PlannerUi.BeginTooltip(350f * Kit.S);
        PlannerUi.WrappedText(FormatRoute(first.Route));
        PlannerUi.WrappedText(stretch.Reason(this.catalog.PointName), PlannerTheme.Muted);
        if (stretch.Opened(this.catalog.PointName) is { Count: > 0 } opened) PlannerUi.WrappedText($"In this run it unlocks {string.Join(", ", opened)}.", PlannerTheme.Muted);
        foreach (var need in stretch.Needs(fleet.Fleet.Result!, this.catalog.PointName)) PlannerUi.WrappedText(need, PlannerTheme.Muted);
        if (stretch.ChangesBuild) PlannerUi.WrappedText($"Change the parts to {CurrentBuildCodeFormatter.Format(first.BuildCode)} before sending it.");
        ImGui.Dummy(new Vector2(0, 5f * Kit.S));
        PlannerUi.WrappedText($"{stretch.EachExp:N0} EXP in {PlannerTime.Left(stretch.EachDuration)}, {first.ExpPerHour:N0} per hour", PlannerTheme.Muted);
        foreach (var plan in stretch.Plans.Take(listed))
            PlannerUi.WrappedText($"Back {PlannerTime.When(plan.ReturnAtUtc, this.fleetNow)}, rank {plan.RankBefore} → {plan.RankAfter}" + (plan.RepeatCount > 1 ? $", {plan.RepeatCount} voyages" : ""), PlannerTheme.Muted);
        if (stretch.Plans.Count > listed) PlannerUi.WrappedText($"and {stretch.Plans.Count - listed} more", PlannerTheme.Muted);
        var visited = stretch.Milestones.Where(item => item.Kind == UnlockMilestoneKind.SectorExplored).Select(item => FormatPoint(item.UnlockedPoint)).ToArray();
        if (visited.Length > 0) PlannerUi.WrappedText($"First visit to {string.Join(", ", visited)}", PlannerTheme.Muted);
        PlannerUi.EndTooltip();
    }
}
