using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.TrackerData;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow : Window
{
    private static readonly TimeSpan TrackerDataCheckInterval = TimeSpan.FromSeconds(5);
    private static readonly string[] EtaModelLabels = ["Recommended leveling", "Custom strategy"];
    // Indexed by FcStrategyPreset.
    private static readonly string[] FcStrategyLabels =
    [
        "Recommended",
        "Advanced · Immediate EXP only",
        "Advanced · Slots first, then immediate EXP",
        "Advanced · Unlock everything, then level",
    ];
    private static readonly string[] RouteGoalLabels =
    [
        "Fastest leveling only",
        "Unlock sub slots then level",
        "Unlock everything then level",
        "Unlock main leveling routes",
    ];
    private static readonly string[] UnknownVoyageLabels = ["Warn and ignore", "Block simulation", "Manual override"];
    private static readonly string[] TimeoutBehaviorLabels = ["Keep last complete", "Show partial"];
    private static readonly string[] PracticalDurationLabels = ["No cap", "24 hours", "36 hours", "48 hours", "Custom"];
    private static readonly int[] PracticalDurations = [0, 24, 36, 48, -1];

    private readonly Configuration configuration;
    private readonly PlannerTypography typography;
    private readonly Action saveConfiguration;
    private readonly EtaPlannerService plannerService;
    private readonly ISubmarineCatalog catalog;
    private readonly IRouteOperationalCatalog operationalCatalog;
    private readonly IRouteSelectionCatalog routeSelectionCatalog;
    private readonly Func<IReadOnlyList<CharacterFuelObservation>> getFuelObservations;
    private readonly Func<ObservationStorageStatus> getFuelStorageStatus;
    private readonly Action<ulong> forgetFuelObservation;
    private readonly Func<GilBalanceSnapshot> getGilBalances;
    private readonly Func<ObservationStorageStatus> getBalanceStorageStatus;
    private readonly Action<ulong> forgetWalletObservation;
    private readonly Func<SubmarineTrackerDependencyState> getSubmarineTrackerState;
    private readonly Action<bool> openSubmarineTrackerInstaller;
    private readonly HashSet<string> expandedSubmarines = [];
    private readonly ConcurrentQueue<EtaPlannerSnapshot> refreshProgress = new();
    private readonly TrackerDataSettleGate trackerDataSettleGate = new();

    private EtaPlannerSnapshot? snapshot;
    private EtaPlannerSnapshot? refreshBaseSnapshot;
    private Task<EtaPlannerSnapshot>? refreshTask;
    private CancellationTokenSource? refreshCancellation;
    private DateTimeOffset? refreshStartedAtUtc;
    private SubmarineTrackerDataFingerprint? snapshotDataFingerprint;
    private SubmarineTrackerDataFingerprint? refreshDataFingerprint;
    private DateTimeOffset nextTrackerDataCheckAtUtc = DateTimeOffset.MinValue;
    private bool trackerDataChanged;
    private ForecastRefreshMode? pendingRefreshMode;
    private string lastError = string.Empty;
    private string fcSearch = string.Empty;
    private PlannerPage currentPage = PlannerPage.Operations;
    private SettingsSection settingsSection = SettingsSection.Simulation;
    private EtaSettings draftSettings;
    private bool draftDirty;
    private bool resetDefaultsPreviewActive;

    internal PlannerWindow(
        PlannerTypography typography,
        Configuration configuration,
        Action saveConfiguration,
        EtaPlannerService plannerService,
        ISubmarineCatalog catalog,
        Func<IReadOnlyList<CharacterFuelObservation>> getFuelObservations,
        Func<ObservationStorageStatus> getFuelStorageStatus,
        Action<ulong> forgetFuelObservation,
        Func<GilBalanceSnapshot> getGilBalances,
        Func<ObservationStorageStatus> getBalanceStorageStatus,
        Action<ulong> forgetWalletObservation,
        Func<SubmarineTrackerDependencyState> getSubmarineTrackerState,
        Action<bool> openSubmarineTrackerInstaller)
        : base($"{Plugin.DisplayName}###{Plugin.InternalName}", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.typography = typography;
        this.configuration = configuration;
        this.saveConfiguration = saveConfiguration;
        this.plannerService = plannerService;
        this.catalog = catalog;
        this.operationalCatalog = catalog as IRouteOperationalCatalog ??
            throw new ArgumentException("The submarine catalog must provide route operational data.", nameof(catalog));
        this.fuelPresentationCache = new FleetFuelCache(catalog, this.operationalCatalog);
        this.routeSelectionCatalog = catalog as IRouteSelectionCatalog ??
            throw new ArgumentException("The submarine catalog must provide route selection data.", nameof(catalog));
        this.getFuelObservations = getFuelObservations ?? throw new ArgumentNullException(nameof(getFuelObservations));
        this.getFuelStorageStatus = getFuelStorageStatus;
        this.forgetFuelObservation = forgetFuelObservation ?? throw new ArgumentNullException(nameof(forgetFuelObservation));
        this.getGilBalances = getGilBalances ?? throw new ArgumentNullException(nameof(getGilBalances));
        this.getBalanceStorageStatus = getBalanceStorageStatus;
        this.forgetWalletObservation = forgetWalletObservation ?? throw new ArgumentNullException(nameof(forgetWalletObservation));
        this.getSubmarineTrackerState = getSubmarineTrackerState;
        this.openSubmarineTrackerInstaller = openSubmarineTrackerInstaller;
        this.draftSettings = CloneSettings(configuration.Settings);
        IsOpen = configuration.WindowOpen;
        Size = new Vector2(1040, 700);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(780, 520),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
    }

    public override void OnClose()
    {
        this.configuration.WindowOpen = false;
        this.refreshCancellation?.Cancel();
        this.saveConfiguration();
    }

    public void OpenResults()
    {
        this.currentPage = PlannerPage.Operations;
        SetOpen(true);
        RefreshIfTrackerDataChanged();
    }

    public void ToggleDashboard()
    {
        if (IsOpen)
        {
            SetOpen(false);
            this.refreshCancellation?.Cancel();
            return;
        }

        OpenResults();
    }

    public void OpenSettings()
    {
        if (!this.draftDirty)
        {
            this.draftSettings = CloneSettings(this.configuration.Settings);
            this.resetDefaultsPreviewActive = false;
        }
        this.currentPage = PlannerPage.Settings;
        SetOpen(true);
    }

    public void OpenAndRefresh()
    {
        this.currentPage = PlannerPage.Operations;
        SetOpen(true);
        QueueRefresh();
    }

    /// <summary>
    /// Cancels any running calculation and waits up to <paramref name="timeout"/> for it to finish,
    /// so it does not keep using plugin services after unload. Returns false if it is still running.
    /// </summary>
    public bool StopRefresh(TimeSpan timeout)
    {
        this.pendingRefreshMode = null;
        this.refreshCancellation?.Cancel();
        var task = this.refreshTask;
        bool stopped;
        try
        {
            stopped = task is null || task.Wait(timeout);
        }
        catch (AggregateException)
        {
            // A cancelled or failed calculation has finished, which is all unloading needs.
            stopped = true;
        }

        if (stopped)
        {
            this.refreshCancellation?.Dispose();
            this.refreshCancellation = null;
        }
        return stopped;
    }

    public override void Draw()
    {
#if PLANNER_DEV
        var drawStart = Stopwatch.GetTimestamp();
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        this.drawFleetCount = 0;
#endif
        CompleteRefreshIfReady();
        RefreshWhenTrackerDataSettles();

        var available = ImGui.GetContentRegionAvail();
        var compact = available.X < 920f * ImGuiHelpers.GlobalScale;
        var sidebarWidth = (compact ? 52f : 176f) * ImGuiHelpers.GlobalScale;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, PlannerUi.SidebarBackground);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8f * ImGuiHelpers.GlobalScale);
        if (ImGui.BeginChild("planner-sidebar", new Vector2(sidebarWidth, -1), true, ImGuiWindowFlags.NoScrollbar))
            DrawSidebar(compact);
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();

        ImGui.SameLine();
        if (!ImGui.BeginChild("planner-main", new Vector2(-1, -1), false, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.EndChild();
            return;
        }

        var headerBalances = GetHeaderBalanceOverview();
        var refreshing = this.refreshTask is { IsCompleted: false };
        var showingBalances = this.currentPage == PlannerPage.Income
            && this.configuration.IncomeDisplayMode == IncomeDisplayMode.Balances;
        if (PlannerUi.DrawHeader(
                this.typography,
                GetPageTitle(), showingBalances ? "Locally observed balances · updates while logged in" : GetForecastStatus(),
                !showingBalances && (this.currentPage is PlannerPage.Operations or PlannerPage.Leveling or PlannerPage.Unlocks or PlannerPage.Income),
                refreshing, headerBalances, out var balancesClicked))
        {
            if (refreshing)
            {
                this.pendingRefreshMode = null;
                this.refreshCancellation?.Cancel();
            }
            else
            {
                QueueRefresh();
            }
        }
        if (balancesClicked) OpenGlobalBalances();

        ImGui.Spacing();
        DrawFleetReturn();
        if (this.currentPage == PlannerPage.Settings)
        {
            var displayPage = this.settingsSection == SettingsSection.Display;
            var showActionBar = !displayPage || this.resetDefaultsPreviewActive;
            var actionBarHeight = showActionBar ? GetSaveBarHeight(false) : 0f;
            if (ImGui.BeginChild("settings-scroll", new Vector2(-1, -actionBarHeight), false))
                DrawSettingsPage();
            ImGui.EndChild();

            if (showActionBar)
                DrawSettingsActionBar();
        }
        else if (this.currentPage == PlannerPage.FcSetup)
        {
            var actionBarHeight = GetSaveBarHeight(true);
            if (ImGui.BeginChild("fc-setup-scroll", new Vector2(-1, -actionBarHeight), false))
                DrawFcSetupPage();
            ImGui.EndChild();

            DrawFcSetupActionBar();
        }
        else
        {
            // Each page owns its scroll offset and expanded ImGui controls.
            if (ImGui.BeginChild($"fleet-screen-scroll-{this.currentPage}", new Vector2(-1, -1), false))
            {
                switch (this.currentPage)
                {
                    case PlannerPage.Operations: DrawOperationsPage(); break;
                    case PlannerPage.Leveling: DrawLevelingPage(); break;
                    case PlannerPage.Unlocks: DrawUnlocksPage(); break;
                    case PlannerPage.Income: DrawIncomePage(); break;
                }
            }
            ImGui.EndChild();
        }

        ImGui.EndChild();
#if PLANNER_DEV
        RecordDevDraw(drawStart, allocatedBefore);
#endif
        DrawNavigationDialog();
    }

    private void DrawSidebar(bool compact)
    {
        PlannerUi.DrawBrandMark(compact);
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        DrawNavigationItem(PlannerPage.Operations, FontAwesomeIcon.Tasks, "Operations", compact);
        DrawNavigationItem(PlannerPage.Leveling, FontAwesomeIcon.ChartLine, "Leveling", compact);
        DrawNavigationItem(PlannerPage.Unlocks, FontAwesomeIcon.Map, "Unlocks", compact);
        DrawNavigationItem(PlannerPage.Income, FontAwesomeIcon.Coins, "Income", compact);
        DrawNavigationItem(PlannerPage.FcSetup, FontAwesomeIcon.Building, "FC Setup", compact);
        ImGui.Spacing();
        DrawNavigationItem(PlannerPage.Settings, FontAwesomeIcon.Cogs, "Settings", compact);

        if (this.draftDirty || this.setupDraftDirty)
        {
            ImGui.Spacing();
            if (compact)
            {
                PlannerUi.DrawStatusPill("!", PlannerUi.Amber);
                PlannerUi.Tooltip("Global or FC settings have unsaved changes.");
            }
            else
            {
                PlannerUi.WrappedText("Unsaved changes", PlannerUi.Amber);
            }
        }

        DrawSidebarVersion(compact);
    }

    // Pinned to the bottom of the sidebar when there is room; the compact sidebar shows it in the brand tooltip.
    private static void DrawSidebarVersion(bool compact)
    {
        if (compact)
            return;
        var label = $"v{Plugin.DisplayVersion}";
        var bottom = ImGui.GetWindowHeight() - ImGui.GetStyle().WindowPadding.Y - ImGui.GetTextLineHeight();
        if (ImGui.GetCursorPosY() + ImGui.GetStyle().ItemSpacing.Y > bottom)
            return;
        ImGui.SetCursorPosY(bottom);
        ImGui.TextColored(PlannerUi.Muted, label);
        PlannerUi.Tooltip($"Submarine ETA Planner version {Plugin.DisplayVersion}");
    }

    private void DrawNavigationItem(PlannerPage page, FontAwesomeIcon icon, string label, bool compact)
    {
        if (PlannerUi.NavigationButton($"nav-{page}", icon, label, compact, this.currentPage == page))
        {
            this.fleetReturn = null;
            this.currentPage = page;
        }
    }

    private void SetOpen(bool isOpen)
    {
        IsOpen = isOpen;
        this.configuration.WindowOpen = isOpen;
        this.saveConfiguration();
    }

    private string GetPageTitle() => this.currentPage switch
    {
        PlannerPage.Operations => "Fleet operations",
        PlannerPage.Leveling => "Leveling fleets",
        PlannerPage.Unlocks => "Sector unlocks",
        PlannerPage.Income => this.configuration.IncomeDisplayMode switch
        {
            IncomeDisplayMode.Projection => "Projected income",
            IncomeDisplayMode.Balances => "FC balances",
            _ => "Recorded income",
        },
        PlannerPage.FcSetup => "Free company setup",
        PlannerPage.Settings => "Settings",
        _ => "Submarine ETA Planner",
    };

    private void ApplyDraftSettings()
    {
        this.configuration.Settings = CloneSettings(this.draftSettings);
        this.draftSettings = CloneSettings(this.configuration.Settings);
        this.draftDirty = false;
        this.resetDefaultsPreviewActive = false;
        this.saveConfiguration();
        RefreshForSavedSettings(ForecastRefreshMode.Full);
    }

    private void RefreshForSavedSettings(ForecastRefreshMode mode)
    {
        if (this.snapshot is not null)
            this.snapshot = ForecastSnapshotPolicy.ForSettings(this.snapshot,
                new PlannerCalculationRequest(this.configuration.Settings, this.configuration.GetSimulationOverrides()),
                this.catalog.MaximumRank);
        QueueRefresh(mode);
    }

    private void QueueRefresh(ForecastRefreshMode mode = ForecastRefreshMode.Full)
    {
        if (this.snapshot is null)
            mode = ForecastRefreshMode.Full;

        if (this.refreshTask is not null)
        {
            this.pendingRefreshMode = StrongerRefreshMode(this.pendingRefreshMode, mode);
            this.refreshCancellation?.Cancel();
            return;
        }

        StartRefresh(mode);
    }

    private void StartRefresh(ForecastRefreshMode mode = ForecastRefreshMode.Full)
    {
        if (!IsOpen)
            return;

        var dependency = this.getSubmarineTrackerState();
        if (!dependency.IsAvailable)
        {
            Plugin.Log.Warning(
                dependency.IsInstalled
                    ? "SubmarineTracker is installed but not loaded; forecast refresh skipped."
                    : "SubmarineTracker is not installed; forecast refresh skipped.");
            return;
        }

        this.pendingRefreshMode = null;
        this.refreshCancellation?.Dispose();
        this.refreshCancellation = new CancellationTokenSource();
        var cancellationToken = this.refreshCancellation.Token;
        this.refreshStartedAtUtc = DateTimeOffset.UtcNow;
        this.refreshBaseSnapshot = this.snapshot;
        var previousSnapshot = this.refreshBaseSnapshot;
        while (this.refreshProgress.TryDequeue(out _))
        {
        }
        var settings = CloneSettings(this.configuration.Settings);
        var calculationRequest = new PlannerCalculationRequest(settings, this.configuration.GetSimulationOverrides())
        {
            HiddenFreeCompanyIds = this.configuration.GetHiddenFreeCompanyIds(),
        };
        this.refreshDataFingerprint = this.plannerService.GetDataFingerprint(settings);
        var now = DateTimeOffset.UtcNow;
        Plugin.Log.Information("Starting submarine ETA calculation.");
        this.refreshTask = Task.Run(() =>
        {
            var stopwatch = Stopwatch.StartNew();
            var result = this.plannerService.Calculate(
                calculationRequest,
                now,
                cancellationToken,
                progress => this.refreshProgress.Enqueue(progress),
                previousSnapshot,
                mode);
            Plugin.Log.Information(
                "Submarine ETA calculation completed in {ElapsedMilliseconds} ms for {FreeCompanyCount} FC(s).",
                stopwatch.ElapsedMilliseconds,
                result.Results.Count);
            return result;
        }, cancellationToken);
    }

    private void CompleteRefreshIfReady()
    {
        ApplyRefreshProgressUpdates();
        var task = this.refreshTask;
        if (task is null || !task.IsCompleted)
            return;

        this.refreshTask = null;
        this.refreshStartedAtUtc = null;
        try
        {
            var result = task.GetAwaiter().GetResult();
            // A settings change can supersede a task after its last cancellation check.
            this.refreshCancellation?.Token.ThrowIfCancellationRequested();
            if (result.Status == CalculationStatus.Failed)
            {
                this.snapshot = result;
                this.lastError = result.IncompleteReason ?? "Could not read fleet data.";
                Plugin.Log.Warning("{TrackerReadFailure}", this.lastError);
            }
            else
            {
                this.lastError = string.Empty;
                this.snapshot = MergeProgressSnapshot(result);
                this.snapshotDataFingerprint = this.refreshDataFingerprint;
                this.trackerDataChanged = false;
                this.nextTrackerDataCheckAtUtc = DateTimeOffset.MinValue;
            }
        }
        catch (OperationCanceledException)
        {
            if (this.snapshot is { IsRunning: true })
                this.snapshot = MarkSnapshotCancelled(this.snapshot);
            if (this.pendingRefreshMode is null)
                this.lastError = "Refresh cancelled. Compatible results were kept.";
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Submarine ETA calculation failed.");
            this.lastError = ex.Message;
            if (this.snapshot is null)
                this.snapshot = new EtaPlannerSnapshot(DateTimeOffset.UtcNow, [], [], [ex.Message], CalculationStatus.Failed, ex.Message);
        }

        this.refreshBaseSnapshot = null;

        if (this.pendingRefreshMode is { } pendingMode && IsOpen)
            StartRefresh(pendingMode);
    }

    private void ApplyRefreshProgressUpdates()
    {
        EtaPlannerSnapshot? latest = null;
        while (this.refreshProgress.TryDequeue(out var update))
            latest = update;

        if (latest is not null && this.refreshTask is not null && this.refreshCancellation?.IsCancellationRequested != true)
        {
            this.lastError = string.Empty;
            this.snapshot = MergeProgressSnapshot(latest);
        }
    }

    private EtaPlannerSnapshot MergeProgressSnapshot(EtaPlannerSnapshot progress)
        => ForecastSnapshotPolicy.Merge(progress, this.refreshBaseSnapshot, this.configuration.Settings.TimeoutResultBehavior);

    private static EtaPlannerSnapshot MarkSnapshotCancelled(EtaPlannerSnapshot current)
        => current with
        {
            Status = CalculationStatus.Partial,
            IncompleteReason = "Refresh cancelled.",
            IsRunning = false,
            FcProgress = current.FcProgress.Select(progress =>
                progress.Status is FcCalculationStatus.Queued or FcCalculationStatus.Calculating
                    ? progress with
                    {
                        Status = FcCalculationStatus.Cancelled,
                        CompletedAtUtc = DateTimeOffset.UtcNow,
                        Message = "Refresh cancelled.",
                    }
                    : progress).ToArray(),
        };

    private void RefreshIfTrackerDataChanged()
    {
        if (this.snapshot is null)
        {
            QueueRefresh(ForecastRefreshMode.Full);
            return;
        }

        CheckForTrackerDataChanges(force: true);
        if (this.trackerDataChanged)
            QueueRefresh(ForecastRefreshMode.Incremental);
    }

    // While the window is open, new tracker data refreshes only the changed FCs once
    // SubmarineTracker stops writing. A failed or user-cancelled refresh leaves its notice
    // in place and waits for a manual refresh instead of retrying in a loop.
    private bool AutomaticRefreshEnabled => string.IsNullOrWhiteSpace(this.lastError);

    private void RefreshWhenTrackerDataSettles()
    {
        if (this.snapshot is null || this.refreshTask is { IsCompleted: false } || !AutomaticRefreshEnabled)
            return;

        CheckForTrackerDataChanges();
        if (!this.trackerDataChanged ||
            !this.trackerDataSettleGate.IsSettled(DateTimeOffset.UtcNow) ||
            !this.getSubmarineTrackerState().IsAvailable)
            return;

        Plugin.Log.Information("SubmarineTracker data changed; refreshing affected forecasts.");
        QueueRefresh(ForecastRefreshMode.Incremental);
    }

    private static ForecastRefreshMode StrongerRefreshMode(
        ForecastRefreshMode? pending,
        ForecastRefreshMode requested)
        => pending is null || (int)requested > (int)pending.Value ? requested : pending.Value;

    private void CheckForTrackerDataChanges(bool force = false)
    {
        if (this.snapshot is null)
        {
            this.trackerDataChanged = false;
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (!force && now < this.nextTrackerDataCheckAtUtc)
            return;

        this.nextTrackerDataCheckAtUtc = now + TrackerDataCheckInterval;
        try
        {
            var current = this.plannerService.GetDataFingerprint(this.configuration.Settings);
            this.trackerDataSettleGate.Observe(current, now);
            this.trackerDataChanged = this.snapshotDataFingerprint is null ||
                                      current != this.snapshotDataFingerprint ||
                                      HasCrossedVoyageReturnBoundary(this.snapshot, now);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Could not check whether SubmarineTracker data changed.");
        }
    }

    private bool HasCrossedVoyageReturnBoundary(
        EtaPlannerSnapshot snapshot,
        DateTimeOffset now)
    {
        var awaitingFcIds = snapshot.FcProgress
            .Where(progress => progress.Status == FcCalculationStatus.AwaitingTrackerUpdate)
            .Select(progress => progress.FcIdKey)
            .ToHashSet();
        return snapshot.FreeCompanies
            .Where(fc => this.configuration.IsFcVisible(fc.FcIdKey))
            .Any(fc =>
            !awaitingFcIds.Contains(fc.FcIdKey) &&
            fc.Submarines.Any(submarine =>
                submarine.Rank < EffectiveEtaSettingsResolver.Resolve(
                    this.configuration.Settings,
                    this.configuration.GetSimulationOverrides().GetValueOrDefault(fc.FcIdKey),
                    this.catalog.MaximumRank).TargetRank &&
                (submarine.CurrentRoute.Count > 0 || submarine.HasUnconfirmedVoyage) &&
                submarine.ReturnAtUtc > snapshot.GeneratedAtUtc &&
                submarine.ReturnAtUtc <= now));
    }

    private static EtaSettings CloneSettings(EtaSettings settings) => settings.DeepClone();

    private static string NormalizeBuildCode(string value)
    {
        var normalized = new string((value ?? string.Empty).ToUpperInvariant().Where(char.IsLetter).Take(4).ToArray());
        return string.IsNullOrWhiteSpace(normalized) ? "SSSS" : normalized;
    }

    private static string FormatRelative(DateTimeOffset date, DateTimeOffset now)
    {
        var remaining = date - now;
        if (remaining <= TimeSpan.Zero)
            return "now";
        return remaining.TotalDays >= 1
            ? $"{(int)remaining.TotalDays}d {remaining.Hours}h"
            : $"{remaining.Hours}h {remaining.Minutes}m";
    }

    private static string FormatDuration(TimeSpan duration)
        => duration.TotalDays >= 1
            ? $"{(int)duration.TotalDays}d {duration.Hours}h {duration.Minutes}m"
            : $"{(int)duration.TotalHours}h {duration.Minutes}m";

    private string FormatRoute(IReadOnlyList<uint> route)
        => route.Count == 0 ? "-" : string.Join(" → ", route.Select(this.catalog.PointName));

    private string FormatCompactRoute(IReadOnlyList<uint> route)
        => RouteDisplayFormatter.FormatCompactRoute(route, this.catalog.PointName);

    private string FormatPoint(uint point) => this.catalog.PointName(point);

    private void DrawCompactRoute(IReadOnlyList<uint> route, Vector4? color = null)
    {
        var routeColor = route.Count == 0 ? PlannerUi.Muted : color ?? PlannerUi.Cyan;
        ImGui.TextColored(routeColor, FormatCompactRoute(route));
        if (route.Count == 0 || !ImGui.IsItemHovered())
            return;

        PlannerUi.BeginTooltip();
        ImGui.TextColored(PlannerUi.Teal, "Full route");
        ImGui.Separator();
        for (var index = 0; index < route.Count; index++)
            ImGui.TextUnformatted($"{index + 1}. {FormatPoint(route[index])}");
        PlannerUi.EndTooltip();
    }

    private static string FormatMilestoneKind(UnlockMilestoneKind kind) => kind switch
    {
        UnlockMilestoneKind.SectorUnlocked => "Sector unlocked",
        UnlockMilestoneKind.SectorExplored => "Sector explored",
        UnlockMilestoneKind.SubmarineSlotUnlocked => "Submarine slot",
        UnlockMilestoneKind.MapUnlocked => "Map unlocked",
        _ => kind.ToString(),
    };

    private static void DrawBulletText(string text)
    {
        ImGui.Bullet();
        ImGui.SameLine();
        ImGui.TextWrapped(text);
    }

    private enum PlannerPage
    {
        Operations,
        Leveling,
        Unlocks,
        Income,
        FcSetup,
        Settings,
    }

    private enum SettingsSection
    {
        Simulation,
        Routes,
        Limits,
        DataSource,
        BuildProfile,
        Display,
    }
}
