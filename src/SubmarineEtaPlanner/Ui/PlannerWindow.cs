using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using SubmarineEtaPlanner.Parts;
using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.TrackerData;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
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

    private readonly Configuration configuration;
    private readonly PlannerTypography typography;
    private readonly Action saveConfiguration;
    private readonly EtaPlannerService plannerService;
    private readonly ISubmarineCatalog catalog;
    private readonly IRouteOperationalCatalog operationalCatalog;
    private readonly IRouteSelectionCatalog routeSelectionCatalog;
    private readonly Func<IReadOnlyList<CharacterFuelObservation>> getFuelObservations;
    private readonly Func<ObservationStorageStatus> getFuelStorageStatus;
    private readonly FuelRemovalPopup fuelRemovalPopup;
    private readonly Func<GilBalanceSnapshot> getGilBalances;
    private readonly Func<ObservationStorageStatus> getBalanceStorageStatus;
    private readonly Action<ulong, bool> setWalletIncluded;
    private readonly Action<ulong> forgetWalletObservation;
    private readonly PartObservationCoordinator partInventory;
    private readonly Func<SubmarineTrackerDependencyState> getSubmarineTrackerState;
    private readonly Action<bool> openSubmarineTrackerInstaller;
    private readonly HashSet<string> expandedSubmarines = [];
    private readonly ConcurrentQueue<EtaPlannerSnapshot> refreshProgress = new();
    private readonly TrackerDataSettleGate trackerDataSettleGate = new();

    private EtaPlannerSnapshot? snapshot;
    private EtaPlannerSnapshot? refreshBaseSnapshot;
    private Task<EtaPlannerSnapshot>? refreshTask;
    private CancellationTokenSource? refreshCancellation;
    private SubmarineTrackerDataFingerprint? snapshotDataFingerprint;
    private SubmarineTrackerDataFingerprint? refreshDataFingerprint;
    private DateTimeOffset nextTrackerDataCheckAtUtc = DateTimeOffset.MinValue;
    private bool trackerDataChanged;
    private ForecastRefreshMode? pendingRefreshMode;
    private ForecastRefreshMode runningRefreshMode;
    private string lastError = string.Empty;
    private string fcSearch = string.Empty;
    private PlannerPage currentPage = PlannerPage.Operations;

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
        Action<ulong, bool> setWalletIncluded,
        Action<ulong> forgetWalletObservation,
        PartObservationCoordinator partInventory,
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
        ArgumentNullException.ThrowIfNull(forgetFuelObservation);
        this.fuelRemovalPopup = new FuelRemovalPopup(getFuelObservations, getFuelStorageStatus, forgetFuelObservation);
        this.getGilBalances = getGilBalances ?? throw new ArgumentNullException(nameof(getGilBalances));
        this.getBalanceStorageStatus = getBalanceStorageStatus;
        this.setWalletIncluded = setWalletIncluded ?? throw new ArgumentNullException(nameof(setWalletIncluded));
        this.forgetWalletObservation = forgetWalletObservation ?? throw new ArgumentNullException(nameof(forgetWalletObservation));
        this.partInventory = partInventory;
        this.getSubmarineTrackerState = getSubmarineTrackerState;
        this.openSubmarineTrackerInstaller = openSubmarineTrackerInstaller;
        LoadSettingsDraft(configuration.Settings);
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
        SuspendRefresh();
        this.saveConfiguration();
    }

    /// <summary>
    /// A closed window calculates nothing. Unlike the stop button, this only interrupts: the calculation starts again when
    /// the window opens. Closing can call it twice.
    /// </summary>
    private void SuspendRefresh()
    {
        // Nothing to interrupt, or it was stopped or replaced already and that decision stands.
        if (this.refreshTask is not { IsCompleted: false } || this.refreshCancellation is not { IsCancellationRequested: false } cancellation) return;
        this.pendingRefreshMode = StrongerRefreshMode(this.pendingRefreshMode, this.runningRefreshMode);
        cancellation.Cancel();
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
            SuspendRefresh();
            return;
        }

        OpenResults();
    }

    public void OpenSettings()
    {
        if (!SettingsDirty) LoadSettingsDraft(this.configuration.Settings);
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
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = ReadableNumbers.For(culture);
        try { DrawWindow(); }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    private void DrawWindow()
    {
#if PLANNER_DEV
        var drawStart = Stopwatch.GetTimestamp();
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        this.drawFleetCount = 0;
#endif
        CompleteRefreshIfReady();
        SyncPartWatchlist();
        RefreshWhenTrackerDataSettles();

        GetHeaderBalanceOverview();
        UpdateFleetVisits();

        var rail = ImGui.GetContentRegionAvail().X < 860f * Kit.S;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, PlannerTheme.Sidebar);
        if (ImGui.BeginChild("planner-sidebar", new Vector2((rail ? RailWidth : SidebarWidth) * Kit.S, -1), false, ImGuiWindowFlags.NoScrollbar))
            DrawSidebar(rail);
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine(0, 14f * Kit.S);
        if (!ImGui.BeginChild("planner-main", new Vector2(-1, -1), false, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.EndChild();
            return;
        }

        // FC setup puts the name of the edited FC on the header row.
        if (this.currentPage != PlannerPage.FcSetup) DrawPageHeader();
        if (this.currentPage == PlannerPage.Settings)
        {
            DrawSettingsPage();
        }
        else if (this.currentPage == PlannerPage.Operations)
        {
            // Keeps its controls in place and scrolls only the list below them.
            DrawFleetPage();
        }
        else if (this.currentPage == PlannerPage.Leveling)
        {
            DrawLevelingPage();
        }
        else if (this.currentPage == PlannerPage.FcSetup)
        {
            DrawFcSetupPage();
        }
        else if (this.currentPage == PlannerPage.Unlocks)
        {
            DrawUnlocksPage();
        }
        else if (this.currentPage == PlannerPage.Income)
        {
            DrawIncomePage();
        }
        else if (this.currentPage == PlannerPage.Parts)
        {
            DrawPartsPage();
        }

        ImGui.EndChild();
#if PLANNER_DEV
        RecordDevDraw(drawStart, allocatedBefore);
#endif
        DrawNavigationDialog();
    }

    private void SetOpen(bool isOpen)
    {
        IsOpen = isOpen;
        this.configuration.WindowOpen = isOpen;
        this.saveConfiguration();
    }

    private void RefreshForSavedSettings(ForecastRefreshMode mode)
    {
        if (this.snapshot is not null)
            this.snapshot = ForecastSnapshotPolicy.ForSettings(this.snapshot, CreateCalculationRequest(this.configuration.Settings), this.catalog.MaximumRank);
        QueueRefresh(mode);
    }

    private PlannerCalculationRequest CreateCalculationRequest(EtaSettings settings) => new(settings, this.configuration.GetSimulationOverrides())
    {
        HiddenFreeCompanyIds = this.configuration.GetHiddenFreeCompanyIds(),
        PlannedFleetSizes = this.configuration.PartWatchlist.PlannedFleetSizes(),
        PlannedFleetSizeOfNewFcs = this.configuration.PartWatchlist.FleetSizeOfNewFcs,
    };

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
        this.runningRefreshMode = mode;
        this.refreshCancellation?.Dispose();
        this.refreshCancellation = new CancellationTokenSource();
        var cancellationToken = this.refreshCancellation.Token;
        this.refreshBaseSnapshot = this.snapshot;
        var previousSnapshot = this.refreshBaseSnapshot;
        while (this.refreshProgress.TryDequeue(out _))
        {
        }
        var settings = this.configuration.Settings.DeepClone();
        var calculationRequest = CreateCalculationRequest(settings);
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
        if (task is null)
        {
            // Still waiting for its turn, because SubmarineTracker was not available when it came.
            if (this.pendingRefreshMode is { } waiting && this.getSubmarineTrackerState().IsAvailable)
                StartRefresh(waiting);
            return;
        }
        if (!task.IsCompleted)
            return;

        this.refreshTask = null;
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
                                      ForecastSnapshotPolicy.HasCrossedVoyageReturnBoundary(
                                          this.snapshot, this.configuration.Settings, this.configuration.FreeCompanyPreferences,
                                          this.catalog.MaximumRank, now);
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "Could not check whether SubmarineTracker data changed.");
        }
    }

    private string FormatRoute(IReadOnlyList<uint> route)
        => route.Count == 0 ? "-" : string.Join(" → ", route.Select(this.catalog.PointName));

    private string FormatCompactRoute(IReadOnlyList<uint> route)
        => RouteDisplayFormatter.FormatCompactRoute(route, this.catalog.PointName);

    private string FormatPoint(uint point) => this.catalog.PointName(point);

    private enum PlannerPage
    {
        Operations,
        Leveling,
        Unlocks,
        Income,
        Parts,
        FcSetup,
        Settings,
    }
}
