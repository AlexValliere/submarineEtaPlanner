using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

/// <summary>Preview-only access to the window's view state.</summary>
public sealed partial class PlannerWindow
{
    private bool previewNeverRead;

    internal bool PreviewBusy => (this.snapshot is null && !this.previewNeverRead) || this.refreshTask is not null || this.snapshot is { IsRunning: true };

    /// <summary>As if characters had only been seen in these FCs.</summary>
    internal void PreviewSeenOnly(params string[] labels)
    {
        PreviewPlans(list => list.Companies.Clear());
        this.recordedCompanies = this.recordedCompanies.Where(company => labels.Contains(company.Label)).ToArray();
    }

    internal void PreviewReset()
    {
        this.expandedSubmarines.Clear();
        this.fcSearch = string.Empty;
        this.levelingSearch = string.Empty;
        this.incomeSearch = string.Empty;
        this.balanceSort = default;
        this.configuration.IncomePeriod = IncomePeriod.Days30;
        this.configuration.IncomeSort = IncomeSort.GrossGil;
        this.selectedUnlockFcId = null;
        this.selectedUnlockSectorId = null;
        this.unlockSearch = string.Empty;
        this.unlockView = default;
        this.remainingUnlocksOnly = false;
        this.attentionFilter = default;
        this.operationsLayout = default;
        this.partsView = default;
        this.partsSearch = string.Empty;
        this.everyPartChange = false;
        this.chosenPart = null;
        this.needSort = default;
        this.stockSort = default;
        this.settingsView = default;
        LoadSettingsDraft(this.configuration.Settings);
        this.fleetReturn = null;
        this.lastError = string.Empty;
        this.setupListSearch = string.Empty;
        this.setupListUnfinished = false;
        this.farmingBuildFcId = null;
        if (this.selectedSetupFcId is { } edited) SelectSetupFc(edited);
        this.timelinePinned = null;
        if (this.previewUndo.Count == 0) return;
        foreach (var undo in this.previewUndo) undo();
        this.previewUndo.Clear();
        QueueRefresh();
    }

    // Scenes that change what is saved or calculated put it back, so the next one starts from the same fleet.
    private readonly List<Action> previewUndo = [];

    internal void PreviewTimelineHour(float hour) => this.timelinePinned = ReturnTimeline.Snap(this.fleetNow.AddHours(hour), this.fleetNow);
    internal void PreviewAssign(string tag, int submarine, SubmarineAssignment assignment)
    {
        var fc = this.snapshot!.FreeCompanies.First(fc => fc.FreeCompanyTag == tag);
        var submarines = this.configuration.GetFcPreferences(fc.FcIdKey).Submarines;
        var id = fc.Submarines[submarine].SubmarineId;
        var before = submarines.GetValueOrDefault(id);
        this.previewUndo.Add(() => { if (before is null) submarines.Remove(id); else submarines[id] = before; });
        submarines[id] = new() { Assignment = assignment };
        QueueRefresh();
    }

    internal void PreviewExpand(string prefix, params string[] tags)
    {
        foreach (var tag in tags) this.expandedSubmarines.Add($"{prefix}:{PreviewFc(tag)}");
    }

    /// <summary>Takes FCs off the list of planned ones, or all of them.</summary>
    internal void PreviewUnplan(params string[] tags) => PreviewPlans(list =>
    {
        foreach (var company in list.Companies.Where(company => tags.Length == 0 || tags.Contains(company.Label)).ToArray()) list.Remove(company);
    });

    internal void PreviewLeaveOut(params string[] tags)
    {
        foreach (var tag in tags) this.configuration.GetFcPreferences(PreviewFc(tag)).IgnoreForCrafting = true;
        this.previewUndo.Add(() =>
        {
            foreach (var tag in tags) this.configuration.GetFcPreferences(PreviewFc(tag)).IgnoreForCrafting = false;
            this.partPlans = null;
        });
        this.partPlans = null;
    }

