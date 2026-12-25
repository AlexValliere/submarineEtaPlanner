using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    // Labels change by the minute, so a quarter of a second is invisible and keeps this work off most frames.
    private static readonly TimeSpan FleetVisitLifetime = TimeSpan.FromMilliseconds(250);
    private static readonly OperationsView[] FleetRoles = [OperationsView.AllFleets, OperationsView.Leveling, OperationsView.Farming];
    private enum OperationsLayout { Fleets, Timeline, Shopping }

    private OperationsLayout operationsLayout;
    private OperationsAttentionFilter attentionFilter;
    private FleetVisit[] fleetVisits = [];
    private EtaPlannerSnapshot? fleetVisitSource;
    private DateTimeOffset fleetNow;

    private TimeSpan ReturnWindow => TimeSpan.FromHours(this.configuration.OperationsReturnWindowHours);

    // The sidebar counts and the Fleet page describe the same instant.
    private void UpdateFleetVisits()
    {
        var now = DateTimeOffset.UtcNow;
        if (this.snapshot is not { } current)
        {
            this.fleetVisits = [];
            this.fleetNow = now;
        }
        else if (!ReferenceEquals(this.fleetVisitSource, current) || now < this.fleetNow || now - this.fleetNow >= FleetVisitLifetime)
        {
            if (!ReferenceEquals(this.fleetVisitSource, current)) CatchUpTankCounts(current, now);
            var tanks = this.getFuelObservations();
            var wallets = this.getGilBalances().Characters;
            this.fleetNow = now;
            this.fleetVisits = CreateProjections(current, now).Select(fc =>
            {
                var fuel = GetFuelPresentation(fc, now);
                return FleetVisit.Create(fc, fuel, FleetCharacter.Resolve(fc.State, fuel.Stock, tanks, wallets), now);
            }).ToArray();
        }
        this.fleetVisitSource = this.snapshot;
#if PLANNER_DEV
        this.drawFleetCount = this.fleetVisits.Length;
#endif
    }

    private void DrawFleetPage()
    {
        if (this.fleetVisits.Length > 0) DrawFleetControls();
        var current = EnsureFleetSnapshot();
        if (current is null) return;
        DrawFleetNotices(current);
        DrawFuelStorageNotice();
        if (DrawNoVisibleFreeCompanies(current)) return;

        var kept = FleetPresentationFiltering.MatchingFleets(this.fleetVisits.Select(visit => visit.Fleet), FleetRole, this.fcSearch)
            .Select(fc => fc.State.FcIdKey).ToHashSet();
        var visits = this.fleetVisits.Where(visit => kept.Contains(visit.Id)).ToArray();
        // Attention filters narrow the list only. The other views add up every FC that matches the search and role.
        if (this.operationsLayout == OperationsLayout.Fleets) visits = DrawAttentionChips(visits);
        if (visits.Length == 0)
        {
            DrawNoFleetMatches();
            return;
        }
        if (this.operationsLayout == OperationsLayout.Fleets) DrawFleetList(visits);
        else if (this.operationsLayout == OperationsLayout.Timeline) DrawTimeline(visits);
        else
        {
            if (ImGui.BeginChild("fleet-shopping", new Vector2(-1, -1), false))
                DrawFuelShoppingList(visits.Select(visit => visit.Fleet).ToArray(), visits.ToDictionary(visit => visit.Id, visit => visit.Fuel), this.fleetNow);
            ImGui.EndChild();
        }
    }

    private FleetMode? FleetRole => this.configuration.OperationsView switch
    {
        OperationsView.Leveling => FleetMode.Leveling,
        OperationsView.Farming => FleetMode.Farming,
        _ => null,
    };

    // One row beside the title: which view, then everything that narrows what all three views show.
    private void DrawFleetControls()
    {
        var s = Kit.S;
        ImGui.SameLine(0, 18f * s);
        this.operationsLayout = (OperationsLayout)Kit.Segments("fleet-view", (int)this.operationsLayout, "List", "Timeline", "Fuel to buy");
        var role = this.configuration.OperationsView == OperationsView.AllFleets ? null : $"{this.configuration.OperationsView} only";
        var gap = 6f * s;
        var right = ImGui.GetWindowWidth();
        var options = ImGui.GetFrameHeight() + gap;
        var chip = role is null ? 0 : Kit.ClearableWidth(role) + gap;
        ImGui.SameLine();
        var room = right - ImGui.GetCursorPosX() - options - chip;
        var search = Math.Clamp(room, 90f * s, 210f * s);
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), right - options - search - chip));
        if (role is not null)
        {
            if (Kit.Clearable("fleet-role-clear", role, "Show every FC again")) SaveFleetRole(OperationsView.AllFleets);
            ImGui.SameLine(0, gap);
        }
        ImGui.SetNextItemWidth(search);
        ImGui.InputTextWithHint("##fleet-search", "Find an FC or submarine", ref this.fcSearch, 100);
        PlannerUi.Tooltip("Search by FC tag, world or submarine name");
        ImGui.SameLine(0, gap);
        if (Kit.IconButton("fleet-options", FontAwesomeIcon.SlidersH, "View options")) ImGui.OpenPopup("fleet-options-popup");
        ImGui.SetNextWindowPos(ImGui.GetItemRectMax() + new Vector2(0, 5f * s), ImGuiCond.Appearing, new Vector2(1, 0));
        if (!ImGui.BeginPopup("fleet-options-popup")) return;
        ImGui.TextColored(PlannerTheme.Muted, "Show FCs with");
        var selected = Array.IndexOf(FleetRoles, this.configuration.OperationsView);
        var chosen = Kit.Segments("fleet-role", selected, "Any role", "Leveling", "Farming");
        if (chosen != selected) SaveFleetRole(FleetRoles[chosen]);
        if (this.operationsLayout == OperationsLayout.Fleets)
        {
            ImGui.Spacing();
            ImGui.TextColored(PlannerTheme.Muted, "Highlight returns within");
            DrawReturnWindow("fleet-window");
        }
        ImGui.EndPopup();
    }

    private void SaveFleetRole(OperationsView view)
    {
        this.configuration.OperationsView = view;
        this.saveConfiguration();
    }

    private void DrawReturnWindow(string id)
    {
        var hours = OperationsReturnWindowPreferences.SupportedHours;
        var selected = hours.TakeWhile(hour => hour != this.configuration.OperationsReturnWindowHours).Count();
        var chosen = Kit.Segments(id, selected, hours.Select(hour => $"{hour}h").ToArray());
        if (chosen == selected) return;
        this.configuration.OperationsReturnWindowHours = hours[chosen];
        this.saveConfiguration();
    }

    private void DrawNoFleetMatches()
    {
        ImGui.Dummy(new Vector2(0, 16f * Kit.S));
        ImGui.TextColored(PlannerTheme.Muted, "No FC matches this search and these filters.");
        var clear = Kit.Link("fleet-clear", "Show every FC", PlannerTheme.Teal);
        if (!string.IsNullOrWhiteSpace(this.fcSearch))
        {
            ImGui.SameLine(0, 18f * Kit.S);
            DrawMissingFc(countHidden: true);
        }
        if (!clear) return;
        this.attentionFilter = OperationsAttentionFilter.None;
        this.fcSearch = string.Empty;
        SaveFleetRole(OperationsView.AllFleets);
    }

    private FleetVisit[] DrawAttentionChips(FleetVisit[] visits)
    {
        var hours = this.configuration.OperationsReturnWindowHours;
        ReadOnlySpan<(OperationsAttentionFilter Filter, string Label, Vector4 Color, string Help)> chips =
        [
            (OperationsAttentionFilter.None, "All", PlannerTheme.Muted, "Every FC"),
            (OperationsAttentionFilter.Collect, "Ready", PlannerTheme.Teal, "FCs with a submarine to collect, send or check now"),
            (OperationsAttentionFilter.ReturningSoon, $"Within {hours}h", PlannerTheme.Text, $"FCs with a submarine back in the next {Kit.Count(hours, "hour")}. Change this in view options."),
            (OperationsAttentionFilter.LowFuel, "Low fuel", PlannerTheme.Red, "FCs that need more ceruleum tanks within a week"),
            (OperationsAttentionFilter.CheckStock, "Recount fuel", PlannerTheme.Amber, "FCs whose tanks have to be counted again, usually because a submarine left after the last count"),
            (OperationsAttentionFilter.NeedsSetup, "Finish setup", PlannerTheme.Amber, "Farming FCs without a tank count or a usable route"),
        ];
        var gap = 5f * Kit.S;
        for (var index = 0; index < chips.Length; index++)
        {
            var (filter, label, color, help) = chips[index];
            if (index > 0) PlannerUi.SameLineIfFits($"{label} 00", 12f * Kit.S);
            // Every chip counts FCs, so its number is the number of rows it leaves.
            if (Kit.Chip($"fleet-filter-{filter}", label, visits.Count(visit => visit.Matches(filter, this.fleetNow, ReturnWindow)), this.attentionFilter == filter, color))
                this.attentionFilter = this.attentionFilter == filter ? OperationsAttentionFilter.None : filter;
            PlannerUi.Tooltip(help);
        }
        return visits.Where(visit => visit.Matches(this.attentionFilter, this.fleetNow, ReturnWindow)).ToArray();
    }

    private readonly record struct FleetColumns(float Star, float Name, float World, float Slots, float SlotWidth, float SlotGap, float Back,
        float Who, float WhoWidth, float Fuel, float FuelWidth, float Right)
    {
        // Sized by the longest tag and world on screen, then shared by every row.
        internal static FleetColumns Measure(float left, float width, IReadOnlyList<FleetVisit> visits)
        {
            var s = Kit.S;
            float Widest(Func<FleetVisit, string> text, float minimum, float maximum)
                => Math.Clamp(visits.Max(visit => Kit.W(text(visit))) + 12f * s, minimum * s, maximum * s);
            var spare = Math.Max(0, width / s - 830f);
            var right = left + width - 8f * s;
            var name = left + 28f * s;
            var world = name + Widest(visit => visit.Fleet.State.FreeCompanyTag, 46f, 80f);
            var slots = world + Widest(visit => visit.Fleet.State.World, 60f, 104f);
            var gap = 4f * s;
            var slot = Math.Min(62f + spare * .08f, 84f) * s;
            var back = slots + (slot + gap) * 4 + 12f * s;
            var fuelWidth = 104f * s;
            var fuel = right - 18f * s - fuelWidth;
            var who = back + 84f * s;
            var whoWidth = fuel - who - 14f * s;
            return new(left, name, world, slots, slot, gap, back, who, whoWidth >= 90f * s ? whoWidth : 0, fuel, fuelWidth, right);
        }
    }

    private void DrawFleetList(FleetVisit[] visits)
    {
        var s = Kit.S;
        var columns = FleetColumns.Measure(ImGui.GetCursorScreenPos().X, ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize, visits);
        var y = ImGui.GetCursorScreenPos().Y + 2f * s;
        Kit.Text(columns.Name, y, "FC", Kit.Faint);
        Kit.Text(columns.Slots, y, "Submarines, next back first", Kit.Faint);
        Kit.Text(columns.Back, y, "All back", Kit.Faint);
        if (columns.WhoWidth > 0) Kit.Text(columns.Who, y, "Log in as", Kit.Faint);
        Kit.Text(columns.Fuel, y, "Fuel", Kit.Faint);
        ImGui.Dummy(new Vector2(1, Kit.Line + 2f * s));

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        if (ImGui.BeginChild("fleet-list", new Vector2(-1, -1), false, ImGuiWindowFlags.NavFlattened))
        {
            foreach (var (group, members) in FleetVisit.GroupByAction(visits, this.fleetNow, ReturnWindow, visit => IsFavorite(visit.Fleet)))
            {
                DrawFleetGroupHeader(columns, group, members);
                foreach (var visit in members) DrawFleetRow(visit, columns);
            }
            ImGui.Dummy(new Vector2(1, 8f * s));
            // With a search or filter on, FCs are left out on purpose.
            if (this.attentionFilter == OperationsAttentionFilter.None && FleetRole is null && string.IsNullOrWhiteSpace(this.fcSearch))
            {
                ImGui.SetCursorScreenPos(new Vector2(columns.Name, ImGui.GetCursorScreenPos().Y));
                DrawMissingFc(countHidden: true);
                ImGui.Dummy(new Vector2(1, 8f * s));
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
    }

    private void DrawFleetGroupHeader(FleetColumns columns, FleetVisitGroup group, FleetVisit[] visits)
    {
        var companies = Kit.Count(visits.Length, "FC");
        var hours = this.configuration.OperationsReturnWindowHours;
        var (title, detail) = group switch
        {
            FleetVisitGroup.ReadyNow => ("Ready now", $"{Kit.Count(visits.Sum(visit => visit.ReadyCount), "submarine")} on {companies}"),
            FleetVisitGroup.Soon => (hours == 1 ? "Next hour" : $"Next {hours} hours",
                $"{Kit.Count(visits.Sum(visit => visit.ReturningWithin(this.fleetNow, ReturnWindow)), "submarine")} on {companies}"),
            FleetVisitGroup.Later => ("Later", companies),
            _ => ("Nothing under way", companies),
        };
        var origin = ImGui.GetCursorScreenPos();
        var height = 30f * Kit.S;
        var y = origin.Y + height - Kit.Line - 5f * Kit.S;
        var x = Kit.Text(columns.Star + 6f * Kit.S, y, title, group == FleetVisitGroup.ReadyNow ? PlannerTheme.Teal : PlannerTheme.Text);
        x = Kit.Text(x + 10f * Kit.S, y, detail, PlannerTheme.Muted);
        Kit.Rule(x + 12f * Kit.S, columns.Right, y + Kit.Line / 2 + Kit.S, .8f);
        ImGui.Dummy(new Vector2(1, height));
    }

    private void DrawFleetRow(FleetVisit visit, FleetColumns columns)
    {
        var s = Kit.S;
        var height = 32f * s;
        var origin = ImGui.GetCursorScreenPos();
        var end = new Vector2(columns.Right, origin.Y + height);
        var key = $"fleet:{visit.Id}";
        var open = this.expandedSubmarines.Contains(key);
        if (!ImGui.IsRectVisible(origin, end) && !open)
        {
            // Only the drawing is skipped out of sight. Focus needs the target there to scroll to it.
            if (RowTarget()) this.expandedSubmarines.Add(key);
            ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
            return;
        }
        var hovered = Kit.Pointed(origin, end);
        if (open) Kit.Fill(origin, end, PlannerTheme.Input, 6);
        else if (hovered) Kit.Fill(origin, end, PlannerTheme.Panel, 5);
        else Kit.Rule(columns.Name, columns.Right, end.Y, .38f);
        DrawPin(visit.Id, origin + new Vector2(2f * s, 0), height, hovered);
        // Beside the star, not under it: overlapping targets trap keyboard and gamepad focus between them.
        if (RowTarget() && !this.expandedSubmarines.Add(key))
            this.expandedSubmarines.Remove(key);
        Kit.Focus(origin, end);

        var state = visit.Fleet.State;
        var y = origin.Y + (height - Kit.Line) / 2;
        Kit.Text(columns.Name, y, Kit.Fit(state.FreeCompanyTag, columns.World - columns.Name - 6f * s), PlannerTheme.Text);
        Kit.Text(columns.World, y, Kit.Fit(string.IsNullOrWhiteSpace(state.World) ? "–" : state.World, columns.Slots - columns.World - 6f * s), PlannerTheme.Muted);
        DrawVisitSlots(visit, columns, origin.Y, height);
        Kit.Text(columns.Back, y, visit.LastReturnAtUtc is { } back ? PlannerTime.When(back, this.fleetNow) : visit.ReadyCount > 0 ? "now" : "–", PlannerTheme.Muted);
        if (columns.WhoWidth > 0)
        {
            Kit.Text(columns.Who, y, visit.Character is { } who ? Kit.Fit(who.Name, columns.WhoWidth) : "–", visit.Character is null ? Kit.Faint : PlannerTheme.Muted);
            RowTooltip(columns.Who, columns.WhoWidth, visit.Character?.Reason ?? "No character seen in this FC yet. Log in on one to record it.");
        }
        DrawVisitFuel(visit.Fuel, columns, origin.Y, height);
        if (visit.Fuel.HasFarming)
            RowTooltip(columns.Fuel, columns.FuelWidth, visit.Fuel.NeedsStockCheck ? visit.Fuel.StockCheckMessage
                : visit.Fuel.Forecast.Status == FuelRunwayStatus.Unavailable || visit.Fuel.NeedsSetup ? visit.Fuel.UnavailableReason
                : visit.Fuel.Forecast.RefillBeforeUtc is { } refill ? $"Refill by {PlannerTime.When(refill, this.fleetNow)}" : "Enough for as far as the forecast looks");
        Kit.Icon(new Vector2(columns.Right - 11f * s, origin.Y + height / 2), open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight,
            hovered || open ? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Muted, .35f));
        ImGui.SetCursorScreenPos(new Vector2(origin.X, end.Y));
        if (open) DrawFleetDetail(visit, columns.Name, columns.Right);

        bool RowTarget() => Kit.Hit($"##{key}", origin + new Vector2(PinWidth * s, 0), new Vector2(columns.Right - origin.X - PinWidth * s, height));
        void RowTooltip(float x, float width, string text)
        {
            if (!Kit.Pointed(new Vector2(x, origin.Y), new Vector2(x + width, end.Y))) return;
            PlannerUi.BeginTooltip(280f * s);
            PlannerUi.WrappedText(text);
            PlannerUi.EndTooltip();
        }
    }

    private const float PinWidth = 25f;

    private void DrawPin(string fcId, Vector2 origin, float rowHeight, bool rowHovered, string place = "at the top of its group")
    {
        var preference = this.configuration.GetFcPreferences(fcId);
        var side = 22f * Kit.S;
        var min = new Vector2(origin.X, origin.Y + (rowHeight - side) / 2);
        if (Kit.Hit($"##pin-{fcId}", min, new Vector2(side)))
        {
            preference.Favorite = !preference.Favorite;
            this.saveConfiguration();
        }
        var hovered = ImGui.IsItemHovered();
        PlannerUi.Tooltip(preference.Favorite ? "Remove from favorites" : $"Favorite: keep {place}");
        Kit.Focus(min, min + new Vector2(side));
        // An empty star on every row is noise. Show it where it is set, or can be set.
        if (preference.Favorite || rowHovered || hovered)
            Kit.Icon(min + new Vector2(side / 2), FontAwesomeIcon.Star, preference.Favorite ? PlannerTheme.WithAlpha(PlannerTheme.Text, .8f)
                : hovered ? PlannerTheme.Muted : PlannerTheme.WithAlpha(PlannerTheme.Muted, .35f));
    }

    private void DrawVisitSlots(FleetVisit visit, FleetColumns columns, float top, float height)
    {
        var inset = 5f * Kit.S;
        for (var index = 0; index < 4; index++)
        {
            var min = new Vector2(columns.Slots + index * (columns.SlotWidth + columns.SlotGap), top + inset);
            var max = new Vector2(min.X + columns.SlotWidth, top + height - inset);
            if (index >= visit.Slots.Count)
            {
                // A slot this FC does not have keeps the columns aligned without asking for attention.
                Kit.Draw.AddCircleFilled((min + max) / 2, 1.6f * Kit.S, Kit.U(PlannerTheme.Border));
                continue;
            }
            var slot = visit.Slots[index];
            var (label, fill, ink) = SlotLook(slot);
            if (fill is { } color) Kit.Fill(min, max, color, 4);
            Kit.TextCenter((min.X + max.X) / 2, top + (height - Kit.Line) / 2, label, ink);
            if (Kit.Pointed(min, max)) DrawSubmarineTooltip(visit, slot);
        }
    }

    private (string Label, Vector4? Fill, Vector4 Ink) SlotLook(VisitSlot slot) => slot.Kind switch
    {
        VisitSlotKind.Ready => ("Ready", PlannerTheme.Teal, PlannerTheme.Sidebar),
        VisitSlotKind.Send => ("Send", PlannerTheme.Teal, PlannerTheme.Sidebar),
        VisitSlotKind.Check => ("Check", PlannerTheme.WithAlpha(PlannerTheme.Amber, .22f), PlannerTheme.Amber),
        VisitSlotKind.ChooseRoute => ("Route?", PlannerTheme.WithAlpha(PlannerTheme.Amber, .22f), PlannerTheme.Amber),
        VisitSlotKind.Underway when slot.Return.IsWithin(this.fleetNow, ReturnWindow) =>
            (PlannerTime.Left(slot.Return.ReturnAtUtc!.Value - this.fleetNow), PlannerTheme.WithAlpha(PlannerTheme.Teal, .17f), PlannerTheme.Text),
        VisitSlotKind.Underway => (PlannerTime.Left(slot.Return.ReturnAtUtc!.Value - this.fleetNow), null, PlannerTheme.Muted),
        _ => (slot.Kind.ToString(), null, Kit.Faint),
    };

    private static void DrawVisitFuel(FleetFuelPresentation fuel, FleetColumns columns, float top, float height)
    {
        var x = columns.Fuel;
        var y = top + (height - Kit.Line) / 2;
        var (text, color) = !fuel.HasFarming ? ("–", Kit.Faint)
            : fuel.NeedsStockCheck ? ("Recount", PlannerTheme.Amber)
            : fuel.NeedsSetup ? ("Not set up", PlannerTheme.Amber)
            : fuel.Forecast.Status == FuelRunwayStatus.Unavailable ? ("No estimate", PlannerTheme.Amber)
            : (Kit.Count(fuel.Forecast.FullFleetSendsRemaining, "send"), FuelStatusColor(fuel));
        if (fuel.HasFarming && !fuel.NeedsStockCheck && !fuel.NeedsSetup && fuel.Forecast.Status != FuelRunwayStatus.Unavailable)
        {
            var bar = 28f * Kit.S;
            Kit.Bar(x, top + height / 2 - 1.5f * Kit.S, bar, 4f * Kit.S, fuel.Forecast.FullFleetSendsRemaining / 12f, color);
            x += bar + 9f * Kit.S;
        }
        Kit.Text(x, y, text, color);
    }
}
