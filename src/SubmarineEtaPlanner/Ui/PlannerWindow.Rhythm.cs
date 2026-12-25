using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

/// <summary>How long submarines really wait for the player, next to what forecasts count.</summary>
public sealed partial class PlannerWindow
{
    private const int RhythmFleetsShown = 12;
    private static readonly TimeSpan RhythmLifetime = TimeSpan.FromHours(1);
    private (IReadOnlyList<FcState> Fleets, DateTimeOffset At, ResendWait[] Waits)? resendWaits;
    private (ResendWait[] Waits, int Preferences, ResendRhythm Rhythm)? resendRhythm;
    private bool revealResendDelay;

    private ResendWait[] GetResendWaits()
    {
        if (this.snapshot is not { } current) return [];
        var now = DateTimeOffset.UtcNow;
        if (this.resendWaits is { } known && ReferenceEquals(known.Fleets, current.FreeCompanies) && now >= known.At && now - known.At < RhythmLifetime) return known.Waits;
        var waits = ResendWait.Read(current.FreeCompanies, this.catalog, this.routeSelectionCatalog, now);
        this.resendWaits = (current.FreeCompanies, now, waits);
        return waits;
    }

    private ResendRhythm GetResendRhythm()
    {
        var waits = GetResendWaits();
        if (waits.Length == 0) return ResendRhythm.Unknown;
        var settings = this.configuration.Settings;
        var saved = new HashCode();
        saved.Add(settings.TargetRank);
        foreach (var (id, fleet) in this.configuration.FreeCompanyPreferences)
        {
            saved.Add((id, fleet.Hidden, fleet.TargetRankOverride));
            foreach (var (submarine, preferences) in fleet.Submarines) saved.Add((submarine, preferences.Assignment, preferences.CollectionDelayMinutes is null));
        }
        var key = saved.ToHashCode();
        if (this.resendRhythm is { } known && ReferenceEquals(known.Waits, waits) && known.Preferences == key) return known.Rhythm;
        var rhythm = ResendRhythm.Of(this.snapshot!.FreeCompanies, waits, this.configuration.FreeCompanyPreferences, settings.TargetRank, this.resendWaits!.Value.At);
        this.resendRhythm = (waits, key, rhythm);
        return rhythm;
    }

    /// <summary>Under the setting: what the player really takes, and a link that fills it in.</summary>
    /// <returns>The minutes to use, or null while no link was clicked.</returns>
    private int? DrawUsualResend(int current)
    {
        var rhythm = GetResendRhythm();
        int? picked = null;
        var lines = rhythm.Lines(current);
        foreach (var (text, minutes, group) in lines)
        {
            SettingsNote(text, PlannerTheme.Muted);
            if (ImGui.IsItemHovered()) DrawRhythmTooltip(rhythm, group);
            if (minutes is not { } usual) continue;
            var use = SettingsText.Use(usual);
            AfterSetupNote(Kit.W(use), SettingsFieldX);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() - 2f * Kit.S);
            if (Kit.Link($"settings-delay-usual-{(group == rhythm.Leveling ? "leveling" : "all")}", use, PlannerTheme.Teal)) picked = usual;
            if (ImGui.IsItemHovered()) DrawRhythmTooltip(rhythm, group);
        }
        // Two times for one setting. Without this, following the line on Leveling brings up the one on Income, and back.
        if (lines.Count > 1) SettingsNote("Leveling always uses this setting. Farmers can have their own delay in FC setup.", PlannerTheme.Muted);
        return picked;
    }

    private static void DrawRhythmTooltip(ResendRhythm rhythm, ResendGroup group)
    {
        PlannerUi.BeginTooltip(320f * Kit.S);
        PlannerUi.WrappedText(group.Habit.Evidence);
        if (rhythm.LeavesOutOwn && group != rhythm.Leveling) PlannerUi.WrappedText("Farmers with their own delay are not part of it.", PlannerTheme.Muted);
        if (group.Fleets.Count > 1)
        {
            // When they do not all fit, the ones to look at are those that differ the most.
            var shown = group.Fleets.Count <= RhythmFleetsShown ? group.Fleets
                : group.Fleets.OrderByDescending(fleet => Math.Abs(fleet.Habit.Minutes - group.Habit.Minutes)).Take(RhythmFleetsShown);
            foreach (var (fleet, habit) in shown)
                PlannerUi.WrappedText($"{fleet.FreeCompanyTag}: {SettingsText.Delay(habit.Minutes)}", PlannerTheme.Muted);
            if (group.Fleets.Count > RhythmFleetsShown) PlannerUi.WrappedText($"and {group.Fleets.Count - RhythmFleetsShown} more", PlannerTheme.Muted);
        }
        if (group.Range is not null && group != rhythm.Leveling && rhythm.Farming is not null) PlannerUi.WrappedText("In FC setup, a farmer can have its own delay.");
        PlannerUi.EndTooltip();
    }

    /// <summary>One line on a page whose numbers rest on the setting. It is only there while the setting is far from what that page's submarines do.</summary>
    /// <returns>Whether there was something to say.</returns>
    private bool DrawResendHint(string id, ResendGroup? group, string what, string who, float width)
    {
        if (group?.Hint(what, who, this.configuration.Settings.CollectionDelayMinutes) is not { } hint) return false;
        if (Kit.Link($"resend-hint-{id}", Kit.Fit(hint, width)))
        {
            OpenSettings(SettingsView.Forecast);
            this.revealResendDelay = true;
        }
        if (ImGui.IsItemHovered()) DrawRhythmTooltip(GetResendRhythm(), group);
        return true;
    }

    /// <summary>For one farmer: its own waits when there are enough, otherwise those of its FC.</summary>
    /// <param name="fromRank">Where farming starts. Leveling voyages are other routes, with other waits after them.</param>
    private (ResendHabit Habit, bool Own)? GetUsualResend(string fcIdKey, long submarineId, int fromRank)
    {
        var waits = GetResendWaits().Where(wait => wait.Rank >= fromRank && string.Equals(wait.FcIdKey, fcIdKey, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (waits.Length == 0) return null;
        var now = this.resendWaits!.Value.At;
        if (ResendHabit.Of(waits.Where(wait => wait.SubmarineId == submarineId), now) is { } own) return (own, true);
        return ResendHabit.Of(waits, now) is { } fleet ? (fleet, false) : null;
    }
}