    private void PreviewPlans(Action<PartWatchlist> change)
    {
        var list = this.configuration.PartWatchlist;
        var before = list.Companies.ToList();
        this.previewUndo.Add(() =>
        {
            list.Companies = before;
            this.partPlans = null;
        });
        change(list);
        this.partPlans = null;
    }

    /// <summary>As if the number planned was changed in Parts, with the calculation that follows.</summary>
    internal void PreviewFleetSize(string tag, int size)
    {
        PreviewPlans(list => list.Watch(list.Companies.First(company => company.Label == tag), size));
        SaveWatchlist();
    }

    /// <summary>As if the forecast did not open a slot for the planned submarines.</summary>
    internal void PreviewNoSlot(string tag, int count)
    {
        PreviewKeepSnapshot();
        this.snapshot = this.snapshot! with
        {
            Results = this.snapshot.Results.Select(result => Convert.ToHexString(result.FcId) != PreviewFc(tag) ? result
                : result with { NewSubmarines = result.NewSubmarines.SkipLast(count).ToArray(), NewSubmarinesWithoutSlot = count }).ToArray(),
        };
    }

    internal void PreviewVoyages(string tag, string name, bool all = false)
    {
        var fc = this.snapshot!.FreeCompanies.First(fc => fc.FreeCompanyTag == tag);
        var key = $"leveling:{fc.FcIdKey}:{fc.Submarines.First(sub => sub.Name == name).SubmarineId}";
        this.expandedSubmarines.Add($"leveling:{fc.FcIdKey}");
        this.expandedSubmarines.Add(key);
        if (all) this.expandedSubmarines.Add($"{key}:all");
    }

    internal void PreviewOwnLeveling(string tag, int? rank, FcStrategyPreset? strategy)
    {
        var preferences = this.configuration.GetFcPreferences(PreviewFc(tag));
        var before = (preferences.TargetRankOverride, preferences.StrategyOverride);
        this.previewUndo.Add(() => (preferences.TargetRankOverride, preferences.StrategyOverride) = before);
        (preferences.TargetRankOverride, preferences.StrategyOverride) = (rank, strategy);
        QueueRefresh();
    }

    internal void PreviewAssignAll(SubmarineAssignment assignment)
    {
        foreach (var fc in this.snapshot!.FreeCompanies)
        {
            var preferences = this.configuration.GetFcPreferences(fc.FcIdKey);
            var before = preferences.Submarines;
            this.previewUndo.Add(() => preferences.Submarines = before);
            preferences.Submarines = fc.Submarines.ToDictionary(sub => sub.SubmarineId, _ => new SubmarinePreferences { Assignment = assignment });
        }
        QueueRefresh();
    }

    /// <summary>A calculation that is not finished, with or without an earlier result to show meanwhile.</summary>
    internal void PreviewProgress(string tag, FcCalculationStatus status, string message, bool keepResult)
    {
        var id = PreviewFc(tag);
        this.snapshot = this.snapshot! with
        {
            FcProgress = this.snapshot.FcProgress.Select(item => item.FcIdKey == id ? item with { Status = status, Message = message } : item).ToArray(),
            Results = keepResult ? this.snapshot.Results : this.snapshot.Results.Where(item => Convert.ToHexString(item.FcId) != id).ToArray(),
        };
        this.previewUndo.Add(() => { });
    }

    internal void PreviewLevelingSearch(string text) => this.levelingSearch = text;
    internal void PreviewHideAll(bool hidden)
    {
        if (this.snapshot is null || this.snapshot.FreeCompanies.All(fc => this.configuration.GetFcPreferences(fc.FcIdKey).Hidden == hidden)) return;
        foreach (var fc in this.snapshot.FreeCompanies) this.configuration.GetFcPreferences(fc.FcIdKey).Hidden = hidden;
        QueueRefresh();
    }

    internal void PreviewSearch(string text) => this.fcSearch = text;
    internal void PreviewFilter(string filter) => this.attentionFilter = Enum.Parse<OperationsAttentionFilter>(filter);
    internal void PreviewError(string message) => this.lastError = message;
    internal void PreviewSetupEdit(int targetRank)
    {
        this.setupUseGlobalTarget = false;
        this.setupTargetRank = targetRank;
        SetupEdited();
    }

