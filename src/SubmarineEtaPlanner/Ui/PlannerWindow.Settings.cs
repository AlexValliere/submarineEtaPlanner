using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>What applies to every FC. Nothing here changes until it is saved, and the bar at the bottom names what would.</summary>
public sealed partial class PlannerWindow
{
    private enum SettingsView { Forecast, Builds, Advanced }

    private const float SettingsFieldX = 150f;
    private static readonly EtaSettings StandardSettings = EtaSettings.CreateDefault();

    private SettingsView settingsView;
    private EtaSettings draftSettings;
    private List<BuildStep> draftBuilds;
    private IReadOnlyList<SettingsChange> settingsChanges = [];
    private bool settingsAreStandard;
    private bool resetSettingsScroll;
    // Settings where "Own" was picked while the value still matches one of the buttons.
    private readonly HashSet<string> ownValues = [];

    private bool SettingsDirty => this.settingsChanges.Count > 0;

    [MemberNotNull(nameof(draftSettings), nameof(draftBuilds))]
    private void LoadSettingsDraft(EtaSettings settings)
    {
        this.draftSettings = settings.DeepClone();
        this.draftBuilds = BuildSteps.Read(settings.BuildProfile);
        this.openBuild = null;
        this.ownValues.Clear();
        SettingsEdited();
    }

    /// <summary>Call after every edit. Putting a value back by hand leaves nothing to save.</summary>
    private void SettingsEdited()
    {
        this.settingsChanges = SettingsText.Changes(this.configuration.Settings, this.draftSettings);
        this.settingsAreStandard = SettingsText.Changes(this.draftSettings, StandardSettings).Count == 0;
    }

    private void OpenSettings(SettingsView view)
    {
        this.settingsView = view;
        this.resetSettingsScroll = true;
        OpenSettings();
    }

    private void SaveSettingsDraft()
    {
        var before = this.configuration.Settings;
        this.configuration.Settings = this.draftSettings.DeepClone();
        LoadSettingsDraft(this.configuration.Settings);
        this.saveConfiguration();
        if (SettingsText.NeedsForecast(before, this.configuration.Settings)) RefreshForSavedSettings(ForecastRefreshMode.Full);
    }

    private void DrawSettingsPage()
    {
        var s = Kit.S;
        DrawSettingsControls();
#if PLANNER_DEV
        this.drawFleetCount = this.snapshot?.FreeCompanies.Count(fc => this.configuration.IsFcVisible(fc.FcIdKey)) ?? 0;
#endif
        ImGui.Dummy(new Vector2(1, 0));
        // The bar comes with the first change and leaves with the last, so seeing it is the message.
        if (ImGui.BeginChild($"settings-{this.settingsView}", new Vector2(-1, SettingsDirty ? -54f * s : -1), false, ImGuiWindowFlags.NavFlattened))
        {
            if (this.resetSettingsScroll) ImGui.SetScrollY(0);
            this.resetSettingsScroll = false;
            var reach = SettingsReach.Of(this.snapshot?.FreeCompanies ?? [], this.configuration.FreeCompanyPreferences, FcStrategyLabels);
            if (this.settingsView == SettingsView.Forecast) DrawForecastSettings(this.draftSettings, reach);
            else if (this.settingsView == SettingsView.Builds) DrawBuildSettings(this.draftSettings, reach);
            else DrawAdvancedSettings(this.draftSettings);
            ImGui.Dummy(new Vector2(0, 10f * s));
        }
        ImGui.EndChild();
        if (!SettingsDirty) return;
        var forecasts = SettingsText.NeedsForecast(this.configuration.Settings, this.draftSettings);
        if (DrawSaveBar("settings", SettingsText.Summaries(this.settingsChanges), string.Join("\n", this.settingsChanges.Select(change => char.ToUpperInvariant(change.Name[0]) + change.ToString()[1..])),
                forecasts ? "Every forecast is calculated again." : "Forecasts stay as they are.") is not { } save) return;
        if (save) SaveSettingsDraft();
        else LoadSettingsDraft(this.configuration.Settings);
    }

