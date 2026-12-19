using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private enum InventoryView { NextChange, FullProfile, CraftList, Stored, Watchlist }
    private InventoryView inventoryView;
    private string inventorySearch = string.Empty;
    private bool inventoryMissingOnly;
    private PartObservation? confirmForgetParts;

    private sealed record InventoryCache(EtaPlannerSnapshot? Snapshot, EtaSettings Settings,
        IReadOnlyList<PartObservation> Sources, bool FullProfile, PartPlan[] Plans, int Hidden)
    {
        public PartPlan[] CraftingPlans { get; } = Plans.Where(plan => !plan.IgnoreForCrafting).ToArray();
        public CraftListDisplay? CraftList { get; set; }
    }
    private InventoryCache? inventoryCache;

    private InventoryCache GetPartPlans(EtaPlannerSnapshot? current)
    {
        var settings = this.configuration.Settings;
        var sources = this.partInventory.Observations;
        var full = this.inventoryView == InventoryView.FullProfile ||
                   this.inventoryView == InventoryView.CraftList && this.craftFullProfile;
        var cache = this.inventoryCache;
        if (cache is null || !ReferenceEquals(cache.Snapshot, current) || !ReferenceEquals(cache.Settings, settings)
            || !ReferenceEquals(cache.Sources, sources) || cache.FullProfile != full)
        {
            var planner = new PartInventoryPlanner(settings, this.catalog.MaximumRank, sources);
            var watched = this.configuration.PartWatchlist.Resolve(current?.FreeCompanies ?? []).ToArray();
            var plans = watched.Where(item => this.configuration.IsFcVisible(item.Fleet.FcIdKey))
                .Select(item => planner.Plan(item.Fleet, this.configuration.GetFcPreferences(item.Fleet.FcIdKey),
                    full, item.TargetSize) with { WaitingForTracker = item.Waiting }).ToArray();
            this.inventoryCache = cache = new(current, settings, sources, full, plans, watched.Length - plans.Length);
        }
        return cache;
    }

    private void DrawInventoryPage()
    {
        // Local plans and saved stock remain usable before the first tracker read or workshop visit.
        var current = this.snapshot;
        if (this.partInventory.StorageStatus.Notice("Part records") is { } notice)
            PlannerUi.WrappedText(notice, PlannerUi.Amber);

        if (PlannerUi.SegmentedButton("parts-next", "Next change", this.inventoryView == InventoryView.NextChange))
            this.inventoryView = InventoryView.NextChange;
        PlannerUi.SameLineIfFits("Full profile");
        if (PlannerUi.SegmentedButton("parts-all", "Full profile", this.inventoryView == InventoryView.FullProfile))
            this.inventoryView = InventoryView.FullProfile;
        PlannerUi.SameLineIfFits("Craft list");
        if (PlannerUi.SegmentedButton("parts-craft", "Craft list", this.inventoryView == InventoryView.CraftList))
        {
            if (this.inventoryView is InventoryView.FullProfile or InventoryView.NextChange)
                this.craftFullProfile = this.inventoryView == InventoryView.FullProfile;
            this.inventoryView = InventoryView.CraftList;
        }
        PlannerUi.SameLineIfFits("Stored parts");
        if (PlannerUi.SegmentedButton("parts-stored", "Stored parts", this.inventoryView == InventoryView.Stored))
            this.inventoryView = InventoryView.Stored;
        PlannerUi.SameLineIfFits("Watchlist");
        if (PlannerUi.SegmentedButton("parts-watchlist", "Watchlist", this.inventoryView == InventoryView.Watchlist))
            this.inventoryView = InventoryView.Watchlist;
        if (this.inventoryView == InventoryView.Watchlist)
        {
            DrawPartWatchlist();
            return;
        }
        PlannerUi.SameLineIfFits("Edit build profile");
        if (ImGui.Button("Edit build profile"))
        {
            this.settingsSection = SettingsSection.BuildProfile;
            OpenSettings();
        }

        if (this.inventoryView == InventoryView.CraftList)
        {
            DrawCraftList(current);
            return;
        }
        var stored = this.inventoryView == InventoryView.Stored;
        PlannerUi.WrappedText(this.inventoryView switch
        {
            InventoryView.NextChange => "Each submarine’s next build change, including any due now. Unchanged parts stay fitted.",
            InventoryView.FullProfile => "All remaining changes in your saved profile. Missing counts cover the most copies needed at the same time.",
            _ => "Character bags update automatically on your home world. Open each chest tab and retainer inventory for a couple of seconds, including after transfers.",
        }, PlannerUi.Muted);
        DrawSearch("##inventory-search", "FC, sub or owner…", ref this.inventorySearch);
        if (!stored)
        {
            PlannerUi.SameLineIfFits("Missing only", ImGui.GetFrameHeight());
            ImGui.Checkbox("Missing only", ref this.inventoryMissingOnly);
        }
        var missingOnly = !stored && this.inventoryMissingOnly;
        var search = this.inventorySearch.Trim();
        var cache = GetPartPlans(current);
        if (!stored && DrawIgnoredCompanies(cache)) return;
        var matches = (stored ? cache.Plans : cache.CraftingPlans)
            .Where(plan => FleetPresentationFiltering.MatchesSearch(plan.Fleet, search)
                    || plan.Sources.Any(source => source.CharacterName.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || source.RetainerName.Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();
#if PLANNER_DEV
        this.drawFleetCount = matches.Length;
#endif
        if (!stored && matches.Any(p => p.Parts.Any(part => part.Reused > 0)))
            PlannerUi.WrappedText("Reuse assumes submarines gain ranks at the same pace and can exchange parts at each change.", PlannerUi.Muted);
        var plans = matches.Where(plan => !missingOnly || plan.Missing > 0 || plan.Incomplete)
            .OrderByDescending(plan => this.configuration.GetFcPreferences(plan.Fleet.FcIdKey).Favorite)
            .ThenBy(plan => plan.Fleet.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (plans.Length == 0)
        {
            if (search.Length == 0 && matches.Length == 0)
                DrawWatchlistShortcut();
            else
                PlannerUi.WrappedText(missingOnly ? "No shortages match these filters." : "No matching free companies.", PlannerUi.Muted);
            return;
        }

        if (!stored)
        {
            var unobserved = plans.Count(plan => plan.Fleet.GameFreeCompanyId is > 0 && plan.Sources.Length == 0);
            if (unobserved > 0)
                PlannerUi.WrappedText($"No stock recorded for {SourceCount(unobserved, "FC")}. Log in on each character and open the chest tabs and retainer inventories.", PlannerUi.Amber);
            else if (plans.Any(plan => plan.Sources.Length > 0))
                PlannerUi.WrappedText("Estimates use last recorded stock. Check Stored parts for locations and scan times.", PlannerUi.Muted);
        }

        var layout = CalculateCompactFcHeaderLayout(
            [MeasureHeaderColumn(plans.Select(p => p.Fleet.FreeCompanyTag), "FC tag", 70, 135),
             MeasureHeaderColumn(plans.Select(p => p.Fleet.World), "World", 90, 150),
             MeasureHeaderColumn(plans.Select(p => StoredTotal(p, PartSourceKind.Chest)), "FC chest", 70, 145),
             MeasureHeaderColumn(plans.Select(p => StoredTotal(p, PartSourceKind.Character)), "Bags", 50, 145),
             MeasureHeaderColumn(plans.Select(p => StoredTotal(p, PartSourceKind.Retainer)), "Retainers", 80, 145),
             MeasureHeaderColumn(plans.Select(p => InventoryStatus(p, stored)), "Missing", 105, 220)],
            [0, 0, 1, 1, 1, 1], 2, ImGui.GetContentRegionAvail().X - FavoriteControlWidth);
        DrawCompactFcHeaderLegend(layout, ["FC tag", "World", "FC chest", "Bags", "Retainers", stored ? "Last scan" : "Missing"], 2);
        foreach (var plan in plans)
        {
            var fc = plan.Fleet;
            var open = DrawCompactFcHeader(fc.FcIdKey, $"parts-{missingOnly}-{fc.FcIdKey}", fc.FreeCompanyTag, fc.World,
                layout, out var origin, defaultOpen: missingOnly || ReferenceEquals(plan, plans[0]));
            DrawCompactFcHeaderCell(origin, layout, 2, StoredTotal(plan, PartSourceKind.Chest), PlannerTheme.Text, true);
            DrawCompactFcHeaderCell(origin, layout, 3, StoredTotal(plan, PartSourceKind.Character), PlannerTheme.Text, true);
            DrawCompactFcHeaderCell(origin, layout, 4, StoredTotal(plan, PartSourceKind.Retainer), PlannerTheme.Text, true);
            DrawCompactFcHeaderCell(origin, layout, 5, InventoryStatus(plan, stored),
                stored ? PlannerUi.Muted : plan.Incomplete || plan.Missing > 0 ? PlannerUi.Amber : PlannerUi.Green, true);
            if (!open) continue;

            ImGui.PushID(fc.FcIdKey);
            if (!stored && this.configuration.GetFcPreferences(fc.FcIdKey).FarmingBuildOverride is { } build)
                PlannerUi.WrappedText($"Farming build · {build} · Edit in Watchlist", PlannerUi.Teal);
            if (plan.IgnoreForCrafting)
                PlannerUi.WrappedText("Ignored for crafting · Stock still updates. Change this in Watchlist.", PlannerUi.Muted);
            else if (plan.WaitingForTracker)
                PlannerUi.WrappedText("Previously tracked submarines are unavailable. Waiting for Tracker before estimating shortages.", PlannerUi.Amber);
            var planned = plan.Refits.Count(sub => sub.IsPlanned);
            if (planned > 0)
                PlannerUi.WrappedText($"{fc.Submarines.Count} tracked · {planned} planned from rank 1 · Change fleet size in Watchlist", PlannerUi.Teal);
            if (fc.GameFreeCompanyId is null or 0)
                PlannerUi.WrappedText("No game FC ID. Link a manual plan in Watchlist to count stored parts.", PlannerUi.Amber);
            else
            {
                var tabs = plan.Sources.Count(s => s.IsChest);
                var characters = plan.Sources.Count(s => s.IsCharacter);
                var retainers = plan.Sources.Count(s => s.IsRetainer);
                PlannerUi.WrappedText($"Recorded {SourceCount(tabs, "chest tab")} · {SourceCount(characters, "character")} · {SourceCount(retainers, "retainer")} · — means unseen", PlannerUi.Muted);
            }
            DrawPartCounts(plan, stored, missingOnly);
            if (stored) DrawPartSources(plan);
            else DrawRefits(plan, missingOnly, planned);
            ImGui.Spacing();
            ImGui.PopID();
        }
    }

    private bool DrawIgnoredCompanies(InventoryCache cache)
    {
        var ignored = cache.Plans.Length - cache.CraftingPlans.Length;
        if (ignored == 0) return false;
        PlannerUi.WrappedText($"{SourceCount(ignored, "FC")} ignored for crafting. Stock is still available in Stored parts.", PlannerUi.Muted);
        PlannerUi.SameLineIfFits("Edit watchlist");
        if (ImGui.SmallButton("Edit watchlist"))
        {
            this.inventoryView = InventoryView.Watchlist;
            this.watchlistSearch = string.Empty;
        }
        // Avoid reporting a clean bill of materials when every visible FC opted out.
        return cache.CraftingPlans.Length == 0;
    }

    private static string SourceCount(int count, string label) => $"{count} {label}{(count == 1 ? "" : "s")}";

    private static string StoredTotal(PartPlan plan, PartSourceKind kind)
        => plan.StoredTotal(kind)?.ToString("N0") ?? "—";

    private static string InventoryStatus(PartPlan plan, bool stored)
    {
        if (stored) return FormatIncomeDate(plan.Sources.Max(source => (DateTimeOffset?)source.ObservedAtUtc));
        if (plan.WaitingForTracker) return "Awaiting sync";
        if (plan.Incomplete) return "Check builds";
        if (plan.Missing == 0) return "0";
        return plan.Sources.Length == 0 ? $"Up to {plan.Missing}" : plan.Missing.ToString("N0");
    }

    private static void DrawPartCounts(PartPlan plan, bool stored, bool missingOnly)
    {
        var rows = plan.Parts.Where(p => stored ? p.Stored > 0 : missingOnly ? p.Missing > 0 : p.Needed > 0).ToArray();
        if (rows.Length == 0)
        {
            if (stored && plan.Sources.Length > 0) PlannerUi.WrappedText("No parts in the recorded sources.", PlannerUi.Muted);
            return;
        }
        var compact = !stored && ImGui.GetContentRegionAvail().X < 630 * ImGuiHelpers.GlobalScale;
        List<ResponsiveTableColumn> columns = [
            new("Part", rows.Select(p => SubmarineParts.Name(p.PartId)), 110, 270, Flexible: true, FillRemaining: true),
        ];
        if (!stored)
        {
            columns.Add(new("Need", [], 48, 80));
            columns.Add(new("Reuse", [], 55, 85));
        }
        if (compact)
            columns.Add(new("Stored", [], 58, 95));
        else
        {
            columns.Add(new("Chest", [], 55, 85));
            columns.Add(new("Bags", [], 48, 85));
            columns.Add(new("Retainers", [], 76, 110));
        }
        columns.Add(new(stored ? "Total" : "Missing", [], 70, 120));
        if (!BeginIncomeDetailTable(stored ? "stock" : "requirements", rows.Length, 1.., columns.ToArray())) return;
        foreach (var part in rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(SubmarineParts.Name(part.PartId));
            if (part.Stored > 0)
                PlannerUi.Tooltip(string.Join("\n", plan.Sources.Where(s => s.Counts.ContainsKey(part.PartId))
                    .Select(s => $"{PartSourceName(s)} · {s.Counts[part.PartId]}")));
            if (!stored)
            {
                DrawTableText(part.Needed.ToString(), true);
                DrawTableText(part.Reused.ToString(), true);
            }
            if (compact)
                DrawTableText(plan.Sources.Length > 0 ? part.Stored.ToString("N0") : "—", true);
            else
            {
                DrawTableText(part.Chest?.ToString("N0") ?? "—", true);
                DrawTableText(part.Characters?.ToString("N0") ?? "—", true);
                DrawTableText(part.Retainers?.ToString("N0") ?? "—", true);
            }
            ImGui.PushStyleColor(ImGuiCol.Text, stored ? PlannerUi.Teal : part.Missing > 0 ? PlannerUi.Amber : PlannerUi.Green);
            DrawTableText(stored ? part.Stored.ToString("N0") :
                plan.Sources.Length == 0 && part.Missing > 0 ? $"Up to {part.Missing}" : part.Missing.ToString(), true);
            ImGui.PopStyleColor();
        }
        ImGui.EndTable();
    }

    private static void DrawRefits(PartPlan plan, bool missingOnly, int planned)
    {
        var showedStarters = false;
        foreach (var refit in plan.Refits)
        {
            // All unbuilt submarines start from the same rank and use the same profile.
            if (refit.IsPlanned && showedStarters) continue;
            showedStarters |= refit.IsPlanned;
            var sub = refit.Submarine;
            var label = refit.IsPlanned ? SourceCount(planned, "planned submarine") : $"{sub.Name} · R{sub.Rank}";
            if (refit.Warning is not null)
            {
                PlannerUi.WrappedText($"{label} · Excluded. {refit.Warning}", PlannerUi.Amber);
                continue;
            }
            if (missingOnly) continue;
            if (refit.Paused)
            {
                PlannerUi.WrappedText($"{label} · Paused", PlannerUi.Muted);
                continue;
            }
            var fitted = refit.IsPlanned ? label : $"{label} {CurrentBuildCodeFormatter.Format(SubmarineParts.Format(sub.BuildParts))}";
            var path = string.Join(" → ", refit.Changes.Select(step => $"R{step.Rank} {step.Build}"));
            PlannerUi.WrappedText(fitted + (path.Length == 0 ? " · No changes" : $" → {path}"), PlannerUi.Teal);
            foreach (var step in refit.Changes)
            {
                var when = step.Rank == sub.Rank ? refit.IsPlanned ? "Start" : "Now" : $"R{step.Rank}";
                if (refit.IsPlanned && planned > 1) when += " per sub";
                var fit = string.Join(", ", step.Added.Select(SubmarineParts.Name));
                var remove = string.Join(", ", step.Removed.Select(SubmarineParts.Name));
                PlannerUi.WrappedText($"{when} · Fit {fit}" + (remove.Length == 0 ? "" : $" · Remove {remove}"), PlannerUi.Muted);
            }
        }
    }

    private static string PartSourceName(PartObservation source)
        => source.IsChest ? $"FC chest · Tab {source.ChestTab}"
            : source.IsCharacter ? $"Bags · {source.CharacterName} @ {source.World}"
            : $"{source.RetainerName} · {source.CharacterName} @ {source.World}";

    private void DrawPartSources(PartPlan plan)
    {
        foreach (var source in plan.Sources)
        {
            ImGui.Separator();
            ImGui.PushID(source.SourceKey.ToString());
            PlannerUi.WrappedText(PartSourceName(source), PlannerUi.Teal);
            var live = source.IsCharacter && this.partInventory.LiveCharacterId == source.CharacterId;
            var observed = live ? "Current character" : FormatIncomeDate(source.ObservedAtUtc);
            PlannerUi.SameLineIfFits(observed);
            ImGui.TextColored(PlannerUi.Muted, observed);
            var items = source.Counts.OrderBy(pair => pair.Key)
                .Select(pair => $"{pair.Value} × {SubmarineParts.Name(pair.Key)}");
            PlannerUi.WrappedText(source.Counts.Count == 0 ? "Empty" : string.Join(" · ", items));
            if (live)
            {
                if (this.confirmForgetParts?.SourceKey == source.SourceKey) this.confirmForgetParts = null;
            }
            else if (this.confirmForgetParts is { } pending && pending.SourceKey == source.SourceKey &&
                pending.FreeCompanyId == source.FreeCompanyId)
            {
                PlannerUi.WrappedText(source.IsCharacter
                    ? "Forget this character’s bag record? Their retainers stay recorded. Logging in will refresh the bags."
                    : "Forget this local record? Close the inventory first. In-game items stay in place.", PlannerUi.Amber);
                var changed = pending.ObservedAtUtc != source.ObservedAtUtc;
                if (changed) PlannerUi.WrappedText("This record has updated. Close the source, then cancel and try again.", PlannerUi.Amber);
                ImGui.BeginDisabled(this.partInventory.StorageStatus.WritesBlocked || changed);
                if (ImGui.SmallButton("Confirm forget"))
                {
                    this.partInventory.ForgetObservation(pending);
                    this.confirmForgetParts = null;
                }
                ImGui.EndDisabled();
                ImGui.SameLine();
                if (ImGui.SmallButton("Cancel")) this.confirmForgetParts = null;
            }
            else
            {
                ImGui.BeginDisabled(this.partInventory.StorageStatus.WritesBlocked);
                if (ImGui.SmallButton("Forget")) this.confirmForgetParts = source;
                ImGui.EndDisabled();
            }
            ImGui.PopID();
        }
    }
}