    internal void PreviewSetupFuel(FuelStockMode mode) => SetFuelMode(mode, FuelStockPresentation.CandidatesForFreeCompany(
        this.snapshot!.FreeCompanies.First(fc => fc.FcIdKey == this.selectedSetupFcId).GameFreeCompanyId, this.getFuelObservations()));
    /// <summary>A build profile as if saved in Settings, without a new forecast.</summary>
    internal void PreviewProfile(params BuildProfileStep[] profile)
    {
        var before = this.configuration.Settings;
        this.previewUndo.Add(() =>
        {
            this.configuration.Settings = before;
            this.partPlans = null;
        });
        this.configuration.Settings = before with { BuildProfile = [.. profile] };
        this.partPlans = null;
    }

    /// <summary>A count that was entered and saved some days ago. The submarines were sent since.</summary>
    internal void PreviewSavedCount(int tanks, double days)
    {
        var fc = this.snapshot!.FreeCompanies.First(item => item.FcIdKey == this.selectedSetupFcId);
        var preferences = this.configuration.GetFcPreferences(fc.FcIdKey);
        var (mode, before, count) = (preferences.FuelStockMode, preferences.ManualCeruleumTanks, ManualFuelCount.Saved(preferences));
        this.previewUndo.Add(() =>
        {
            (preferences.FuelStockMode, preferences.ManualCeruleumTanks) = (mode, before);
            count.SaveTo(preferences);
        });
        var at = DateTimeOffset.UtcNow.AddDays(-days);
        (preferences.FuelStockMode, preferences.ManualCeruleumTanks) = (FuelStockMode.Manual, tanks);
        new ManualFuelCount(at, fc.Submarines.ToDictionary(sub => sub.SubmarineId, sub => sub.VoyageHistory
            .Select(voyage => voyage.ReturnAtUtc).FirstOrDefault(collected => collected > at, sub.ReturnAtUtc))).SaveTo(preferences);
        SelectSetupFc(fc.FcIdKey);
    }

    /// <summary>The same number counted again and saved, which reads the tracker's record once more.</summary>
    internal void PreviewCountAgain()
    {
        CountTanksNow(this.snapshot!.FreeCompanies.First(fc => fc.FcIdKey == this.selectedSetupFcId), null);
        SaveSetupDraft();
    }

    internal void PreviewSetupList(string search, bool unfinished) => (this.setupListSearch, this.setupListUnfinished) = (search, unfinished);
    internal void PreviewSetupBuild(string tag) => this.farmingBuildFcId = PreviewFc(tag);
    internal void PreviewSetupFuelFocus() => this.focusSetupFuel = true;
    internal void PreviewHide(string tag, bool hidden)
    {
        this.configuration.GetFcPreferences(PreviewFc(tag)).Hidden = hidden;
        this.partPlans = null;
    }
    internal void PreviewRoutePicker(int submarine) => OpenRoutePicker(this.snapshot!.FreeCompanies.First(fc => fc.FcIdKey == this.selectedSetupFcId).Submarines[submarine]);
    internal void PreviewReturnTo(string page) => this.fleetReturn = Enum.Parse<PlannerPage>(page);
    internal void PreviewAllFarming()
    {
        foreach (var (id, draft) in this.setupSubmarineDrafts.ToArray()) EditSubmarine(id, draft with { Assignment = SubmarineAssignment.Farming });
    }

    internal void PreviewSetupOwnValues()
    {
        var id = this.setupSubmarineDrafts.Keys.Min();
        EditSubmarine(id, this.setupSubmarineDrafts[id] with { CollectionDelayMinutes = 90 });
        EditSubmarine(id + 1, this.setupSubmarineDrafts[id + 1] with { Assignment = SubmarineAssignment.Paused });
        this.setupAutomaticReserve = false;
        this.setupFixedReserve = 200;
        PreviewSetupEdit(111);
    }

