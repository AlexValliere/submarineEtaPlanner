using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>The FCs that parts are planned for, and how many submarines each of them will have.</summary>
public sealed partial class PlannerWindow
{
    private const string PlannedHelp = "Submarines you do not have yet start at rank 1, so their first parts are on the list to craft, and the date an FC is ready to farm waits for them. As soon as SubmarineTracker sees a new one, it takes a planned place.";
    private const string AddCompanyPopupId = "add-planned-fc";
    private IReadOnlyList<FcState>? lastWatchlistSync;
    private IReadOnlyList<PartObservation>? lastWatchlistSources;
    private PartCompany[] recordedCompanies = [];
    private string newCompanyName = string.Empty;
    private string newCompanyWorld = string.Empty;
    private bool newCompanyExists;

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
        this.partPlans = null;
        this.saveConfiguration();
        // The date an FC can start farming counts the submarines that are still planned here.
        if (this.snapshot is { } shown && !ForecastSnapshotPolicy.Matches(shown, CreateCalculationRequest(this.configuration.Settings), this.catalog.MaximumRank))
            RefreshForSavedSettings(ForecastRefreshMode.Incremental);
    }

    /// <summary>The same choice in FC setup and on the Parts page.</summary>
    private void DrawCraftForCompany(string fcIdKey, string label)
    {
        var preferences = this.configuration.GetFcPreferences(fcIdKey);
        var craft = !preferences.IgnoreForCrafting;
        if (ImGui.Checkbox($"{label}##craft-{fcIdKey}", ref craft))
        {
            preferences.IgnoreForCrafting = !craft;
            SaveWatchlist();
        }
        PlannerUi.Tooltip(craft ? "Its missing parts are on the list to craft. Untick to keep the builds it has: its storage is still counted." : "Left out of the list to craft. Its storage is still counted.");
    }

    private void DrawWatchlistShortcut()
    {
        if (ImGui.Button("Plan parts for an FC")) OpenPartsWatchlist();
        PlannerUi.SameLineIfFits("Plan parts before you have a house or submarines.");
        PlannerUi.WrappedText("Plan parts before you have a house or submarines.", PlannerUi.Muted);
    }

    /// <summary>FCs that can be added: from SubmarineTracker, or from a character that was logged in. The one being played comes first.</summary>
    private PartCompany[] KnownCompanies()
    {
        var currentId = this.partInventory.LiveCharacter?.FreeCompanyId;
        var known = this.configuration.PartWatchlist.Companies.Where(item => !item.Unlinked).ToList();
        foreach (var recorded in this.recordedCompanies)
            if (!known.Any(item => item.GameFreeCompanyId == recorded.GameFreeCompanyId)) known.Add(recorded);
        return known.OrderByDescending(item => currentId is > 0 && item.GameFreeCompanyId == currentId)
            .ThenBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void DrawPlannedCompanies()
    {
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var right = origin.X + width - ImGui.GetStyle().ScrollbarSize - 8f * s;
        var list = this.configuration.PartWatchlist;
        var known = KnownCompanies();
        var plans = GetPartPlans();
        var add = Kit.W("Add an FC") + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.SetCursorScreenPos(new Vector2(origin.X + width - add, origin.Y));
        if (plans.Watched.Length == 0 ? PlannerUi.PrimaryButton("Add an FC") : ImGui.Button("Add an FC"))
        {
            this.newCompanyExists = false;
            ImGui.OpenPopup(AddCompanyPopupId);
        }
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetItemRectMax().X, ImGui.GetItemRectMax().Y + 4f * s), ImGuiCond.Always, new Vector2(1, 0));
        DrawAddCompanyPopup(known);

        ImGui.SetCursorScreenPos(origin);
        var rows = plans.Watched.Where(item => PartsMatch(item.Fleet, plans.Sources.Where(source => source.FreeCompanyId == item.Fleet.GameFreeCompanyId)))
            .OrderByDescending(item => this.configuration.GetFcPreferences(item.Fleet.FcIdKey).Favorite)
            .ThenBy(item => item.Company.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
        var have = rows.Sum(item => item.Company.LastTrackedCount);
        var size = rows.Sum(item => Math.Max(item.Company.LastTrackedCount, item.Company.FleetSize));
        var y = plans.Watched.Length == 0 ? DrawAnswer("No FC", "is planned yet", PlannedHelp) : DrawAnswer(Kit.Count(size, "submarine"), $"planned in {Kit.Count(rows.Length, "FC")}", PlannedHelp);
        var sentence = plans.Watched.Length == 0 ? "Add an FC to plan its parts. It needs no house, workshop or submarine yet."
            : size == have ? "You have all of them already."
            : $"You have {(have == 0 ? "none of them yet" : have)}. The {(have == 0 ? "" : "other ")}{(size - have == 1 ? "one starts" : $"{size - have} start")} at rank 1, with first parts to craft.";
        if (rows.Length > 0 || plans.Watched.Length == 0) y = Kit.Wrapped(origin.X, y, right - origin.X, sentence, PlannerTheme.Muted);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y + 7f * s));
        var auto = list.AutoWatchNewFcs;
        if (ImGui.Checkbox("Add new FCs from SubmarineTracker by themselves", ref auto))
        {
            list.AutoWatchNewFcs = auto;
            SaveWatchlist();
        }
        if (this.partInventory.LiveCharacter?.FreeCompanyId is > 0 and var live && known.FirstOrDefault(item => item.GameFreeCompanyId == live) is { Watching: false } playing)
        {
            var x = Kit.Text(origin.X, ImGui.GetCursorScreenPos().Y + 2f * s, $"You are playing in {playing.DisplayName}, which is not on the list.", PlannerTheme.Text);
            ImGui.SetCursorScreenPos(new Vector2(x + 8f * s, ImGui.GetCursorScreenPos().Y));
            if (Kit.Link("add-current", "Add it", PlannerTheme.Teal)) AddPlannedCompany(playing);
        }
        ImGui.Dummy(new Vector2(1, 2f * s));
        if (plans.Watched.Length == 0) return;

        if (rows.Length == 0)
        {
            DrawNoMatch(ref this.partsSearch);
            return;
        }
        FcColumn[] columns = [Column("Farming build", rows.Select(item => FarmingBuildLabel(item.Fleet.FcIdKey))), new("Craft for it", Kit.W("Craft for it"))];
        var layout = CreateFcLayout("planned", rows.Select(item => item.Fleet).ToArray(), columns);
        Kit.Text(layout.Bar, ImGui.GetCursorScreenPos().Y + 4f * s, "Submarines", Kit.Faint);
        DrawFcHeadings(layout, columns, -1, sortable: false);
        if (BeginFcList("parts-planned"))
            foreach (var (company, fleet) in rows) DrawPlannedRow(company, fleet, known, layout);
        EndFcList();
    }

    private void AddPlannedCompany(PartCompany company)
    {
        this.configuration.PartWatchlist.Watch(company, company.FleetSize);
        ShowPlannedCompany(company.FcIdKey);
        SaveWatchlist();
    }

    /// <summary>Opens the row that was just added, so the next choices are right there.</summary>
    private void ShowPlannedCompany(string fcIdKey)
    {
        this.partsSearch = string.Empty;
        this.revealPlannedFc = fcIdKey;
    }

    // The row does not exist until the plans are read again, one frame later.
    private string? revealPlannedFc;

    private void DrawAddCompanyPopup(PartCompany[] known)
    {
        var s = Kit.S;
        ImGui.SetNextWindowSize(new Vector2(330f * s, 0));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14f * s, 12f * s));
        var open = ImGui.BeginPopup(AddCompanyPopupId);
        ImGui.PopStyleVar();
        if (!open) return;
        var candidates = known.Where(item => !item.Watching).ToArray();
        ImGui.TextColored(PlannerTheme.Text, "An FC the planner has seen");
        if (candidates.Length == 0) PlannerUi.WrappedText("Every one of them is on the list. To see another, log in on a character of that FC on its home world.", PlannerTheme.Muted);
        else if (ImGui.BeginChild("add-known", new Vector2(-1, Math.Min(candidates.Length, 7) * (Kit.Line + ImGui.GetStyle().ItemSpacing.Y)), false))
        {
            var currentId = this.partInventory.LiveCharacter?.FreeCompanyId;
            foreach (var fc in candidates)
            {
                var from = currentId is > 0 && fc.GameFreeCompanyId == currentId ? "Playing now" : fc.FromTracker ? "SubmarineTracker" : "Character";
                if (ImGui.Selectable($"{fc.DisplayName}##{fc.FcIdKey}"))
                {
                    AddPlannedCompany(fc);
                    ImGui.CloseCurrentPopup();
                }
                Kit.TextRight(ImGui.GetItemRectMax().X - 4f * s, ImGui.GetItemRectMin().Y + ImGui.GetStyle().ItemSpacing.Y / 2, from, Kit.Faint);
            }
        }
        if (candidates.Length > 0) ImGui.EndChild();
        ImGui.Dummy(new Vector2(1, 2f * s));
        ImGui.Separator();
        ImGui.Dummy(new Vector2(1, 2f * s));
        ImGui.TextColored(PlannerTheme.Text, "An FC that does not exist yet");
        PlannerUi.WrappedText("Plan it by name now and link it to the real FC later.", PlannerTheme.Muted);
        var room = ImGui.GetContentRegionAvail().X;
        ImGui.SetNextItemWidth(room * .58f - 4f * s);
        ImGui.InputTextWithHint("##new-company", "Name or tag", ref this.newCompanyName, 48);
        ImGui.SameLine(0, 8f * s);
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##new-world", "World", ref this.newCompanyWorld, 32);
        ImGui.BeginDisabled(string.IsNullOrWhiteSpace(this.newCompanyName) || string.IsNullOrWhiteSpace(this.newCompanyWorld));
        if (ImGui.Button("Plan this FC"))
        {
            if (this.configuration.PartWatchlist.AddPlan(this.newCompanyName, this.newCompanyWorld) is not { } plan) this.newCompanyExists = true;
            else
            {
                this.newCompanyName = this.newCompanyWorld = string.Empty;
                this.newCompanyExists = false;
                ShowPlannedCompany(plan.FcIdKey);
                SaveWatchlist();
                ImGui.CloseCurrentPopup();
            }
        }
        ImGui.EndDisabled();
        if (this.newCompanyExists) PlannerUi.WrappedText("There is a plan with this name and world already.", PlannerTheme.Amber);
        ImGui.EndPopup();
    }

    private void DrawPlannedRow(PartCompany company, FcState fleet, PartCompany[] known, FcLayout layout)
    {
        var s = Kit.S;
        if (this.revealPlannedFc == company.FcIdKey)
        {
            this.revealFc = company.FcIdKey;
            this.revealPlannedFc = null;
        }
        var row = BeginFcRow(fleet, layout, holdsControls: true);
        var visible = this.configuration.IsFcVisible(company.FcIdKey);
        var after = ImGui.GetCursorScreenPos();
        var x = DrawFleetSize(company, layout.Bar, row.Min.Y);
        if (row.Visible)
        {
            var planned = Math.Max(0, company.FleetSize - company.LastTrackedCount);
            Kit.Text(x + 6f * s, row.Text, Kit.Fit(!visible ? "Hidden in FC setup" : planned > 0 ? $"{planned} to come" : "",
                layout.BarEnd - x), visible ? Kit.Faint : PlannerTheme.Amber);
            var build = this.configuration.GetFcPreferences(company.FcIdKey).FarmingBuildOverride;
            DrawFcCell(layout, 0, row.Text, FarmingBuildLabel(company.FcIdKey), build is null ? Kit.Faint : PlannerTheme.Text);
        }
        ImGui.SetCursorScreenPos(new Vector2(layout.Cells[1] - (Kit.W("Craft for it") + ImGui.GetFrameHeight()) / 2, row.Min.Y + (row.Max.Y - row.Min.Y - ImGui.GetFrameHeight()) / 2));
        // Ticked is the usual case here, so a whole column of it stays quiet.
        ImGui.PushStyleColor(ImGuiCol.CheckMark, PlannerTheme.Muted);
        DrawCraftForCompany(company.FcIdKey, "");
        ImGui.PopStyleColor();
        ImGui.SetCursorScreenPos(after);
        if (!row.Open) return;

        var start = after.Y;
        var y = BeginFcDetail(fleet.FcIdKey, layout, company.Unlinked ? "A plan by name. Link it once the FC exists, so its storage and submarines are counted."
            : company.FromTracker ? $"SubmarineTracker {(company.LastTrackedCount == 0 ? "has no submarines" : $"has {Kit.Count(company.LastTrackedCount, "submarine")}")} for this FC."
            : "SubmarineTracker does not know this FC yet. Once it has a submarine, open Submersible Management in its workshop. Its storage is counted already.", PlannerTheme.Text);
        var left = layout.Name;
        var edge = layout.Right - 14f * s;
        if (!visible)
        {
            var end = Kit.Text(left, y, "Hidden in FC setup, so its parts are not counted.", PlannerTheme.Amber);
            ImGui.SetCursorScreenPos(new Vector2(end + 8f * s, y - 2f * s));
            if (Kit.Link($"show-{company.FcIdKey}", "Show it on every page", PlannerTheme.Teal)) SetFreeCompanyVisible(company.FcIdKey, true);
            y += Kit.Line + 8f * s;
        }
        Kit.Rule(left, edge, y, .8f);
        y = DrawFarmingBuildPicker(company.FcIdKey, left, y + 9f * s, edge) + 9f * s;
        Kit.Rule(left, edge, y, .8f);
        y += 8f * s;
        if (company.Unlinked) y = DrawCompanyLink(company, known, left, y);
        ImGui.SetCursorScreenPos(new Vector2(left, y));
        if (Kit.Link($"remove-{company.FcIdKey}", company.Unlinked ? "Delete this plan" : "Remove from the list"))
            AskAboutParts(company.Unlinked
                ? new($"Delete the plan {company.DisplayName}?", "Its planned submarines and its farming build are gone with it.", "Delete", FontAwesomeIcon.Trash, () => null, () => RemovePlannedCompany(company))
                : new($"Remove {company.DisplayName} from the list?", "Its parts are no longer planned or shown. SubmarineTracker and what was counted in storage stay as they are, and you can add it again.",
                    "Remove", FontAwesomeIcon.Minus, () => null, () => RemovePlannedCompany(company)));
        if (company.GameFreeCompanyId is { } id) Kit.TextRight(edge, y + 2f * s, $"FC ID {id}", Kit.Faint);
        EndFcDetail(company.FcIdKey, start, y + Kit.Line + 7f * s, layout);
    }

    private void RemovePlannedCompany(PartCompany company)
    {
        var list = this.configuration.PartWatchlist;
        if (list.Companies.FirstOrDefault(item => item.FcIdKey == company.FcIdKey) is not { } current) return;
        list.Remove(current);
        if (current.Unlinked) this.configuration.FreeCompanyPreferences.Remove(current.FcIdKey);
        SaveWatchlist();
    }

    /// <summary>Four places: the submarines there are, the ones planned, and the ones that could be. Choosing one sets the size.</summary>
    /// <returns>The right edge.</returns>
    private float DrawFleetSize(PartCompany company, float x, float top)
    {
        var s = Kit.S;
        var tile = new Vector2(27f, 21f) * s;
        var have = Math.Min(4, company.LastTrackedCount);
        var size = Math.Max(have, company.FleetSize);
        for (var place = 1; place <= 4; place++)
        {
            var min = new Vector2(x, top + (FcRowHeight * s - tile.Y) / 2);
            var max = min + tile;
            // The last planned one is taken away again by choosing it. Without any submarine, at least one stays planned.
            var next = place == size ? place - 1 : place;
            var fixedPlace = place <= have || next == 0;
            var clicked = Kit.Hit($"##size-{company.FcIdKey}-{place}", min, tile) && !fixedPlace;
            var hovered = ImGui.IsItemHovered() && !fixedPlace;
            if (place <= have) Kit.Fill(min, max, PlannerTheme.WithAlpha(PlannerTheme.Muted, .3f), 4);
            else if (place <= size) Kit.Outline(min, max, hovered ? PlannerTheme.Text : PlannerTheme.Part, 4);
            else Kit.Outline(min, max, hovered ? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Muted, .4f), 4);
            if (place <= size || hovered)
                Kit.Icon((min + max) / 2, place <= size ? FontAwesomeIcon.Ship : FontAwesomeIcon.Plus, place <= have ? PlannerTheme.Text : place <= size ? PlannerTheme.Part : PlannerTheme.Muted, .72f);
            Kit.Focus(min, max, 4);
            PlannerUi.Tooltip(place <= have ? "You have this submarine" : next == 0 ? "Planned. At least one stays, or remove the FC from the list." : place == size ? "Planned. Choose it to plan one less." : place < size ? $"Planned. Choose it to plan {place} in all." : $"Plan {Kit.Count(place, "submarine")} in all");
            if (clicked)
            {
                this.configuration.PartWatchlist.Watch(company, next <= have ? 0 : next);
                SaveWatchlist();
            }
            x = max.X + 4f * s;
        }
        return x;
    }

    private float DrawCompanyLink(PartCompany plan, PartCompany[] known, float left, float y)
    {
        var s = Kit.S;
        if (known.Length == 0)
            return Kit.Wrapped(left, y, 520f * s, "To link it, log in on a character of the FC on its home world.", PlannerTheme.Muted) + 8f * s;
        ImGui.SetCursorScreenPos(new Vector2(left, y));
        ImGui.SetNextItemWidth(250f * s);
        if (ImGui.BeginCombo("##link-company", "Link to an FC…", ImGuiComboFlags.HeightLarge))
        {
            foreach (var fc in known)
                if (ImGui.Selectable($"{fc.DisplayName}##{fc.FcIdKey}")) AskToLink(plan, fc);
            ImGui.EndCombo();
        }
        return y + ImGui.GetFrameHeight() + 9f * s;
    }

    private void AskToLink(PartCompany plan, PartCompany destination)
    {
        var target = this.configuration.GetFcPreferences(destination.FcIdKey);
        var size = Math.Max(destination.LastTrackedCount, this.configuration.PartWatchlist.LinkedFleetSize(plan, destination));
        var detail = $"The plan becomes part of this FC, with {Kit.Count(size, "submarine")} in all.";
        if (target.FarmingBuildOverride is { } build) detail += $" The FC keeps its own farming build, {build}.";
        if (target.IgnoreForCrafting || this.configuration.GetFcPreferences(plan.FcIdKey).IgnoreForCrafting) detail += " It stays left out of crafting.";
        AskAboutParts(new($"Link {plan.DisplayName} to {destination.DisplayName}?", detail, "Link", FontAwesomeIcon.Link, () => null, () =>
        {
            if (!this.configuration.LinkPartPlan(plan, destination)) return;
            ShowPlannedCompany(destination.FcIdKey);
            SaveWatchlist();
        }));
    }
}
