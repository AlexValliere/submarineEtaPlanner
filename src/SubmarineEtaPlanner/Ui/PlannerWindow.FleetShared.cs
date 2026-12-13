using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private string fcPickerSearch = string.Empty;

    private EtaPlannerSnapshot? EnsureFleetSnapshot()
    {
        var dependency = this.getSubmarineTrackerState();
        if (!dependency.IsAvailable)
        {
            PlannerUi.Callout("fleet-dependency", FontAwesomeIcon.ExclamationTriangle,
                dependency.IsInstalled ? "Submarine Tracker is disabled" : "Submarine Tracker is required",
                "Install or enable Submarine Tracker to refresh fleet data. Existing results remain visible.", PlannerUi.Amber);
            if (ImGui.Button(dependency.IsInstalled ? "Open installed plugins" : "Find Submarine Tracker"))
                this.openSubmarineTrackerInstaller(dependency.IsInstalled);
            return this.snapshot;
        }
        if (this.snapshot is { Status: CalculationStatus.Failed } failed && this.refreshTask is null)
        {
            var retained = failed.FreeCompanies.Count > 0;
            var message = retained
                ? $"Showing fleet data from {failed.GeneratedAtUtc.LocalDateTime:g}. "
                : string.Empty;
            PlannerUi.Callout("fleet-read-error", FontAwesomeIcon.ExclamationTriangle, "Fleet refresh failed",
                $"{message}{failed.IncompleteReason} Check the database location and refresh to retry.", PlannerUi.Amber);
            if (ImGui.Button("Retry refresh")) QueueRefresh();
            PlannerUi.SameLineIfFits("Open data source settings");
            DrawDataSourceShortcut();
            if (!retained) return null;
        }
        else if (this.refreshTask is null && !string.IsNullOrWhiteSpace(this.lastError))
            PlannerUi.Callout("fleet-error", FontAwesomeIcon.ExclamationTriangle, "Calculation notice", this.lastError, PlannerUi.Amber);
        if (this.snapshot is null && this.refreshTask is null && string.IsNullOrWhiteSpace(this.lastError))
            StartRefresh();
        if (this.snapshot is null || this.snapshot is { Status: CalculationStatus.Failed, FreeCompanies.Count: 0 })
        {
            if (this.refreshTask is null && !string.IsNullOrWhiteSpace(this.lastError)) return null;
            PlannerUi.Callout("loading-fleet-data", FontAwesomeIcon.SyncAlt, "Loading fleet data", "Reading SubmarineTracker and calculating fleet forecasts…", PlannerUi.Cyan);
            return null;
        }
        CheckForTrackerDataChanges();
        return this.snapshot;
    }

    private void DrawFleetNotices(EtaPlannerSnapshot currentSnapshot)
    {
        if (currentSnapshot.Status == CalculationStatus.Failed) return;
        // While automatic updates run, the header status reports pending tracker data; a callout
        // here would push the page down for a few seconds after every SubmarineTracker save.
        if (this.trackerDataChanged && this.refreshTask is not { IsCompleted: false } && !AutomaticRefreshEnabled)
        {
            PlannerUi.Callout("tracker-change", FontAwesomeIcon.Database, "New tracker data is available", "Refresh to synchronize ranks, returns, routes, and unlock state.", PlannerUi.Amber);
            ImGui.Spacing();
        }
        if (!currentSnapshot.IsRunning && !currentSnapshot.IsComplete)
        {
            PlannerUi.Callout("forecast-warning", FontAwesomeIcon.ExclamationTriangle, "Forecast warning", currentSnapshot.IncompleteReason ?? "One or more FC forecasts are incomplete.", PlannerUi.Amber);
            ImGui.Spacing();
        }
    }

    private IReadOnlyList<FcOperationalProjection> CreateProjections(EtaPlannerSnapshot currentSnapshot, DateTimeOffset now)
    {
        var visibleFreeCompanies = VisibleFreeCompanies(currentSnapshot);
        this.fuelPresentationCache.Retain(visibleFreeCompanies.Select(fc => fc.FcIdKey).ToHashSet());
        var results = currentSnapshot.Results.ToDictionary(result => Convert.ToHexString(result.FcId));
        var progress = currentSnapshot.FcProgress.ToDictionary(item => item.FcIdKey);
        return visibleFreeCompanies.Select(fc =>
        {
            var preferences = this.configuration.GetFcPreferences(fc.FcIdKey);
            var effective = EffectiveEtaSettingsResolver.Resolve(
                this.configuration.Settings,
                new FcSimulationOverride(preferences.TargetRankOverride, preferences.StrategyOverride),
                this.catalog.MaximumRank);
            var assignments = preferences.Submarines.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Assignment);
            var result = results.GetValueOrDefault(fc.FcIdKey);
            return FleetPresentationBuilder.Create(fc, result, effective, this.catalog, now, assignments) with
            {
                Notice = ForecastNotice.Create(progress.GetValueOrDefault(fc.FcIdKey), result,
                    currentSnapshot.Status == CalculationStatus.Failed),
            };
        }).ToArray();
    }

    private FcState[] VisibleFreeCompanies(EtaPlannerSnapshot currentSnapshot)
        => currentSnapshot.FreeCompanies
            .Where(fc => this.configuration.IsFcVisible(fc.FcIdKey))
            .ToArray();

    private bool DrawNoVisibleFreeCompanies(EtaPlannerSnapshot currentSnapshot)
    {
        if (DrawNoTrackedFreeCompanies(currentSnapshot))
            return true;
        if (VisibleFreeCompanies(currentSnapshot).Length > 0)
            return false;

        PlannerUi.Callout(
            "all-fcs-hidden",
            FontAwesomeIcon.EyeSlash,
            "All free companies are hidden",
            "Choose which tracked free companies should appear in the planner from FC Setup.",
            PlannerUi.Muted);
        if (ImGui.Button("Manage FC visibility"))
            this.currentPage = PlannerPage.FcSetup;
        return true;
    }

    // First-run state: SubmarineTracker is available but has no FC submarines recorded yet.
    private bool DrawNoTrackedFreeCompanies(EtaPlannerSnapshot currentSnapshot)
    {
        if (currentSnapshot.FreeCompanies.Count > 0)
            return false;

        PlannerUi.Callout(
            "no-tracked-fcs",
            FontAwesomeIcon.Ship,
            "No submarines tracked yet",
            "SubmarineTracker has not recorded any free company submarines. Once it does, they appear here automatically while this window is open.",
            PlannerUi.Muted);
        foreach (var warning in currentSnapshot.Warnings.Distinct())
            PlannerUi.WrappedText(warning, PlannerUi.Amber);
        PlannerUi.WrappedText("If SubmarineTracker already lists your submarines, check the database location in Settings.", PlannerUi.Muted);
        DrawDataSourceShortcut();
        return true;
    }

    private void DrawDataSourceShortcut()
    {
        if (ImGui.Button("Open data source settings"))
        {
            this.settingsSection = SettingsSection.DataSource;
            OpenSettings();
        }
    }

    private FcState? DrawFreeCompanyCombo(string id, IReadOnlyList<FcState> freeCompanies, FcState selected)
    {
        ImGui.SetNextItemWidth(Math.Min(420f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        var preview = this.configuration.IsFcVisible(selected.FcIdKey)
            ? selected.DisplayName : $"{selected.DisplayName} · Hidden";
        if (!ImGui.BeginCombo($"Free company##{id}", preview, ImGuiComboFlags.HeightLarge))
            return null;

        var opening = ImGui.IsWindowAppearing();
        if (opening)
        {
            this.fcPickerSearch = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }
        ImGui.SetNextItemWidth(-1);
        var changed = ImGui.InputTextWithHint($"##{id}-search", "Search FC, world, or submarine…", ref this.fcPickerSearch, 100);
        var search = this.fcPickerSearch.Trim();
        FcState? requested = null;
        // Scroll the options independently so the filter remains accessible in large fleets.
        var height = ImGui.GetTextLineHeightWithSpacing() * Math.Min(8, freeCompanies.Count);
        if (ImGui.BeginChild($"##{id}-choices", new Vector2(-1, height), false))
        {
            if (opening || changed) ImGui.SetScrollY(0);
            var any = false;
            foreach (var fc in freeCompanies)
            {
                if (!MatchesSearch(fc, search)) continue;
                any = true;
                var preferences = this.configuration.GetFcPreferences(fc.FcIdKey);
                var prefix = preferences.Favorite ? "★ " : string.Empty;
                var suffix = preferences.Hidden ? " · Hidden" : string.Empty;
                if (ImGui.Selectable($"{prefix}{fc.DisplayName}{suffix}##select-{fc.FcIdKey}", fc.FcIdKey == selected.FcIdKey))
                    requested = fc;
            }
            if (!any) ImGui.TextColored(PlannerUi.Muted, "No matching free companies.");
        }
        ImGui.EndChild();
        if (requested is not null) ImGui.CloseCurrentPopup();
        ImGui.EndCombo();
        return requested;
    }

    private void DrawSearch(string hint) => DrawSearch("##fleet-search", hint, ref this.fcSearch);

    private static void DrawSearch(string id, string hint, ref string search)
    {
        ImGui.SetNextItemWidth(Math.Min(290f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X * 0.38f));
        ImGui.InputTextWithHint(id, hint, ref search, 100);
    }

    private bool MatchesSearch(FcState fc) => MatchesSearch(fc, this.fcSearch);

    private static bool MatchesSearch(FcState fc, string search) => string.IsNullOrWhiteSpace(search) ||
        fc.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        fc.Submarines.Any(submarine => submarine.Name.Contains(search, StringComparison.OrdinalIgnoreCase));

    private bool IsFavorite(FcOperationalProjection projection)
        => this.configuration.GetFcPreferences(projection.State.FcIdKey).Favorite;

    private static void DrawTableText(string text, bool rightAligned = false)
    {
        ImGui.TableNextColumn();
        if (rightAligned)
        {
            var remainingWidth = ImGui.GetContentRegionAvail().X;
            var textWidth = ImGui.CalcTextSize(text).X;
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0f, remainingWidth - textWidth));
        }
        ImGui.TextUnformatted(text);
    }

    private static void DrawCurrentBuild(CurrentBuildPresentation build)
    {
        ImGui.TextUnformatted(build.Code);
        if (build.UnavailableReason is not null)
            PlannerUi.Tooltip(build.UnavailableReason);
    }

    private static string FormatIncomeDate(DateTimeOffset? value)
        => value is null ? "—" : value.Value.LocalDateTime.ToString("g");
}