    internal void PreviewPinLast(int submarine)
        => PreviewPin(submarine, [.. this.snapshot!.FreeCompanies.First(fc => fc.FcIdKey == this.selectedSetupFcId).Submarines[submarine].CurrentRoute]);

    internal void PreviewPin(int submarine, params uint[] route)
    {
        var id = this.snapshot!.FreeCompanies.First(fc => fc.FcIdKey == this.selectedSetupFcId).Submarines[submarine].SubmarineId;
        EditSubmarine(id, this.setupSubmarineDrafts[id].WithPinnedFarmingRoute(route));
    }

    internal void PreviewPage(string page) => this.currentPage = Enum.Parse<PlannerPage>(page);
    internal void PreviewOperations(string layout) => this.operationsLayout = Enum.Parse<OperationsLayout>(layout);
    internal void PreviewParts(string view, bool every = false, string search = "", int? part = null)
    {
        this.currentPage = PlannerPage.Parts;
        this.partsView = Enum.Parse<PartsView>(view);
        (this.everyPartChange, this.partsSearch, this.chosenPart) = (every, search, part);
    }
    /// <summary>Gives FCs values of their own, as if saved in FC setup.</summary>
    internal void PreviewOwn(string tag, int? target = null, FcStrategyPreset? strategy = null, int? delay = null, string? build = null, SubmarineAssignment? role = null)
    {
        var preferences = this.configuration.GetFcPreferences(PreviewFc(tag));
        var before = (preferences.TargetRankOverride, preferences.StrategyOverride, preferences.FarmingBuildOverride);
        (preferences.TargetRankOverride, preferences.StrategyOverride, preferences.FarmingBuildOverride) = (target, strategy, build);
        var submarine = this.snapshot!.FreeCompanies.First(fc => fc.FreeCompanyTag == tag).Submarines[0].SubmarineId;
        if (delay is not null || role is not null) preferences.Submarines[submarine] = new() { CollectionDelayMinutes = delay, Assignment = role ?? default };
        this.previewUndo.Add(() =>
        {
            (preferences.TargetRankOverride, preferences.StrategyOverride, preferences.FarmingBuildOverride) = before;
            if (delay is not null || role is not null) preferences.Submarines.Remove(submarine);
        });
    }

    /// <summary>Opens a view of Settings, with changes that are not saved yet.</summary>
    internal void PreviewSettings(string view, Action<EtaSettings>? edit = null, int? open = null)
    {
        this.currentPage = PlannerPage.Settings;
        this.settingsView = Enum.Parse<SettingsView>(view);
        edit?.Invoke(this.draftSettings);
        this.draftBuilds = BuildSteps.Read(this.draftSettings.BuildProfile);
        this.openBuild = open;
        SettingsEdited();
    }

    /// <summary>As if the player took this many times as long to send submarines again.</summary>
    /// <param name="leveling">How many hours leveling submarines waited. The demo has no returns of theirs.</param>
    /// <param name="rare">An FC that is visited about once a week.</param>
    internal void PreviewSlower(double times, double leveling = 6, string? rare = null)
    {
        var known = GetResendWaits();
        var now = DateTimeOffset.UtcNow;
        var seldom = rare is null ? null : PreviewFc(rare);
        ResendWait[] waits = [.. known.Select(wait => wait with { Length = wait.Length * (wait.FcIdKey == seldom ? 40 : times) }),
            .. from fc in this.snapshot!.FreeCompanies from sub in fc.Submarines
               where sub.Rank < this.configuration.Settings.TargetRank from day in Enumerable.Range(1, 28)
               select new ResendWait(fc.FcIdKey, sub.SubmarineId, sub.Rank, now.AddDays(-day), TimeSpan.FromHours(leveling))];
        this.resendWaits = this.resendWaits!.Value with { Waits = waits };
        this.previewUndo.Add(() => this.resendWaits = null);
    }

    internal void PreviewIncome(IncomeDisplayMode mode, IncomePeriod period = IncomePeriod.Days30, string search = "")
    {
        this.configuration.IncomeDisplayMode = mode;
        this.configuration.IncomePeriod = period;
        this.incomeSearch = search;
    }

