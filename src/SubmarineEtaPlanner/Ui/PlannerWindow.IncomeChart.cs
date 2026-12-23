using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    /// <summary>One FC's part of every bar, light enough to stand out from the rest of it.</summary>
    private static readonly Vector4 IncomeMark = Vector4.Lerp(PlannerTheme.Gil, PlannerTheme.Text, .6f);

    /// <summary>One bar for each day, week or month. The FC the list points at shows how much of every bar it brought in.</summary>
    private void DrawIncomeChart(IncomeChartSeries series, IReadOnlyDictionary<string, FcState> fleets, float right, string? marked)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var bars = series.Buckets;
        var most = Math.Max(1, series.Highest);
        Kit.Text(origin.X, origin.Y, series.Title, Kit.Faint);
        DrawIncomeChartMark(series, fleets, right, origin.Y, marked);

        var top = origin.Y + Kit.Line + 9f * s;
        var bottom = top + Math.Clamp(ImGui.GetContentRegionAvail().Y * .23f, 64f * s, 132f * s);
        var lines = IncomeAxis.Lines(most);
        var left = origin.X + lines.Select(value => Kit.W(ResultsViewState.FormatCompactGil((long)value))).DefaultIfEmpty().Max() + 9f * s;
        float Y(double gil) => bottom - (float)(gil / most) * (bottom - top);
        foreach (var value in lines)
        {
            Kit.TextRight(left - 9f * s, MathF.Round(Y(value) - Kit.Line / 2), ResultsViewState.FormatCompactGil((long)value), Kit.Faint);
            Kit.Rule(left, right, MathF.Round(Y(value)), .5f);
        }

        var slot = (right - left) / bars.Count;
        var width = Math.Min(slot - Math.Clamp(slot * .22f, 1f, 3f * s), 46f * s);
        var labels = bottom + 5f * s;
        // Real targets rather than a test of the mouse position, so the arrow keys and a gamepad reach every bar.
        var chosen = -1;
        for (var index = 0; index < bars.Count; index++)
        {
            ImGui.PushID(index);
            var min = new Vector2(left + slot * index, top - 4f * s);
            Kit.Hit("##income-bar", min, new Vector2(slot, labels + Kit.Line - min.Y));
            if (ImGui.IsItemHovered()) chosen = index;
            Kit.Focus(min, new Vector2(min.X + slot, bottom), 3);
            ImGui.PopID();
        }

        for (var index = 0; index < bars.Count; index++)
        {
            var bar = bars[index];
            var x = left + slot * index + (slot - width) / 2;
            if (index == chosen) Kit.Fill(new Vector2(left + slot * index, top - 4f * s), new Vector2(left + slot * (index + 1), bottom), PlannerTheme.Panel, 3);
            if (bar.RecordedReturns == 0) continue;
            var color = marked is not null || bar.IsPartial ? PlannerTheme.GilPart : PlannerTheme.Gil;
            if (index == chosen) color = Vector4.Lerp(color, PlannerTheme.Text, .35f);
            Kit.Draw.AddRectFilled(new Vector2(x, Math.Min(Y(bar.GrossGil), bottom - 2f * s)), new Vector2(x + width, bottom), Kit.U(color),
                Math.Min(3f * s, width / 3), ImDrawFlags.RoundCornersTop);
            if (marked is not null && bar.GilByFc.TryGetValue(marked, out var part) && part > 0)
                Kit.Fill(new Vector2(x, Math.Min(Y(part), bottom - 2f * s)), new Vector2(x + width, bottom), IncomeMark);
        }
        Kit.Rule(left, right, bottom, 1f);
        var widest = bars.Max(bar => Kit.W(series.Label(bar)));
        foreach (var index in IncomeAxis.Labels(bars.Count, slot, widest + 26f * s))
        {
            var label = series.Label(bars[index]);
            var half = Kit.W(label) / 2;
            var center = Math.Clamp(left + slot * (index + .5f), left + half, right - half);
            Kit.TextCenter(center, labels, label, index == chosen ? PlannerTheme.Text : Kit.Faint);
        }
        if (chosen >= 0) DrawIncomeBarTooltip(series, bars[chosen], fleets, marked);
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(1, labels + Kit.Line + 10f * s - origin.Y));
    }

    private static void DrawIncomeChartMark(IncomeChartSeries series, IReadOnlyDictionary<string, FcState> fleets, float right, float y, string? marked)
    {
        var s = Kit.S;
        if (fleets.Count < 2) return;
        if (marked is null || !fleets.TryGetValue(marked, out var fc))
        {
            Kit.TextRight(right, y, "Point at an FC to see its part", Kit.Faint);
            return;
        }
        var gil = series.Buckets.Sum(bar => bar.GilByFc.GetValueOrDefault(marked));
        var share = series.GrossGil == 0 ? 0 : gil * 100d / series.GrossGil;
        var text = $"brought in {(share < 1 ? "less than 1" : share.ToString("N0"))}% of it";
        Kit.TextRight(right, y, text, PlannerTheme.Muted);
        var x = right - Kit.W(text) - Kit.W(fc.FreeCompanyTag) - 6f * s;
        Kit.Text(x, y, fc.FreeCompanyTag, PlannerTheme.Text);
        Kit.Fill(new Vector2(x - 15f * s, y + Kit.Line / 2 - 4f * s), new Vector2(x - 7f * s, y + Kit.Line / 2 + 4f * s), IncomeMark, 2);
    }

    private void DrawIncomeBarTooltip(IncomeChartSeries series, IncomeChartBucket bar, IReadOnlyDictionary<string, FcState> fleets, string? marked)
    {
        var s = Kit.S;
        PlannerUi.BeginTooltip(250f * s);
        PlannerUi.WrappedText(bar.IncludesToday ? $"{series.Label(bar)} so far" : series.Span(bar), PlannerTheme.Muted);
        if (bar.RecordedReturns == 0) PlannerUi.WrappedText("No returns");
        else
        {
            PlannerUi.WrappedText($"{bar.GrossGil:N0} gil");
            PlannerUi.WrappedText($"{IncomeText.Returns(bar.RecordedReturns)} on {Kit.Count(bar.FcCount, "FC")}", PlannerTheme.Muted);
            if (bar.IsPartial && !bar.IncludesToday) PlannerUi.WrappedText("Only partly inside the chosen period.", PlannerTheme.Muted);
            // The largest three, and always the one that is marked in the bars.
            var rows = bar.GilByFc.Where(item => item.Value > 0).OrderByDescending(item => item.Value).ToArray();
            var shown = rows.Take(3).Concat(rows.Skip(3).Where(item => string.Equals(item.Key, marked, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (rows.Length > 1)
            {
                ImGui.Spacing();
                var width = ImGui.GetContentRegionAvail().X;
                foreach (var (id, gil) in shown)
                {
                    var color = string.Equals(id, marked, StringComparison.OrdinalIgnoreCase) ? PlannerTheme.Text : PlannerTheme.Muted;
                    var left = ImGui.GetCursorPosX();
                    ImGui.TextColored(color, fleets.TryGetValue(id, out var fc) ? fc.FreeCompanyTag : "FC");
                    ImGui.SameLine(left + width - Kit.W(gil.ToString("N0")));
                    ImGui.TextColored(color, gil.ToString("N0"));
                }
                if (rows.Length > shown.Length) PlannerUi.WrappedText($"and {Kit.Count(rows.Length - shown.Length, "more FC")}", Kit.Faint);
            }
        }
        PlannerUi.EndTooltip();
    }
}
