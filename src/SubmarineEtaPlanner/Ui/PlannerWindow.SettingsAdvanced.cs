using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.TrackerData;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private const string OwnDatabase = "database";
    private Task<(string Asked, SubmarineTrackerDataFingerprint Found)>? databaseCheck;
    private (string Asked, SubmarineTrackerDataFingerprint Found)? databaseFound;
    private DateTimeOffset nextDatabaseCheck;

    private void DrawAdvancedSettings(EtaSettings draft)
    {
        var s = Kit.S;
        // First, because the links from pages that could not read it lead here.
        SetupSection("Submarine Tracker's records");
        DrawDatabaseSetting(draft);

        ImGui.Dummy(new Vector2(0, 4f * s));
        SetupSection("Simulation");
        if (DrawChoice("simulation", "Submarines", "Together, the submarines of one FC share what they discover, as they do in game. Each on its own is quicker to calculate and usually too optimistic.",
                draft.SimulationMode == SimulationMode.Fleet ? 0 : 1, SettingsText.Simulations) is { } simulation)
            Set(() => draft.SimulationMode = simulation == 0 ? SimulationMode.Fleet : SimulationMode.OptimisticPerSub);
        if (DrawChoice("unknown", "Unknown voyage", "For a submarine that is out while Submarine Tracker does not know its route. It can be forecast from its return on, without the EXP of this voyage, or left without a date.",
                SettingsText.UnknownVoyage(draft.UnknownCurrentVoyagePolicy), SettingsText.UnknownVoyages) is { } policy)
            Set(() => draft.UnknownCurrentVoyagePolicy = policy == 0 ? UnknownCurrentVoyagePolicy.WarnAndIgnore : UnknownCurrentVoyagePolicy.BlockSimulation);

        ImGui.Dummy(new Vector2(0, 4f * s));
        SetupSection("Limits", "So that one difficult FC does not hold up the others");
        SettingsField("Time for each FC", "A forecast that takes longer stops, and the next FC is calculated. 0 means no limit.");
        var seconds = draft.CalculationTimeLimitSeconds;
        ImGui.SetNextItemWidth(90f * s);
        if (ImGui.InputInt("seconds##settings-seconds", ref seconds)) Set(() => draft.CalculationTimeLimitSeconds = Math.Clamp(seconds, 0, 300));
        if (DrawDefaultLink("seconds", SettingsText.Limit(StandardSettings.CalculationTimeLimitSeconds), draft.CalculationTimeLimitSeconds != StandardSettings.CalculationTimeLimitSeconds))
            Set(() => draft.CalculationTimeLimitSeconds = StandardSettings.CalculationTimeLimitSeconds);
        if (this.snapshot is { IsRunning: false } current && SettingsText.Timing(current.FcProgress, FcTag) is { } timing)
            SettingsNote(timing.Text, timing.OutOfTime ? PlannerTheme.Amber : PlannerTheme.Muted);

        if (DrawChoice("timeout", "When time runs out", "What an FC shows while its newest forecast could not be finished.", (int)draft.TimeoutResultBehavior, SettingsText.Timeouts) is { } behavior)
            Set(() => draft.TimeoutResultBehavior = (TimeoutResultBehavior)behavior);

        SettingsField("Voyage limit", "The most voyages simulated for one submarine. A forecast that needs more is marked as incomplete.");
        var voyages = draft.SimulationSafetyVoyageCapPerSubmarine;
        ImGui.SetNextItemWidth(90f * s);
        if (ImGui.InputInt("voyages for each submarine##settings-voyages", ref voyages)) Set(() => draft.SimulationSafetyVoyageCapPerSubmarine = Math.Clamp(voyages, 1, 5000));
        if (DrawDefaultLink("voyages", StandardSettings.SimulationSafetyVoyageCapPerSubmarine.ToString("N0"), draft.SimulationSafetyVoyageCapPerSubmarine != StandardSettings.SimulationSafetyVoyageCapPerSubmarine))
            Set(() => draft.SimulationSafetyVoyageCapPerSubmarine = StandardSettings.SimulationSafetyVoyageCapPerSubmarine);

        ImGui.Dummy(new Vector2(0, 4f * s));
        SetupSection("Leveling page");
        SettingsField("Voyage details");
        var details = draft.ShowRouteDiagnostics;
        if (ImGui.Checkbox("Show how long each voyage takes and its EXP per hour##settings-details", ref details)) Set(() => draft.ShowRouteDiagnostics = details);

        void Set(Action change)
        {
            change();
            SettingsEdited();
        }
    }

    private string FcTag(string fcId) => this.snapshot?.FreeCompanies.FirstOrDefault(fc => fc.FcIdKey == fcId)?.FreeCompanyTag ?? "?";

    private void DrawDatabaseSetting(EtaSettings draft)
    {
        var s = Kit.S;
        SettingsField("Database", "Fleets, voyages and past returns are read from this file. The planner never writes to it.");
        var own = draft.SubmarineTrackerDatabasePathOverride is not null || this.ownValues.Contains(OwnDatabase);
        var picked = Kit.Segments("settings-database", own ? 1 : 0, "Standard place", "Another file") == 1;
        if (picked != own)
        {
            if (picked)
            {
                this.ownValues.Add(OwnDatabase);
                // Looking at the standard place should not cost the path that is saved.
                SetPath(this.configuration.Settings.SubmarineTrackerDatabasePathOverride);
            }
            else
            {
                this.ownValues.Remove(OwnDatabase);
                SetPath(null);
            }
            own = picked;
        }
        if (own)
        {
            var path = draft.SubmarineTrackerDatabasePathOverride ?? "";
            ImGui.SetCursorPosX(SettingsFieldX * s);
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 8f * s);
            if (ImGui.InputTextWithHint("##settings-path", "Full path of submarine-sqlite.db", ref path, 512))
            {
                this.ownValues.Add(OwnDatabase);
                // Windows puts quotes around a path that was copied from a folder.
                var clean = path.Trim().Trim('"').Trim();
                SetPath(clean.Length == 0 ? null : clean);
            }
            if (draft.SubmarineTrackerDatabasePathOverride is null)
            {
                SettingsNote("Paste the path of the file. Until then the standard place is used.", PlannerTheme.Muted);
                return;
            }
        }
        var asked = SubmarineTrackerStateReader.ResolveDatabasePath(draft);
        if (!own)
        {
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            SettingsNote(roaming.Length > 0 && asked.StartsWith(roaming, StringComparison.OrdinalIgnoreCase) ? $"%APPDATA%{asked[roaming.Length..]}" : asked, Kit.Faint);
        }
        if (FindDatabase(asked) is not { } found) SettingsNote("Looking for the file…", PlannerTheme.Muted);
        else if (!found.Database.Exists)
            SettingsNote(own ? "There is no file at this place." : "There is no file here yet. Submarine Tracker creates it when it first sees your submarines.", PlannerTheme.Amber);
        else
        {
            var written = new DateTime(Math.Max(found.Database.LastWriteUtcTicks, found.WriteAheadLog.LastWriteUtcTicks), DateTimeKind.Utc);
            var age = DateTime.UtcNow - written;
            SettingsNote($"Found. It last changed {PlannerTime.Ago(age < TimeSpan.Zero ? TimeSpan.Zero : age)}.", PlannerTheme.Text);
        }

        void SetPath(string? path)
        {
            draft.SubmarineTrackerDatabasePathOverride = path;
            SettingsEdited();
        }
    }

    /// <summary>Looks in the background: a path to a computer that is switched off can take seconds to answer.</summary>
    private SubmarineTrackerDataFingerprint? FindDatabase(string path)
    {
        if (this.databaseCheck is { IsCompleted: true } done)
        {
            if (done.IsCompletedSuccessfully) this.databaseFound = done.Result;
            this.databaseCheck = null;
        }
        var now = DateTimeOffset.UtcNow;
        if (this.databaseCheck is null && (this.databaseFound?.Asked != path || now >= this.nextDatabaseCheck))
        {
            this.nextDatabaseCheck = now.AddSeconds(5);
            this.databaseCheck = Task.Run(() => (path, SubmarineTrackerDataFingerprint.Capture(path)));
        }
        return this.databaseFound is { } known && known.Asked == path ? known.Found : null;
    }
}