    private void DrawSettingsControls()
    {
        var s = Kit.S;
        ImGui.SameLine(0, 18f * s);
        this.settingsView = (SettingsView)Kit.Segments("settings-view", (int)this.settingsView, "Forecast", "Builds", "Advanced");
        if (this.settingsAreStandard) return;
        const string reset = "Reset everything";
        ImGui.SameLine();
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), ImGui.GetWindowWidth() - Kit.W(reset) - 6f * s));
        if (Kit.Link("settings-reset", reset, height: ImGui.GetFrameHeight())) LoadStandardSettings();
        PlannerUi.Tooltip("Load the default of every setting, in all three views. You see what would change before anything is saved.");
    }

    private void LoadStandardSettings()
    {
        this.draftSettings = StandardSettings.DeepClone();
        this.draftBuilds = BuildSteps.Read(this.draftSettings.BuildProfile);
        this.openBuild = null;
        this.ownValues.Clear();
        SettingsEdited();
    }

    private static void SettingsField(string label, string? help = null) => SetupField(label, help, SettingsFieldX);
    private static void SettingsNote(string text, Vector4 color) => SetupNote(text, color, SettingsFieldX);

    /// <summary>Only there when a setting is not at its default, so it marks those as well.</summary>
    private static bool DrawDefaultLink(string id, string value, bool differs)
    {
        if (!differs) return false;
        var label = $"Default: {value}";
        AfterSetupNote(Kit.W(label), SettingsFieldX);
        return Kit.Link($"default-{id}", label, height: ImGui.GetFrameHeight());
    }

    /// <returns>The option that was picked, or null while the setting stays as it is.</returns>
    private static int? DrawChoice(string id, string label, string help, int current, string[] options, int standard = 0)
    {
        SettingsField(label, help);
        var picked = Kit.Segments($"settings-{id}", current, options);
        if (DrawDefaultLink(id, SettingsText.InSentence(options[standard]), current != standard)) picked = standard;
        return picked == current ? null : picked;
    }

    /// <summary>Names the FCs a setting does not reach. The link opens the first of them.</summary>
    private void DrawOwnSettings(string id, IReadOnlyList<OwnSetting> own, string what, PlannerPage page = PlannerPage.FcSetup, float column = SettingsFieldX)
    {
        if (own.Count == 0) return;
        ImGui.SetCursorPosX(column * Kit.S);
        var text = SettingsReach.Say(own, what);
        var width = ImGui.GetContentRegionAvail().X - 8f * Kit.S;
        if (Kit.Link($"settings-own-{id}", Kit.Fit(text, width)))
        {
            if (page == PlannerPage.Parts) OpenPartsWatchlist();
            else RequestFcNavigation(own[0].FcId, page);
        }
        if (!ImGui.IsItemHovered()) return;
        PlannerUi.BeginTooltip(280f * Kit.S);
        foreach (var item in own.Take(12)) PlannerUi.WrappedText($"{item.Tag}: {item.Value}");
        if (own.Count > 12) PlannerUi.WrappedText($"and {own.Count - 12} more", PlannerTheme.Muted);
        PlannerUi.WrappedText(page == PlannerPage.Parts ? "Click to see them in Parts." : $"Click to open {own[0].Tag} in FC setup.", PlannerTheme.Muted);
        PlannerUi.EndTooltip();
    }

    /// <summary>The usual values as buttons, and a number for everything else.</summary>
    private bool DrawPreset(string id, ref int value, int[] presets, string[] labels, int first, int low, int high, string unit)
    {
        var known = Array.IndexOf(presets, value);
        var own = known < 0 || this.ownValues.Contains(id);
        var picked = Kit.Segments($"settings-{id}", own ? presets.Length : known, [.. labels, "Own"]);
        var before = value;
        if (picked < presets.Length)
        {
            this.ownValues.Remove(id);
            value = presets[picked];
        }
        else
        {
            // Without a number to start from there is nothing to adjust.
            if (!own && value < low) value = first;
            this.ownValues.Add(id);
            AfterSetupNote(90f * Kit.S + Kit.W(unit) + 8f * Kit.S, SettingsFieldX);
            ImGui.SetNextItemWidth(90f * Kit.S);
            if (ImGui.InputInt($"{unit}##settings-{id}-own", ref value)) value = Math.Clamp(value, low, high);
        }
        return value != before;
    }

    /// <summary>Text that says less until it fits, and the two ways out.</summary>
    /// <returns>True to save, false to discard, null while neither was pressed.</returns>
    private static bool? DrawSaveBar(string id, IEnumerable<string> texts, string? detail, string saveHelp)
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos() + new Vector2(0, 2f * s);
        var size = new Vector2(ImGui.GetContentRegionAvail().X, 46f * s);
        Kit.Fill(origin, origin + size, PlannerTheme.Input, 7);
        var pad = ImGui.GetStyle().FramePadding.X * 2;
        var save = Kit.W("Save") + pad + 18f * s;
        var discard = Kit.W("Discard") + pad;
        var frame = origin.Y + (size.Y - ImGui.GetFrameHeight()) / 2;
        var saveX = origin.X + size.X - save - 10f * s;
        var discardX = saveX - discard - 8f * s;
        var text = new Vector2(origin.X + 14f * s, origin.Y + (size.Y - Kit.Line) / 2);
        var room = discardX - text.X - 10f * s;
        var all = texts.ToArray();
        Kit.Text(text.X, text.Y, Kit.Fit(all.FirstOrDefault(item => Kit.W(item) <= room) ?? all[^1], room), PlannerTheme.Text);
        if (detail is not null && Kit.Pointed(origin, new Vector2(discardX, origin.Y + size.Y)))
        {
            PlannerUi.BeginTooltip(420f * s);
            PlannerUi.WrappedText(detail);
            PlannerUi.EndTooltip();
        }
        bool? choice = null;
        ImGui.SetCursorScreenPos(new Vector2(discardX, frame));
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        if (ImGui.Button($"Discard##{id}-discard")) choice = false;
        ImGui.PopStyleColor();
        ImGui.SetCursorScreenPos(new Vector2(saveX, frame));
        using (PlannerTheme.PrimaryButton())
            if (ImGui.Button($"Save##{id}-save", new Vector2(save, 0))) choice = true;
        PlannerUi.Tooltip(saveHelp);
        return choice;
    }
}
