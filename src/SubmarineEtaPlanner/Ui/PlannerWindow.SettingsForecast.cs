using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private static readonly int[] VoyagePresets = [0, 24, 36, 48];
    private static readonly string[] VoyagePresetLabels = ["Any", "24h", "36h", "48h"];
    private static readonly int[] DelayPresets = [0, 60, 120, 240, 480];
    private static readonly string[] DelayPresetLabels = ["At once", "1h", "2h", "4h", "8h"];

    private void DrawForecastSettings(EtaSettings draft, SettingsReach reach)
    {
        var s = Kit.S;
        SetupSection("Leveling", "For every FC without its own values in FC setup");
        DrawTargetRank(draft, reach);
        DrawStrategySettings(draft, reach);

        ImGui.Dummy(new Vector2(0, 4f * s));
        // A line on another page led here. In a small window the section starts below the edge.
        if (this.revealResendDelay) ImGui.SetScrollHereY(0);
        this.revealResendDelay = false;
        SetupSection("What forecasts assume");
        SettingsField("Resend after", "How long a submarine usually waits for you before you send it again. Leveling dates, fuel and projected income all count it. " +
            "After a week or two of returns, this also shows how long you really take.");
        var delay = draft.CollectionDelayMinutes;
        if (DrawPreset("delay", ref delay, DelayPresets, DelayPresetLabels, 30, 0, int.MaxValue, "minutes")) SetDelay(delay);
        if (DrawDefaultLink("delay", SettingsText.Delay(StandardSettings.CollectionDelayMinutes), draft.CollectionDelayMinutes != StandardSettings.CollectionDelayMinutes))
        {
            this.ownValues.Remove("delay");
            SetDelay(StandardSettings.CollectionDelayMinutes);
        }
        if (DrawUsualResend(draft.CollectionDelayMinutes) is { } usual)
        {
            this.ownValues.Remove("delay");
            SetDelay(usual);
        }
        DrawOwnSettings("delay", reach.Delays, "delay for fuel and income");

        SettingsField("Unlock chance", "How often one visit discovers the next sector. Square Enix does not publish it, so 33% is what the community measured. " +
            "It moves leveling dates and how far apart the early and late ones are, and the chances on Unlocks.");
        var chance = (float)(draft.UnlockSuccessProbability * 100);
        ImGui.SetNextItemWidth(220f * s);
        if (ImGui.SliderFloat("##settings-chance", ref chance, 1f, 100f, "%.0f%%", ImGuiSliderFlags.AlwaysClamp)) SetChance(Math.Round(chance) / 100);
        var visits = SettingsText.Visits(draft.UnlockSuccessProbability);
        AfterSetupNote(Kit.W(visits), SettingsFieldX);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PlannerTheme.Muted, visits);
        if (DrawDefaultLink("chance", SettingsText.Percent(StandardSettings.UnlockSuccessProbability), SettingsText.Percent(draft.UnlockSuccessProbability) != SettingsText.Percent(StandardSettings.UnlockSuccessProbability)))
            SetChance(StandardSettings.UnlockSuccessProbability);

        void SetDelay(int minutes)
        {
            draft.CollectionDelayMinutes = minutes;
            SettingsEdited();
        }
        void SetChance(double value)
        {
            draft.UnlockSuccessProbability = Math.Clamp(value, .01, 1);
            SettingsEdited();
        }
    }

    private void DrawTargetRank(EtaSettings draft, SettingsReach reach)
    {
        var s = Kit.S;
        var maximum = Math.Max(2, this.catalog.MaximumRank);
        SettingsField("Target rank", "Submarines level until this rank, then they farm. Type a rank, or drag the line below.");
        var target = draft.TargetRank;
        ImGui.SetNextItemWidth(90f * s);
        if (ImGui.InputInt("##settings-target", ref target)) SetTarget(target);
        if (DrawDefaultLink("target", StandardSettings.TargetRank.ToString(), draft.TargetRank != StandardSettings.TargetRank)) SetTarget(StandardSettings.TargetRank);

        if (reach.Following.Length > 0)
        {
            var axis = RankAxis.Here(maximum);
            var saved = this.configuration.Settings.TargetRank;
            var top = ImGui.GetCursorScreenPos().Y;
            var stems = top + Kit.Line + 4f * s;
            var track = stems + RankColumnHeight * s + 7f * s;
            var bottom = track + 9f * s + Kit.Line;
            Kit.HitBeneath("##settings-target-line", new Vector2(axis.Left - 8f * s, top), new Vector2(axis.Right - axis.Left + 16f * s, bottom - top));
            if (ImGui.IsItemHovered() || ImGui.IsItemActive()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            if (ImGui.IsItemActive()) SetTarget(axis.Rank(ImGui.GetMousePos().X));
            else if (ImGui.IsItemHovered())
            {
                var rank = axis.Rank(ImGui.GetMousePos().X);
                var here = reach.Following.Count(item => item == rank);
                PlannerUi.Tooltip($"Rank {rank}{(here > 0 ? $", {Kit.Count(here, "submarine")}" : "")}\nClick or drag to set the target rank");
            }

            var x = axis.X(draft.TargetRank);
            Kit.Fill(new Vector2(axis.Left, track - 2.5f * s), new Vector2(axis.Right, track + 2.5f * s), PlannerTheme.WithAlpha(PlannerTheme.Muted, .16f), 2.5f);
            Kit.Fill(new Vector2(axis.Left, track - 2.5f * s), new Vector2(Math.Max(axis.Left + 5f * s, x), track + 2.5f * s), PlannerTheme.WithAlpha(PlannerTheme.Teal, .7f), 2.5f);
            var (low, high) = (Math.Min(saved, draft.TargetRank), Math.Max(saved, draft.TargetRank));
            DrawRankColumns(axis, reach.Following, track - 7f * s, rank => rank >= low && rank < high ? PlannerTheme.Amber
                : rank < draft.TargetRank ? PlannerTheme.Text : PlannerTheme.WithAlpha(PlannerTheme.Muted, .55f));
            DrawRankLabels(axis, track + 8f * s);

            // The same ring marks the target on the Leveling page.
            Kit.Draw.AddLine(new Vector2(x, top), new Vector2(x, track), Kit.U(PlannerTheme.Teal), 1.5f * s);
            Kit.Draw.AddCircleFilled(new Vector2(x, track), 7f * s, Kit.U(PlannerTheme.Window with { W = 1 }), 20);
            Kit.Draw.AddCircle(new Vector2(x, track), 4.6f * s, Kit.U(PlannerTheme.Teal), 20, 2f * s);
            var leveling = reach.LevelingAt(draft.TargetRank);
            var (below, above) = ($"{leveling} leveling", $"{reach.Following.Length - leveling} farming");
            if (x - Kit.W(below) - 9f * s > axis.Left - 8f * s) Kit.TextRight(x - 9f * s, top, below, PlannerTheme.Text);
            if (x + Kit.W(above) + 9f * s < axis.Right + 8f * s) Kit.Text(x + 9f * s, top, above, PlannerTheme.Muted);
            ImGui.SetCursorScreenPos(new Vector2(axis.Left, bottom + 2f * s));
            ImGui.Dummy(Vector2.One);
            if (reach.Moved(saved, draft.TargetRank) is { } moved) SettingsNote(moved, PlannerTheme.Amber);
            if (reach.FixedRoles > 0)
                SettingsNote($"{Kit.Count(reach.FixedRoles, "more submarine")} {(reach.FixedRoles == 1 ? "keeps the role" : "keep the roles")} set in FC setup, at any rank.", PlannerTheme.Muted);
        }
        DrawOwnSettings("target", reach.Targets, "target rank");

        void SetTarget(int rank)
        {
            draft.TargetRank = Math.Clamp(rank, 1, maximum);
            SettingsEdited();
        }
    }

    private void DrawStrategySettings(EtaSettings draft, SettingsReach reach)
    {
        if (DrawChoice("model", "Strategy", "How routes are chosen until the target rank. Recommended suits most fleets. Custom lets you decide each part of it, and forecasts then use your own builds.",
                (int)draft.EtaModel, SettingsText.Models) is { } model)
        {
            // Each strategy has its own limit in the saved settings. It is one setting here, so it stays when the strategy changes.
            var limit = draft.GetEffectiveDurationLimitHours();
            draft.EtaModel = (EtaModel)model;
            SetVoyage(limit);
        }
        if (draft.EtaModel == EtaModel.PracticalLeveling)
            SettingsNote("Unlocks the main leveling routes, then takes the ones with the most EXP per hour.", PlannerTheme.Muted);
        else DrawCustomStrategy(draft);
        DrawOwnSettings("strategy", reach.Strategies, "strategy");

        if (SettingsText.UsesSlots(draft) && DrawChoice("slots", "Submarine slots", "An FC starts with one submarine and discovers the other three slots on voyages. First means those voyages come before any other.",
                draft.PrioritizeSubSlots ? 0 : 1, SettingsText.Slots) is { } slots)
        {
            draft.PrioritizeSubSlots = slots == 0;
            SettingsEdited();
        }

        SettingsField("Longest voyage", "Leveling keeps to routes that are back within this time. A short limit costs levels, because the routes with the most EXP per hour often take 30 to 45 hours. " +
            "Farming routes are the ones you choose, at any length.");
        var hours = draft.GetEffectiveDurationLimitHours();
        if (DrawPreset("voyage", ref hours, VoyagePresets, VoyagePresetLabels, 42, 1, 168, "hours")) SetVoyage(hours);
        if (DrawDefaultLink("voyage", SettingsText.Voyage(0), draft.DurationLimitHours != 0 || draft.PracticalMaxVoyageHours != 0))
        {
            this.ownValues.Remove("voyage");
            SetVoyage(0);
        }
        // Older versions kept a limit for each strategy, and an FC with its own strategy still follows the other one.
        if (draft.PracticalMaxVoyageHours != draft.DurationLimitHours)
            SettingsNote(draft.EtaModel == EtaModel.PracticalLeveling
                ? $"FCs on a custom strategy still use {SettingsText.Voyage(draft.DurationLimitHours)}. Another choice here changes both."
                : $"FCs on the recommended strategy still use {SettingsText.Voyage(draft.PracticalMaxVoyageHours)}. Another choice here changes both.", PlannerTheme.Muted);

        if (SettingsText.UsesUnlockVoyages(draft))
        {
            if (DrawChoice("unlock-voyages", "Voyages that unlock", "Some new sectors are too far for a short limit. May take longer lets a voyage that unlocks one of them go over it, and every other voyage keeps to the limit. " +
                    "Keep the limit leaves them closed until a submarine is fast enough, and with them every sector and map behind them.",
                    draft.AllowLongerUnlockVoyages ? 0 : 1, SettingsText.UnlockVoyages) is { } unlocking)
            {
                draft.AllowLongerUnlockVoyages = unlocking == 0;
                SettingsEdited();
            }
            if (LimitCost(draft) is { Text: { } cost } far)
            {
                SettingsNote(cost, draft.AllowLongerUnlockVoyages ? PlannerTheme.Muted : PlannerTheme.Amber);
                PlannerUi.Tooltip(far.Sectors);
            }
        }

        void SetVoyage(int limit)
        {
            draft.DurationLimitHours = draft.PracticalMaxVoyageHours = limit;
            SettingsEdited();
        }
    }

    private (string Asked, string? Text, string Sectors) limitCost = ("", null, "");

    /// <summary>What the limit costs until the target rank, kept until a setting it depends on changes.</summary>
    private (string Asked, string? Text, string Sectors) LimitCost(EtaSettings draft)
    {
        var limit = draft.GetEffectiveDurationLimitHours();
        var builds = draft.EtaModel == EtaModel.PracticalLeveling ? "" : string.Join(' ', draft.BuildProfile.Select(step => $"{step.MinRank}-{step.MaxRank} {step.BuildCode}"));
        var asked = $"{limit} {draft.TargetRank} {draft.EtaModel} {draft.GetEffectiveRouteGoal()} {draft.PrioritizeSubSlots} {draft.AllowLongerUnlockVoyages} {builds}";
        if (this.limitCost.Asked == asked) return this.limitCost;
        var over = LimitReach.Find(this.catalog, draft);
        return this.limitCost = (asked, LimitReach.Text(over, draft), LimitReach.Details(over, draft, FormatPoint));
    }

    private void DrawCustomStrategy(EtaSettings draft)
    {
        var goals = SettingsText.Goals;
        if (DrawChoice("goal", "Unlock first", "What voyages aim for before they only level. Leveling routes are the sectors the best leveling routes go through.",
                Math.Max(0, Array.FindIndex(goals, item => item.Goal == draft.RouteGoal)), [.. goals.Select(item => item.Label)],
                Array.FindIndex(goals, item => item.Goal == StandardSettings.RouteGoal)) is { } goal)
        {
            draft.RouteGoal = goals[goal].Goal;
            SettingsEdited();
        }
        if (DrawChoice("ranking", "Best route by", "EXP per hour is best if you send submarines again soon after they are back. EXP per voyage prefers long routes, for when you visit less often.",
                draft.OptimizeExpPerHour ? 0 : 1, SettingsText.Rankings) is { } ranking)
        {
            draft.OptimizeExpPerHour = ranking == 0;
            SettingsEdited();
        }
        if (DrawChoice("exp", "EXP", "Average counts the bonus EXP a voyage usually brings. Guaranteed counts only what every voyage brings, so its dates are later.",
                draft.ExpMode == ExpMode.Average ? 0 : 1, SettingsText.ExpEstimates) is { } exp)
        {
            draft.ExpMode = exp == 0 ? ExpMode.Average : ExpMode.Guaranteed;
            SettingsEdited();
        }
    }

    private const float RankColumnHeight = 36f;

    private readonly record struct RankAxis(float Left, float Right, int Maximum)
    {
        internal float Step => (Right - Left) / (Maximum - 1);
        internal float X(int rank) => Left + (Math.Clamp(rank, 1, Maximum) - 1) * Step;
        internal int Rank(float x) => Math.Clamp((int)MathF.Round((x - Left) / Step) + 1, 1, Maximum);

        /// <summary>Across the value column, from the cursor's line down.</summary>
        internal static RankAxis Here(int maximum)
        {
            var window = ImGui.GetWindowPos().X;
            return new(window + (SettingsFieldX + 4f) * Kit.S, window + ImGui.GetWindowContentRegionMax().X - 16f * Kit.S, maximum);
        }
    }

    /// <summary>One block for each submarine, stacked over its rank. Crowded ranks shrink the blocks for all of them.</summary>
    private static void DrawRankColumns(RankAxis axis, IReadOnlyCollection<int> ranks, float bottom, Func<int, Vector4> color)
    {
        var s = Kit.S;
        var groups = ranks.GroupBy(rank => rank).ToArray();
        if (groups.Length == 0) return;
        var unit = Math.Min(6.5f * s, RankColumnHeight * s / groups.Max(group => group.Count()));
        var gap = unit >= 4f * s ? 1.5f * s : 0;
        var half = Math.Clamp(axis.Step * .4f, 1f * s, 2.75f * s);
        foreach (var group in groups)
        {
            var x = axis.X(group.Key);
            var ink = color(group.Key);
            if (gap == 0) Kit.Fill(new Vector2(x - half, bottom - unit * group.Count()), new Vector2(x + half, bottom), ink, 1);
            else
                for (var index = 0; index < group.Count(); index++)
                    Kit.Fill(new Vector2(x - half, bottom - unit * (index + 1) + gap), new Vector2(x + half, bottom - unit * index), ink, 1);
        }
    }

    private static void DrawRankLabels(RankAxis axis, float y)
    {
        var last = axis.X(axis.Maximum) - Kit.W(axis.Maximum.ToString()) - 12f * Kit.S;
        Kit.Text(axis.Left - 2f * Kit.S, y, "1", Kit.Faint);
        for (var rank = 25; rank < axis.Maximum; rank += 25)
            if (axis.X(rank) + Kit.W(rank.ToString()) / 2 < last) Kit.TextCenter(axis.X(rank), y, rank.ToString(), Kit.Faint);
        Kit.TextRight(axis.Right + 2f * Kit.S, y, axis.Maximum.ToString(), Kit.Faint);
    }
}
