using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>Which parts a submarine should have at which rank, as a line of ranks and a list of changes.</summary>
public sealed partial class PlannerWindow
{
    private const float BuildBandHeight = 26f;
    private int? openBuild;

    private void DrawBuildSettings(EtaSettings draft, SettingsReach reach)
    {
        var s = Kit.S;
        var maximum = Math.Max(2, this.catalog.MaximumRank);
        var custom = draft.EtaModel == EtaModel.ExactRouteSearch;
        PlannerUi.WrappedText("The Parts page counts what your submarines still need for this build profile. Farmers keep their parts, unless a change starts at the target rank or later. " + (custom
            ? "Your forecasts use it too, because the strategy is Custom." : $"Recommended forecasts keep to {BuildSteps.Describe(StandardBuilds)}."), PlannerTheme.Muted);
        ImGui.Dummy(new Vector2(0, 2f * s));
        DrawBuildLine(reach, maximum);
        for (var index = 0; index < this.draftBuilds.Count; index++) DrawBuildRow(index, reach, maximum);

        ImGui.Dummy(new Vector2(0, 2f * s));
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 8f * s);
        if (Kit.Link("build-add", "Add a change", PlannerTheme.Text, ImGui.GetFrameHeight()) && BuildSteps.Add(this.draftBuilds, draft.TargetRank, maximum) is { } added)
        {
            this.openBuild = added;
            this.revealBuild = true;
            BuildsEdited();
        }
        PlannerUi.Tooltip("Another build from a rank you choose");
        if (!this.draftBuilds.SequenceEqual(StandardBuilds))
        {
            ImGui.SameLine(0, 20f * s);
            if (Kit.Link("build-standard", $"Default: {BuildSteps.Describe(StandardBuilds)}", height: ImGui.GetFrameHeight()))
            {
                this.draftBuilds = [.. StandardBuilds];
                this.openBuild = null;
                BuildsEdited();
            }
        }
        if (reach.Builds.Length == 0) return;
        ImGui.Dummy(new Vector2(0, 2f * s));
        DrawOwnSettings("builds", reach.Builds, "farming build", PlannerPage.Parts, 8f);
    }

    private static readonly List<BuildStep> StandardBuilds = BuildSteps.Read(EtaSettings.CreateDefault().BuildProfile);

    private void BuildsEdited()
    {
        this.draftSettings.BuildProfile = BuildSteps.Write(this.draftBuilds);
        SettingsEdited();
    }

    /// <summary>The submarines there are now, above the builds they are heading for. The edges between two builds can be dragged.</summary>
    private void DrawBuildLine(SettingsReach reach, int maximum)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var axis = new RankAxis(origin.X + 8f * s, origin.X + ImGui.GetContentRegionAvail().X - 16f * s, maximum);
        var top = origin.Y + RankColumnHeight * s + 6f * s;
        var bottom = top + BuildBandHeight * s;
        DrawRankColumns(axis, [.. reach.Submarines.Select(submarine => submarine.Rank)], top - 4f * s, _ => PlannerTheme.WithAlpha(PlannerTheme.Text, .8f));
        var steps = this.draftBuilds;
        for (var index = 0; index < steps.Count && steps[index].From <= maximum; index++)
        {
            var step = steps[index];
            var last = BuildSteps.End(steps, index, maximum);
            // Ranks sit in the middle of their share of the line, so an edge falls between two of them.
            var min = new Vector2(index == 0 ? axis.Left - 8f * s : axis.X(step.From) - axis.Step / 2 + s, top);
            var max = new Vector2(last >= maximum ? axis.Right + 8f * s : axis.X(last) + axis.Step / 2 - s, bottom);
            max.X = Math.Max(max.X, min.X + 2f * s);
            if (Kit.HitBeneath($"##build-band-{index}", min, max - min)) ToggleBuild(index);
            var lit = ImGui.IsItemHovered() || this.openBuild == index;
            PlannerUi.Tooltip($"Rank {step.From} to {last}: {step.Code}\n{BuildParts(step.Code)}");
            Kit.Fill(min, max, PlannerTheme.PartHeld, 4);
            if (lit) Kit.Outline(min, max, PlannerTheme.Part, 4);
            if (max.X - min.X > Kit.W(step.Code) + 8f * s) Kit.TextCenter((min.X + max.X) / 2, MathF.Round((min.Y + max.Y - Kit.Line) / 2), step.Code, PlannerTheme.Text);
        }
        var written = Kit.Text(axis.Left - 8f * s, bottom + 3f * s, "1", Kit.Faint);
        for (var index = 1; index < steps.Count && steps[index].From <= maximum; index++)
        {
            var x = axis.X(steps[index].From) - axis.Step / 2;
            Kit.HitBeneath($"##build-edge-{index}", new Vector2(x - 6f * s, top - 2f * s), new Vector2(12f * s, bottom - top + 4f * s));
            var held = ImGui.IsItemActive();
            if (held)
            {
                var from = axis.Rank(ImGui.GetMousePos().X + axis.Step / 2);
                if (from != steps[index].From)
                {
                    BuildSteps.Move(steps, index, from, maximum);
                    BuildsEdited();
                }
            }
            if (held || ImGui.IsItemHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
                Kit.Fill(new Vector2(x - 1.5f * s, top - 3f * s), new Vector2(x + 1.5f * s, bottom + 3f * s), PlannerTheme.Text, 1);
                if (!held) PlannerUi.Tooltip($"{steps[index].Code} from rank {steps[index].From}\nDrag to move the change");
            }
            // Changes a few ranks apart leave no room for every number. The one being dragged always has its own.
            var label = steps[index].From.ToString();
            var half = Kit.W(label) / 2 + 3f * s;
            if (x - half < written && !held) continue;
            Kit.TextCenter(x, bottom + 3f * s, label, held ? PlannerTheme.Text : Kit.Faint);
            written = x + half;
        }
        if (written < axis.Right - 24f * s) Kit.TextRight(axis.Right + 8f * s, bottom + 3f * s, maximum.ToString(), Kit.Faint);
        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(new Vector2(1, bottom + 3f * s + Kit.Line + 8f * s - origin.Y));
    }

    private void DrawBuildRow(int index, SettingsReach reach, int maximum)
    {
        var s = Kit.S;
        var step = this.draftBuilds[index];
        var open = this.openBuild == index;
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - 8f * s;
        var height = 38f * s;
        var line = MathF.Round(origin.Y + (height - Kit.Line) / 2);
        var frame = origin.Y + (height - ImGui.GetFrameHeight()) / 2;
        var tiles = origin.X + 128f * s;
        var close = right - ImGui.GetFrameHeight() - 4f * s;
        var draw = Kit.Draw;
        draw.ChannelsSplit(2);
        draw.ChannelsSetCurrent(1);

        // The rank, the row and the bin are side by side, so the arrow keys reach each of them.
        var x = Kit.Text(origin.X + 8f * s, line, index == 0 ? "From rank 1" : "From rank", PlannerTheme.Muted);
        if (index > 0)
        {
            ImGui.SetCursorScreenPos(new Vector2(x + 7f * s, frame));
            ImGui.SetNextItemWidth(40f * s);
            var from = step.From;
            // The open row has the color of a field, so its own field needs another one.
            if (open) ImGui.PushStyleColor(ImGuiCol.FrameBg, PlannerTheme.Window);
            var typed = ImGui.InputInt($"##build-from-{index}", ref from);
            if (open) ImGui.PopStyleColor();
            if (typed)
            {
                BuildSteps.Move(this.draftBuilds, index, from, maximum);
                BuildsEdited();
            }
            var (low, high) = BuildSteps.Room(this.draftBuilds, index, maximum);
            PlannerUi.Tooltip(low == high ? $"Only rank {low} is free between the other changes" : $"{low} to {high}, between the changes around it");
        }
        var rowMin = new Vector2(tiles - 8f * s, origin.Y);
        if (Kit.Hit($"##build-row-{index}", rowMin, new Vector2(close - 4f * s, origin.Y + height) - rowMin)) ToggleBuild(index);
        var hovered = ImGui.IsItemHovered();
        Kit.Focus(rowMin, new Vector2(close - 4f * s, origin.Y + height));
        PlannerUi.Tooltip($"{BuildParts(step.Code)}\nClick to {(open ? "close" : "choose other parts")}");
        if (index > 0)
        {
            ImGui.SetCursorScreenPos(new Vector2(close, frame));
            if (Kit.IconButton($"build-remove-{index}", FontAwesomeIcon.Times, $"Remove this change. {this.draftBuilds[index - 1].Code} then stays on.", PlannerTheme.WithAlpha(PlannerTheme.Muted, .7f))) this.removedBuild = index;
        }

        var slots = BuildSteps.Slots(step.Code);
        var before = index > 0 ? BuildSteps.Slots(this.draftBuilds[index - 1].Code) : null;
        var fitted = before is null ? [] : slots.Except(before).ToArray();
        x = DrawBuildTiles(tiles, origin.Y + height / 2, slots, fitted) + 14f * s;
        var valid = SubmarineParts.IsProfileCode(step.Code);
        Kit.Icon(new Vector2(close - 18f * s, origin.Y + height / 2), open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight,
            hovered || open ? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Muted, .35f));
        var count = reach.Submarines.Count(submarine => submarine.Rank >= step.From && submarine.Rank <= BuildSteps.End(this.draftBuilds, index, maximum));
        var number = step.From > maximum ? $"above rank {maximum}" : count == 0 ? "" : $"{Kit.Count(count, "submarine")} here";
        Kit.TextRight(close - 34f * s, line, number, Kit.Faint);
        var say = !valid ? "This code is not valid. Pick its parts"
            : index == 0 ? BuildParts(step.Code)
            : fitted.Length == 0 ? "Same as before. Pick the parts to change" : $"Fit {string.Join(", ", fitted.Select(SubmarineParts.Name))}";
        Kit.Text(x, line, Kit.Fit(say, close - 48f * s - Kit.W(number) - x), !valid ? PlannerTheme.Amber : fitted.Length > 0 ? PlannerTheme.Text : PlannerTheme.Muted);

        var bottom = origin.Y + height;
        if (open) bottom = DrawBuildChoices(index, slots, reach, maximum, tiles, right - 8f * s, bottom + 2f * s) + 8f * s;
        draw.ChannelsSetCurrent(0);
        if (open)
        {
            Kit.Fill(origin, new Vector2(right, bottom), PlannerTheme.Panel, 6);
            Kit.Fill(origin, new Vector2(right, origin.Y + height), PlannerTheme.Input, 6);
        }
        else
        {
            if (hovered) Kit.Fill(origin, new Vector2(right, bottom), PlannerTheme.Panel, 6);
            else Kit.Rule(origin.X + 8f * s, right, bottom, .38f);
        }
        draw.ChannelsMerge();
        ImGui.SetCursorScreenPos(new Vector2(origin.X, bottom));
        ImGui.Dummy(new Vector2(1, 0));
        if (open && this.revealBuild)
        {
            if (bottom > ImGui.GetWindowPos().Y + ImGui.GetWindowHeight()) ImGui.SetScrollHereY(1);
            this.revealBuild = false;
        }
        ImGui.SetCursorScreenPos(new Vector2(origin.X, bottom));
        // After everything about this row is drawn, because the rows below move up.
        if (this.removedBuild != index) return;
        this.removedBuild = null;
        this.openBuild = null;
        BuildSteps.Remove(this.draftBuilds, index);
        BuildsEdited();
    }

    private int? removedBuild;
    private bool revealBuild;

    private void ToggleBuild(int index)
    {
        this.openBuild = this.openBuild == index ? null : index;
        this.revealBuild = true;
    }

    private float DrawBuildChoices(int index, int[] slots, SettingsReach reach, int maximum, float left, float right, float y)
    {
        var s = Kit.S;
        var step = this.draftBuilds[index];
        if (DrawPartChoices($"profile-{index}", slots, plainOnly: true, strong: true, left, right, ref y) is { } picked)
            SetCode(BuildSteps.With(step.Code, picked.Place, SubmarineParts.TypeOf(picked.Part).Type));

        // What is fitted at these ranks already is the most likely wish, so it is one click away.
        var x = left;
        foreach (var (code, count) in reach.Fitted(step.From, BuildSteps.End(this.draftBuilds, index, maximum)).Where(item => item.Code != step.Code).Take(3))
        {
            var label = $"Use {code}, like {Kit.Count(count, "submarine")} here";
            if (x > left && x + Kit.W(label) > right)
            {
                x = left;
                y += Kit.Line + 7f * s;
            }
            ImGui.SetCursorScreenPos(new Vector2(x, y));
            if (Kit.Link($"profile-{index}-{code}", label)) SetCode(code);
            x += Kit.W(label) + 18f * s;
        }
        return x > left ? y + Kit.Line + 4f * s : y;

        void SetCode(string code)
        {
            this.draftBuilds[index] = this.draftBuilds[index] with { Code = code };
            BuildsEdited();
        }
    }

    /// <summary>"Shark hull, Shark stern, Unkiu bow, Whale bridge"</summary>
    private static string BuildParts(string code) => string.Join(", ", BuildSteps.Slots(code).Select(id => id == 0 ? "no such part" : SubmarineParts.Name(id)));
}
