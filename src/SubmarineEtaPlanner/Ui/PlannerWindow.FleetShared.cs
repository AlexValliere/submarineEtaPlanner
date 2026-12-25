using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private EtaPlannerSnapshot? EnsureFleetSnapshot()
    {
        var dependency = this.getSubmarineTrackerState();
        if (!dependency.IsAvailable)
        {
            // Submarines from an earlier session are only out of reach, so that player needs no first steps.
            var remembered = !TrackingHelp.WasRead(this.snapshot) && TrackingHelp.HadSubmarines(this.configuration.PartWatchlist);
            if (!remembered)
            {
                // Without any FC the page says how to get one, and Submarine Tracker is the first step there.
                if (this.snapshot is null) DrawFirstSteps([]);
                if (this.snapshot is null || this.snapshot.FreeCompanies.Count == 0 && !ShowsBalances) return this.snapshot;
            }
            PlannerUi.Callout("fleet-dependency", FontAwesomeIcon.ExclamationTriangle,
                dependency.IsInstalled ? "Submarine Tracker is disabled" : "Submarine Tracker is required",
                remembered ? $"The planner reads your submarines from it. {(dependency.IsInstalled ? "Turn it on" : "Install it")} to see them again."
                    : "Install or enable Submarine Tracker to refresh fleet data. Existing results remain visible.", PlannerUi.Amber);
            if (ImGui.Button(dependency.IsInstalled ? "Open installed plugins" : "Find Submarine Tracker"))
                this.openSubmarineTrackerInstaller(dependency.IsInstalled);
            return remembered && !ShowsBalances ? null : this.snapshot;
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
            if (!retained)
            {
                if (this.currentPage is PlannerPage.Operations or PlannerPage.FcSetup) DrawWatchlistShortcut();
                return null;
            }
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

    private readonly FleetProjectionCache fleetProjectionCache = new();

    private IReadOnlyList<FcOperationalProjection> CreateProjections(EtaPlannerSnapshot currentSnapshot, DateTimeOffset now)
    {
        var visibleFreeCompanies = VisibleFreeCompanies(currentSnapshot);
#if PLANNER_DEV
        this.drawFleetCount = visibleFreeCompanies.Length;
#endif
        this.fuelPresentationCache.Retain(visibleFreeCompanies.Select(fc => fc.FcIdKey).ToHashSet());
        return visibleFreeCompanies.Select(fc => this.fleetProjectionCache.Get(currentSnapshot, fc,
            this.configuration.GetFcPreferences(fc.FcIdKey), this.configuration.Settings, this.catalog, now)).ToArray();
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
            "Choose which tracked free companies should appear in the planner from FC setup.",
            PlannerUi.Muted);
        if (ImGui.Button("Manage FC visibility"))
            this.currentPage = PlannerPage.FcSetup;
        return true;
    }

    private bool DrawNoTrackedFreeCompanies(EtaPlannerSnapshot currentSnapshot)
    {
        if (currentSnapshot.FreeCompanies.Count > 0)
            return false;
        DrawFirstSteps(currentSnapshot.Warnings.Distinct());
        return true;
    }

    // Wallets are recorded without SubmarineTracker, so this view has something to show before the first FC.
    private bool ShowsBalances => this.currentPage == PlannerPage.Income && this.configuration.IncomeDisplayMode == IncomeDisplayMode.Balances;

    private void DrawDataSourceShortcut()
    {
        if (ImGui.Button("Open data source settings"))
            OpenSettings(SettingsView.Advanced);
    }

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
}
