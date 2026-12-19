using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private IReadOnlyList<FcState>? lastWatchlistSync;
    private IReadOnlyList<PartObservation>? lastWatchlistSources;
    private PartCompany[] recordedCompanies = [];
    private string newCompanyName = string.Empty;
    private string newCompanyWorld = string.Empty;
    private string watchlistSearch = string.Empty;
    private bool showManualPlan;
    private string? watchlistNotice;
    private string? removingCompanyKey;
    private (string Plan, string Destination)? linkingCompany;

    private void SyncPartWatchlist()
    {
        var list = this.configuration.PartWatchlist;
        var changed = false;
        if (this.snapshot is { Status: not CalculationStatus.Failed } current &&
            !ReferenceEquals(this.lastWatchlistSync, current.FreeCompanies))
        {
            this.lastWatchlistSync = current.FreeCompanies;
            changed = list.Sync(current.FreeCompanies, this.configuration.CopyInventoryPreferences);
        }
        // Login scans also run while the planner is closed. Refresh old placeholders even if
        // the character that supplied the tag has already logged out.
        var sources = this.partInventory.Observations;
        if (!ReferenceEquals(this.lastWatchlistSources, sources))
        {
            this.lastWatchlistSources = sources;
            this.recordedCompanies = PartCompany.FromObservations(sources);
            foreach (var owner in sources)
                if (owner.IsCharacter && owner.FreeCompanyTag is { } tag)
                    changed |= list.UpdateLocalLabel(owner.FreeCompanyId, tag, owner.World);
        }
        if (changed) SaveWatchlist();
    }

    private void SaveWatchlist()
    {
        this.inventoryCache = null;
        this.saveConfiguration();
    }

    private void DrawIgnoreForCrafting(string fcIdKey)
    {
        var preferences = this.configuration.GetFcPreferences(fcIdKey);
        var ignore = preferences.IgnoreForCrafting;
        if (ImGui.Checkbox("Ignore for crafting", ref ignore))
        {
            preferences.IgnoreForCrafting = ignore;
            SaveWatchlist();
        }
        PlannerUi.Tooltip("Skip this FC in Next change, Full profile and Craft list. Stored parts and fleet forecasts stay available. Saves immediately.");
    }

    private string InventoryHeaderStatus()
    {
        var count = this.configuration.PartWatchlist.Companies.Count(item => item.Watching);
        var sync = !this.getSubmarineTrackerState().IsAvailable ? "Tracker offline"
            : this.refreshTask is { IsCompleted: false } ? "Syncing Tracker…"
            : !string.IsNullOrEmpty(this.lastError) ? "Sync paused · Refresh to retry"
            : "Local plans and Tracker fleets";
        return $"{SourceCount(count, "FC")} on watchlist · {sync}";
    }

    private void DrawWatchlistShortcut()
    {
        if (ImGui.Button("Manage inventory watchlist"))
        {
            this.currentPage = PlannerPage.Inventory;
            this.inventoryView = InventoryView.Watchlist;
            this.fleetReturn = null;
        }
        PlannerUi.SameLineIfFits("Plan parts before you have a house or submarines.");
        PlannerUi.WrappedText("Plan parts before you have a house or submarines.", PlannerUi.Muted);
    }

    private void DrawPartWatchlist()
    {
        var list = this.configuration.PartWatchlist;
        var currentId = this.partInventory.LiveCharacter?.FreeCompanyId;
        var known = list.Companies.Where(item => !item.Unlinked).ToList();
        foreach (var recorded in this.recordedCompanies)
            if (!known.Any(item => item.GameFreeCompanyId == recorded.GameFreeCompanyId)) known.Add(recorded);
        var candidates = known.OrderByDescending(item => currentId is > 0 && item.GameFreeCompanyId == currentId)
            .ThenBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
        PlannerUi.WrappedText("Fleet size includes planned submarines. Ignore for crafting keeps stock visible without recommending part changes.", PlannerUi.Muted);
        var auto = list.AutoWatchNewFcs;
        if (ImGui.Checkbox("Automatically add new Tracker FCs", ref auto))
        {
            list.AutoWatchNewFcs = auto;
            SaveWatchlist();
        }
        PlannerUi.Tooltip("Existing choices stay saved. Tracker always updates ranks and fitted parts for linked FCs.");
        var live = currentId is > 0 ? candidates.FirstOrDefault(item => item.GameFreeCompanyId == currentId) : null;
        if (live is { Watching: false })
        {
            if (PlannerUi.PrimaryButton("Add current FC"))
                AddWatchCompany(live);
            PlannerUi.SameLineIfFits(live.DisplayName);
            PlannerUi.WrappedText(live.DisplayName, PlannerUi.Teal);
        }
        if (candidates.Any(fc => !fc.Watching && fc != live))
        {
            if (ChooseWatchCompany("add-known", "Add a known FC…", candidates.Where(fc => !fc.Watching && fc != live),
                    currentId) is { } add)
                AddWatchCompany(add);
        }
        if (ImGui.SmallButton(this.showManualPlan ? "Cancel new plan" : "Plan an FC by name"))
        {
            this.showManualPlan = !this.showManualPlan;
            this.watchlistNotice = null;
        }
        if (this.showManualPlan) DrawManualCompanyForm();
        if (this.watchlistNotice is not null) PlannerUi.WrappedText(this.watchlistNotice, PlannerUi.Teal);

        ImGui.Separator();
        DrawSearch("##watch-search", "Find FC or world…", ref this.watchlistSearch);
        PlannerUi.SameLineIfFits("View parts");
        if (ImGui.Button("View parts"))
        {
            this.inventorySearch = this.watchlistSearch.Trim();
            this.inventoryMissingOnly = false;
            this.inventoryView = InventoryView.NextChange;
        }
        var search = this.watchlistSearch.Trim();
        var rows = list.Companies.Where(item => item.Watching &&
                item.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => currentId is > 0 && item.GameFreeCompanyId == currentId)
            .ThenByDescending(item => item.Unlinked)
            .ThenBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
        if (rows.Length == 0)
            PlannerUi.WrappedText(string.IsNullOrWhiteSpace(this.watchlistSearch)
                ? "Add your current FC on its home world or create a plan by name."
                : "No matching FCs.", PlannerUi.Muted);
        foreach (var row in rows)
        {
            ImGui.PushID(row.FcIdKey);
            DrawWatchedCompany(row, candidates, currentId);
            ImGui.PopID();
        }
    }

    private void AddWatchCompany(PartCompany company)
    {
        this.configuration.PartWatchlist.Watch(company, company.FleetSize);
        this.watchlistSearch = string.Empty;
        this.watchlistNotice = $"Added {company.DisplayName}.";
        SaveWatchlist();
    }

    private void DrawManualCompanyForm()
    {
        PlannerUi.WrappedText("A name-only plan starts with no stock. Use Link when the FC appears in game or in Tracker.", PlannerUi.Muted);
        ImGui.SetNextItemWidth(Math.Min(240 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        ImGui.InputTextWithHint("##new-company", "FC name or tag", ref this.newCompanyName, 48);
        PlannerUi.SameLineIfFits("", 166 * ImGuiHelpers.GlobalScale);
        ImGui.SetNextItemWidth(Math.Min(160 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        ImGui.InputTextWithHint("##new-world", "Home world", ref this.newCompanyWorld, 32);
        PlannerUi.SameLineIfFits("Create plan");
        ImGui.BeginDisabled(string.IsNullOrWhiteSpace(this.newCompanyName) || string.IsNullOrWhiteSpace(this.newCompanyWorld));
        if (PlannerUi.PrimaryButton("Create plan"))
        {
            var plan = this.configuration.PartWatchlist.AddPlan(this.newCompanyName, this.newCompanyWorld);
            if (plan is null) this.watchlistNotice = "A plan with that name and world already exists.";
            else
            {
                this.showManualPlan = false;
                this.watchlistNotice = $"Added {plan.DisplayName} with {plan.FleetSize} planned submarines.";
                this.newCompanyName = this.newCompanyWorld = this.watchlistSearch = string.Empty;
                SaveWatchlist();
            }
        }
        ImGui.EndDisabled();
    }

    private static PartCompany? ChooseWatchCompany(string id, string label, IEnumerable<PartCompany> candidates, ulong? currentId)
    {
        ImGui.SetNextItemWidth(Math.Min(360 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        if (!ImGui.BeginCombo($"##{id}", label, ImGuiComboFlags.HeightLarge)) return null;
        PartCompany? selected = null;
        foreach (var fc in candidates)
        {
            var status = currentId is > 0 && fc.GameFreeCompanyId == currentId ? "Current FC"
                : fc.FromTracker ? "Tracker" : "Recorded";
            if (ImGui.Selectable($"{fc.DisplayName} · {status}##{fc.FcIdKey}")) selected = fc;
            PlannerUi.Tooltip($"FC ID · {fc.GameFreeCompanyId?.ToString() ?? fc.FcIdKey}");
        }
        ImGui.EndCombo();
        return selected;
    }

    private void DrawWatchedCompany(PartCompany row, PartCompany[] candidates, ulong? currentId)
    {
        var list = this.configuration.PartWatchlist;
        ImGui.Separator();
        var current = currentId is > 0 && row.GameFreeCompanyId == currentId;
        var status = row.Unlinked ? "Unlinked plan"
            : row.FromTracker ? $"{row.LastTrackedCount} tracked" : "Awaiting first submarine";
        if (current) status += " · Current FC";
        ImGui.AlignTextToFramePadding();
        PlannerUi.WrappedText(row.DisplayName, PlannerUi.Teal);
        if (row.GameFreeCompanyId is { } id) PlannerUi.Tooltip($"FC ID · {id}");
        PlannerUi.SameLineIfFits(status);
        PlannerUi.WrappedText(status, PlannerUi.Muted);
        PlannerUi.SameLineIfFits("Ignore for crafting", ImGui.GetFrameHeight());
        DrawIgnoreForCrafting(row.FcIdKey);
        if (!this.configuration.IsFcVisible(row.FcIdKey))
        {
            PlannerUi.WrappedText("Hidden in FC Setup", PlannerUi.Amber);
            PlannerUi.SameLineIfFits("Show FC");
            if (ImGui.SmallButton("Show FC")) SetFreeCompanyVisible(row.FcIdKey, true);
            PlannerUi.Tooltip("Show this FC on all fleet pages.");
        }
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Fleet size");
        var firstOption = row.LastTrackedCount > 0 || row.FleetSize == 0 ? 0 : 1;
        var target = row.FleetSize <= row.LastTrackedCount ? 0 : row.FleetSize;
        for (var size = firstOption; size <= 4; size++)
        {
            if (size > 0 && size <= row.LastTrackedCount) continue;
            var label = size == 0 ? "Tracked only" : size.ToString();
            PlannerUi.SameLineIfFits(label);
            if (PlannerUi.SegmentedButton($"total-{size}", label, target == size))
            {
                list.Watch(row, size);
                SaveWatchlist();
            }
        }
        PlannerUi.SameLineIfFits("Farming build · Profile");
        DrawFarmingBuildButton(row.FcIdKey);
        PlannerUi.SameLineIfFits("Remove");
        if (ImGui.SmallButton("Remove"))
        {
            this.farmingBuildFcId = null;
            this.linkingCompany = null;
            this.removingCompanyKey = row.FcIdKey;
        }
        DrawFarmingBuildEditor(row.FcIdKey);
        if (this.removingCompanyKey == row.FcIdKey)
        {
            PlannerUi.WrappedText("Remove this plan from Inventory? Tracker and recorded parts stay unchanged.", PlannerUi.Amber);
            if (ImGui.SmallButton("Confirm removal"))
            {
                list.Remove(row);
                if (row.Unlinked) this.configuration.FreeCompanyPreferences.Remove(row.FcIdKey);
                this.removingCompanyKey = null;
                this.watchlistNotice = $"Removed {row.DisplayName}.";
                SaveWatchlist();
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("Cancel")) this.removingCompanyKey = null;
        }
        else if (row.Unlinked)
        {
            if (candidates.Length == 0)
                PlannerUi.WrappedText("Log in on an FC character on its home world to link this plan.", PlannerUi.Muted);
            else if (ChooseWatchCompany("link", "Link to an FC…", candidates, currentId) is { } selected)
                this.linkingCompany = (row.FcIdKey, selected.FcIdKey);
            if (this.linkingCompany is { } link && link.Plan == row.FcIdKey &&
                candidates.FirstOrDefault(fc => fc.FcIdKey == link.Destination) is { } destination)
            {
                var targetPreferences = this.configuration.GetFcPreferences(destination.FcIdKey);
                var existing = targetPreferences.FarmingBuildOverride;
                var mergeBuild = existing is null ? "" : $" Keep the FC’s {existing} farming build.";
                var size = Math.Max(destination.LastTrackedCount, list.LinkedFleetSize(row, destination));
                PlannerUi.WrappedText($"Merge this plan into {destination.DisplayName}? Fleet size · {size}.{mergeBuild}", PlannerUi.Amber);
                if (targetPreferences.IgnoreForCrafting || this.configuration.GetFcPreferences(row.FcIdKey).IgnoreForCrafting)
                    PlannerUi.WrappedText("The linked FC will be ignored for crafting.", PlannerUi.Muted);
                if (ImGui.SmallButton("Confirm link") && this.configuration.LinkPartPlan(row, destination))
                {
                    this.watchlistNotice = $"Linked to {destination.DisplayName}.";
                    this.linkingCompany = null;
                    SaveWatchlist();
                }
                ImGui.SameLine();
                if (ImGui.SmallButton("Cancel link")) this.linkingCompany = null;
            }
        }
    }
}
