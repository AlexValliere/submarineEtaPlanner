using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private string? selectedSetupFcId;
    private bool setupDraftDirty;
    private bool setupUseGlobalTarget = true;
    private int setupTargetRank;
    private FcStrategyPreset? setupStrategy;
    private FuelStockMode setupFuelStockMode;
    private ulong? setupFuelHolderCharacterId;
    private int setupManualCeruleumTanks;
    private ManualFuelCount setupManualCount = ManualFuelCount.Unknown;
    private bool setupAutomaticReserve = true;
    private int setupFixedReserve;
    private readonly Dictionary<long, SubmarineSetupDraft> setupSubmarineDrafts = [];
    private string setupListSearch = string.Empty;
    private bool setupListUnfinished;
    private bool revealSetupFc;
    private bool resetSetupScroll;
    private bool focusManualCount;
    private readonly HashSet<string> unfinishedSetups = [];

    /// <summary>
    /// Pick an FC on the left, edit it on the right. Visibility and favorites sit on the list because they
    /// decide where an FC appears, and save at once. Everything in the editor waits for Save.
    /// </summary>
    private void DrawFcSetupPage()
    {
        var s = Kit.S;
        var gap = 14f * s;
        var listWidth = (ImGui.GetContentRegionAvail().X < 760f * s ? 188f : 200f) * s;
        var header = ImGui.GetCursorScreenPos();
        Kit.Heading(this.typography, PageLabel(PlannerPage.FcSetup));
        DrawFleetReturn(header.X + listWidth);
        var current = EnsureFleetSnapshot();
        if (current is null || DrawNoTrackedFreeCompanies(current)) return;

        var fleets = current.FreeCompanies
            .OrderByDescending(fc => this.configuration.GetFcPreferences(fc.FcIdKey).Favorite)
            .ThenBy(fc => fc.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        UpdateUnfinishedSetups();
        // The first visit opens on an FC that needs something, since that is what the sidebar counts.
        if (this.selectedSetupFcId is null || fleets.All(fc => fc.FcIdKey != this.selectedSetupFcId))
            SelectSetupFc((fleets.FirstOrDefault(fc => this.unfinishedSetups.Contains(fc.FcIdKey)) ?? fleets[0]).FcIdKey);
        var selected = fleets.First(fc => fc.FcIdKey == this.selectedSetupFcId);

        var body = ImGui.GetCursorScreenPos();
        DrawSetupTitle(selected, new Vector2(header.X + listWidth + gap, header.Y));
        ImGui.SetCursorScreenPos(body);

        // Arrow keys and gamepads move between the list and the editor without entering each one first.
        if (ImGui.BeginChild("setup-list", new Vector2(listWidth, -1), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NavFlattened))
            DrawSetupList(fleets, selected);
        ImGui.EndChild();
        ImGui.SameLine(0, gap);

        ImGui.BeginGroup();
        // The bar comes with the first change and leaves with the last, so seeing it is the message.
        if (ImGui.BeginChild("setup-editor", new Vector2(-1, this.setupDraftDirty ? -54f * s : -1), false, ImGuiWindowFlags.NavFlattened))
            DrawSetupEditor(selected);
        ImGui.EndChild();
        if (this.setupDraftDirty && DrawSaveBar("setup", [$"Unsaved changes to {selected.FreeCompanyTag}"], null,
                "Forecasts that depend on these changes are calculated again.") is { } save)
        {
            if (save) SaveSetupDraft();
            else SelectSetupFc(selected.FcIdKey);
        }
        ImGui.EndGroup();
    }

    private void UpdateUnfinishedSetups()
    {
        this.unfinishedSetups.Clear();
        foreach (var visit in this.fleetVisits)
            if (visit.Fuel.NeedsSetup) this.unfinishedSetups.Add(visit.Id);
    }

    private void DrawSetupTitle(FcState selected, Vector2 origin)
    {
        ImGui.SetCursorScreenPos(origin);
        Kit.Heading(this.typography, selected.FreeCompanyTag);
        ImGui.SameLine(0, 10f * Kit.S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PlannerTheme.Muted, selected.World);
        if (this.configuration.IsFcVisible(selected.FcIdKey)) return;
        ImGui.SameLine(0, 18f * Kit.S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Kit.Faint, "Hidden on every page");
        ImGui.SameLine(0, 8f * Kit.S);
        if (Kit.Link("setup-show", "Show", height: ImGui.GetFrameHeight())) SetFreeCompanyVisible(selected.FcIdKey, true);
    }

    private void DrawSetupList(IReadOnlyList<FcState> fleets, FcState selected)
    {
        var s = Kit.S;
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##setup-search", "Find an FC", ref this.setupListSearch, 60);

        var unfinished = fleets.Count(fc => this.unfinishedSetups.Contains(fc.FcIdKey));
        if (unfinished == 0) this.setupListUnfinished = false;
        if (Kit.Chip("setup-all", "All", fleets.Count, !this.setupListUnfinished, PlannerTheme.Muted)) this.setupListUnfinished = false;
        PlannerUi.Tooltip("Show every FC");
        ImGui.SameLine(0, 6f * s);
        if (Kit.Chip("setup-unfinished", "To finish", unfinished, this.setupListUnfinished, PlannerTheme.Amber)) this.setupListUnfinished = !this.setupListUnfinished;
        PlannerUi.Tooltip("FCs with a farmer that has no usable route, or no tank count");

        var hidden = fleets.Count(fc => !this.configuration.IsFcVisible(fc.FcIdKey));
        if (hidden > 0)
        {
            ImGui.TextColored(PlannerTheme.Muted, $"{hidden} hidden");
            ImGui.SameLine(0, 8f * s);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() - 2f * s);
            if (Kit.Link("setup-show-all", hidden == 1 ? "Show it" : "Show all")) ShowAllFreeCompanies(fleets);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        if (ImGui.BeginChild("setup-rows", new Vector2(-1, -1), false, ImGuiWindowFlags.NavFlattened))
        {
            var search = this.setupListSearch.Trim();
            var any = false;
            foreach (var fc in fleets)
            {
                if (!FleetPresentationFiltering.MatchesSearch(fc, search)) continue;
                if (this.setupListUnfinished && !this.unfinishedSetups.Contains(fc.FcIdKey)) continue;
                DrawSetupListRow(fc, fc == selected);
                any = true;
            }
            if (!any) PlannerUi.WrappedText("No FC matches.", PlannerTheme.Muted);
            this.revealSetupFc = false;
            if (!this.setupListUnfinished)
            {
                ImGui.Dummy(new Vector2(1, 8f * s));
                ImGui.SetCursorPosX(any ? 28f * s : 0);
                // The hidden ones are on this list, with a closed eye.
                DrawMissingFc(countHidden: false);
                ImGui.Dummy(new Vector2(1, 8f * s));
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
    }

    private void DrawSetupListRow(FcState fc, bool selected)
    {
        var s = Kit.S;
        var id = fc.FcIdKey;
        var origin = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X - 2f * s, 32f * s);
        var end = origin + size;
        var hovered = Kit.Pointed(origin, end);
        var visible = this.configuration.IsFcVisible(id);
        if (selected || hovered) Kit.Fill(origin, end, selected ? PlannerTheme.Input : PlannerTheme.Panel, 6);

        // Star, row and eye sit side by side. Overlapping targets trap keyboard and gamepad focus between them.
        DrawPin(id, origin + new Vector2(2f * s, 0), size.Y, hovered);
        var eye = 24f * s;
        var eyeMin = new Vector2(end.X - eye - 2f * s, origin.Y + (size.Y - eye) / 2);
        if (Kit.Hit($"##setup-eye-{id}", eyeMin, new Vector2(eye))) SetFreeCompanyVisible(id, !visible);
        var eyeHovered = ImGui.IsItemHovered();
        PlannerUi.Tooltip(visible ? "Hide this FC on every page. Its records are kept." : "Show this FC on every page");
        Kit.Focus(eyeMin, eyeMin + new Vector2(eye));
        var pickMin = origin + new Vector2(PinWidth * s, 0);
        var eyeCenter = eyeMin + new Vector2(eye / 2);
        if (!visible || hovered || eyeHovered)
            Kit.Icon(eyeCenter, visible ? FontAwesomeIcon.Eye : FontAwesomeIcon.EyeSlash, eyeHovered ? PlannerTheme.Text : visible ? PlannerTheme.Muted : Kit.Faint);
        else if (this.unfinishedSetups.Contains(id))
            Kit.Draw.AddCircleFilled(eyeCenter, 3.5f * s, Kit.U(PlannerTheme.Amber));

        if (Kit.Hit($"##setup-pick-{id}", pickMin, new Vector2(eyeMin.X - s - pickMin.X, size.Y)) && !selected) RequestSetupFcSelection(id);
        Kit.Focus(origin, end, 6);
        var top = ImGui.GetWindowPos().Y;
        if (selected && this.revealSetupFc && (origin.Y < top || end.Y > top + ImGui.GetWindowHeight())) ImGui.SetScrollHereY(.5f);
        var y = origin.Y + (size.Y - Kit.Line) / 2;
        var tag = origin.X + 28f * s;
        var world = tag + 46f * s;
        Kit.Text(tag, y, Kit.Fit(fc.FreeCompanyTag, world - tag - 6f * s), visible ? PlannerTheme.Text : Kit.Faint);
        Kit.Text(world, y, Kit.Fit(fc.World, eyeMin.X - world - 4f * s), visible ? PlannerTheme.Muted : Kit.Faint);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
        ImGui.Dummy(Vector2.One);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
    }

    private void ShowAllFreeCompanies(IEnumerable<FcState> freeCompanies)
    {
        var changed = false;
        foreach (var fc in freeCompanies)
        {
            var preferences = this.configuration.GetFcPreferences(fc.FcIdKey);
            if (!preferences.Hidden)
                continue;
            preferences.Hidden = false;
            changed = true;
        }
        if (changed)
            SaveVisibilityAndRefresh();
    }

    private void SetFreeCompanyVisible(string fcIdKey, bool visible)
    {
        var preferences = this.configuration.GetFcPreferences(fcIdKey);
        if (preferences.Hidden == !visible)
            return;

        preferences.Hidden = !visible;
        if (!visible)
        {
            if (string.Equals(this.selectedUnlockFcId, fcIdKey, StringComparison.OrdinalIgnoreCase))
            {
                this.selectedUnlockFcId = null;
                this.selectedUnlockMapId = null;
                this.selectedUnlockSectorId = null;
                this.unlockSearch = string.Empty;
            }
        }
        SaveVisibilityAndRefresh();
    }

    private void SaveVisibilityAndRefresh()
    {
        this.partPlans = null;
        this.saveConfiguration();
        QueueRefresh(ForecastRefreshMode.Incremental);
    }

    private void RequestSetupFcSelection(string fcIdKey)
        => RequestFcNavigation(fcIdKey, PlannerPage.FcSetup);

    private void SelectSetupFc(string fcIdKey)
    {
        this.revealSetupFc = true;
        this.resetSetupScroll |= fcIdKey != this.selectedSetupFcId;
        this.selectedSetupFcId = fcIdKey;
        var preferences = this.configuration.GetFcPreferences(fcIdKey);
        this.setupUseGlobalTarget = preferences.TargetRankOverride is null;
        this.setupTargetRank = preferences.TargetRankOverride ?? this.configuration.Settings.TargetRank;
        this.setupStrategy = preferences.StrategyOverride;
        this.setupFuelStockMode = preferences.FuelStockMode;
        this.setupFuelHolderCharacterId = preferences.FuelHolderCharacterId;
        this.setupManualCeruleumTanks = Math.Max(0, preferences.ManualCeruleumTanks.GetValueOrDefault());
        this.setupManualCount = ManualFuelCount.Saved(preferences);
        this.setupAutomaticReserve = preferences.CeruleumReserve is null;
        this.setupFixedReserve = Math.Max(0, preferences.CeruleumReserve.GetValueOrDefault());
        this.setupSubmarineDrafts.Clear();
        var fleet = this.snapshot?.FreeCompanies.FirstOrDefault(fc => fc.FcIdKey == fcIdKey);
        var draft = FcSetupDraft.Capture(
            preferences,
            fleet?.Submarines.Select(submarine => submarine.SubmarineId) ?? []);
        foreach (var (submarineId, submarineDraft) in draft.Submarines)
            this.setupSubmarineDrafts[submarineId] = submarineDraft;
        CloseRoutePicker();
        this.setupDraftDirty = false;
    }

    /// <summary>
    /// Tanks are often counted right after sending, before the page has caught up. If the window closes now, the next forecast
    /// can be a day away, so the voyages under way are read once more with the count.
    /// </summary>
    private void CatchUpNewTankCount(string fcIdKey)
    {
        try
        {
            this.setupManualCount = this.setupManualCount.CatchUp(
                this.plannerService.ReadSubmarines(this.configuration.Settings, fcIdKey), this.catalog, DateTimeOffset.UtcNow);
        }
        catch (IOException)
        {
            // What the page shows still counts, and the next update catches up.
        }
    }

    private void CatchUpTankCounts(EtaPlannerSnapshot current, DateTimeOffset now)
    {
        var changed = false;
        foreach (var fc in current.FreeCompanies)
        {
            var preferences = this.configuration.GetFcPreferences(fc.FcIdKey);
            if (preferences.FuelStockMode == FuelStockMode.Manual)
            {
                var saved = ManualFuelCount.Saved(preferences);
                var updated = saved.CatchUp(fc.Submarines, this.catalog, now);
                if (!ReferenceEquals(saved, updated))
                {
                    updated.SaveTo(preferences);
                    changed = true;
                }
            }
            if (fc.FcIdKey == this.selectedSetupFcId) this.setupManualCount = this.setupManualCount.CatchUp(fc.Submarines, this.catalog, now);
        }
        if (changed) this.saveConfiguration();
    }

    private FcSetupDraft CreateSetupDraft(FcPreferences preferences)
    {
        var draft = FcSetupDraft.Capture(preferences, this.setupSubmarineDrafts.Keys) with
        {
            TargetRankOverride = this.setupUseGlobalTarget
                ? null
                : Math.Clamp(this.setupTargetRank, 1, this.catalog.MaximumRank),
            StrategyOverride = this.setupStrategy,
            FuelStockMode = this.setupFuelStockMode,
            // A character or count that is not in use stays as it was saved, so switching back leaves no change.
            FuelHolderCharacterId = this.setupFuelStockMode == FuelStockMode.Character
                ? this.setupFuelHolderCharacterId : preferences.FuelHolderCharacterId,
            ManualCeruleumTanks = Math.Max(0, this.setupFuelStockMode == FuelStockMode.Manual
                ? this.setupManualCeruleumTanks : preferences.ManualCeruleumTanks.GetValueOrDefault()),
            ManualCount = this.setupFuelStockMode == FuelStockMode.Manual ? this.setupManualCount : ManualFuelCount.Saved(preferences),
            CeruleumReserve = this.setupAutomaticReserve ? null : Math.Max(0, this.setupFixedReserve),
        };
        foreach (var (submarineId, submarineDraft) in this.setupSubmarineDrafts)
            draft = draft.WithSubmarine(submarineId, submarineDraft);
        return draft;
    }

    /// <summary>Call after every edit. Putting a value back by hand leaves nothing to save.</summary>
    private void SetupEdited()
    {
        if (this.selectedSetupFcId is not { } id) return;
        var preferences = this.configuration.GetFcPreferences(id);
        this.setupDraftDirty = CreateSetupDraft(preferences).CompareTo(preferences).Any;
    }

    private void SaveSetupDraft()
    {
        if (this.selectedSetupFcId is null)
            return;
        var preferences = this.configuration.GetFcPreferences(this.selectedSetupFcId);
        if (this.setupFuelStockMode == FuelStockMode.Manual && this.setupManualCount.AtUtc != preferences.ManualCountedAtUtc)
            CatchUpNewTankCount(this.selectedSetupFcId);
        var applyResult = CreateSetupDraft(preferences).ApplyTo(preferences);
        this.partPlans = null;
        this.setupDraftDirty = false;
        CloseRoutePicker();
        this.saveConfiguration();
        if (applyResult.EtaRefreshRequired)
            RefreshForSavedSettings(ForecastRefreshMode.Incremental);
    }
}