    /// <summary>As if SubmarineTracker's return history could not be read for these FCs, or for all of them.</summary>
    internal void PreviewUnreadHistory(params string[] tags)
    {
        PreviewKeepSnapshot();
        this.snapshot = this.snapshot! with
        {
            FreeCompanies = this.snapshot.FreeCompanies.Select(fc => tags.Length > 0 && !tags.Contains(fc.FreeCompanyTag) ? fc : fc with
            {
                IncomeHistory = new(IncomeHistoryReadStatus.Unavailable, "The table with past returns is missing."),
                Submarines = fc.Submarines.Select(sub => sub with { VoyageHistory = [], Salvage = sub.Salvage with { Voyages = [] } }).ToArray(),
            }).ToArray(),
        };
    }
    internal string PreviewFc(string tag) => this.snapshot!.FreeCompanies.FirstOrDefault(fc => fc.FreeCompanyTag == tag)?.FcIdKey
        ?? this.configuration.PartWatchlist.Companies.First(company => company.Label == tag).FcIdKey;
    internal void PreviewSetupFc(string tag) => SelectSetupFc(PreviewFc(tag));

    internal void PreviewUnlockFc(string tag) => SelectUnlockFc(PreviewFc(tag));


    /// <param name="map">Counted from 1, as the page names them.</param>
    internal void PreviewUnlockMap(int map, uint? sector = null, string view = "Tree", bool remaining = false)
    {
        this.selectedUnlockMapId = this.routeSelectionCatalog.RouteDestinations.Select(item => item.MapId).Distinct().Order().ElementAt(map - 1);
        this.selectedUnlockSectorId = sector;
        this.unlockView = Enum.Parse<UnlockView>(view);
        this.remainingUnlocksOnly = remaining;
        this.revealUnlockSector = true;
    }

    /// <summary>Takes sectors and everything behind them away again, for an FC that skipped branches on the way.</summary>
    internal void PreviewUnlockGaps(string tag, params uint[] sectors)
    {
        var fc = this.snapshot!.FreeCompanies.First(item => item.FreeCompanyTag == tag);
        var closed = sectors.ToHashSet();
        while (this.catalog.UnlockRules.Any(rule => closed.Contains(rule.SourcePoint) && closed.Add(rule.UnlocksPoint))) { }
        PreviewKeepSnapshot();
        var changed = fc with { UnlockedPoints = fc.UnlockedPoints.Except(closed).ToHashSet(), ExploredPoints = fc.ExploredPoints.Except(closed).ToHashSet() };
        this.snapshot = this.snapshot with { FreeCompanies = this.snapshot.FreeCompanies.Select(item => item == fc ? changed : item).ToArray() };
    }

    internal void PreviewUnlockUnknown(string tag)
    {
        PreviewKeepSnapshot();
        this.snapshot = this.snapshot! with { FreeCompanies = this.snapshot.FreeCompanies.Select(item => item.FreeCompanyTag == tag ? item with { UnlockDataKnown = false } : item).ToArray() };
    }

    /// <summary>As if SubmarineTracker had not recorded anything yet, or as if nothing was ever read from it.</summary>
    internal void PreviewNoFleets(bool neverRead = false)
    {
        PreviewKeepSnapshot();
        this.snapshot = neverRead ? null : new EtaPlannerSnapshot(DateTimeOffset.UtcNow, [], [], [], CalculationStatus.Complete, null);
        this.previewNeverRead = neverRead;
        this.previewUndo.Add(() => this.previewNeverRead = false);
    }

    private void PreviewKeepSnapshot()
    {
        var before = this.snapshot;
        var recorded = this.recordedCompanies;
        this.previewUndo.Add(() => (this.snapshot, this.recordedCompanies) = (before, recorded));
    }

    internal void PreviewUnlockMore() => this.showAllNextUnlocks = true;

    internal void PreviewUnlockSearch(string text) => this.unlockSearch = text;
}
