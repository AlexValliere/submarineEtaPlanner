using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private const string RoutePickerId = "###setup-route-picker";
    private const int MaximumStops = 5;
    private long? routePickerSubmarineId;
    private readonly List<uint> routePickerStops = [];
    private string routePickerSearch = string.Empty;
    // Why each stop cannot join the route, kept until the route changes.
    private readonly Dictionary<uint, IReadOnlyList<string>> routePickerBlocks = [];
    private FcState? routePickerBlocksFc;
    private bool openRoutePicker;

    /// <summary>Starts from the pin, or from the route it would repeat.</summary>
    private void OpenRoutePicker(SubmarineState submarine)
    {
        this.routePickerSubmarineId = submarine.SubmarineId;
        SetStops(this.setupSubmarineDrafts.GetValueOrDefault(submarine.SubmarineId)?.PinnedFarmingRoute ?? submarine.LastRoute);
        this.routePickerSearch = string.Empty;
        this.openRoutePicker = true;
    }

    // The player picks stops. Their order follows from them, so there is nothing to arrange by hand.
    private void SetStops(IEnumerable<uint> stops)
    {
        var ordered = this.routeSelectionCatalog.OrderStops([.. stops]);
        this.routePickerStops.Clear();
        this.routePickerStops.AddRange(ordered);
        this.routePickerBlocks.Clear();
    }

    private void CloseRoutePicker()
    {
        this.routePickerSubmarineId = null;
        SetStops([]);
        this.openRoutePicker = false;
    }

    private void DrawRoutePicker()
    {
        if (this.openRoutePicker)
        {
            ImGui.OpenPopup(RoutePickerId);
            this.openRoutePicker = false;
        }
        var s = Kit.S;
        var fc = this.snapshot?.FreeCompanies.FirstOrDefault(item => item.FcIdKey == this.selectedSetupFcId);
        var submarine = fc?.Submarines.FirstOrDefault(item => item.SubmarineId == this.routePickerSubmarineId);
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(560f, 620f) * s, ImGui.GetWindowViewport().WorkSize - new Vector2(32f * s)), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal($"Farming route for {submarine?.Name ?? "this submarine"}{RoutePickerId}", ImGuiWindowFlags.NoSavedSettings)) return;
        if (fc is null || submarine is null)
        {
            PlannerUi.WrappedText("This submarine is no longer recorded.", PlannerTheme.Amber);
            if (ImGui.Button("Close")) Close();
            ImGui.EndPopup();
            return;
        }

        var build = this.catalog.ResolveBuild(submarine.BuildParts, submarine.Rank);
        PlannerUi.WrappedText($"Rank {submarine.Rank}, build {build?.Code ?? "unknown"}. Choose up to {MaximumStops} stops. They are put in the shortest order for you.", PlannerTheme.Muted);
        ImGui.Dummy(new Vector2(0, 2f * s));
        DrawStops();
        ImGui.Dummy(new Vector2(0, 1f * s));

        var validation = FarmingRoutePlanResolver.ValidatePin(fc, this.routePickerStops, build, this.routeSelectionCatalog);
        if (this.routePickerStops.Count == 0) PlannerUi.WrappedText("No stops yet. Add them from the list below.", PlannerTheme.Muted);
        else if (validation.IsRunnable)
            PlannerUi.WrappedText($"{(validation.CeruleumTanks is { } tanks ? Kit.Count(tanks, "tank") : "Unknown fuel")} for each send, " +
                $"{(validation.Duration is { } duration ? PlannerTime.Left(duration) : "unknown time")} at sea", PlannerTheme.Text);
        else foreach (var error in validation.Errors) PlannerUi.WrappedText(error, PlannerTheme.Amber);

        ImGui.Dummy(new Vector2(0, 2f * s));
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##route-search", "Find a stop by letter, name or map", ref this.routePickerSearch, 128);
        // Everything below the list, with a floor so a small game window scrolls the popup instead of squeezing the list away.
        var footer = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y * 2 + 3f * s;
        if (ImGui.BeginChild("route-stops", new Vector2(-1, Math.Max(140f * s, ImGui.GetContentRegionAvail().Y - footer)), false, ImGuiWindowFlags.NavFlattened))
            DrawDestinations(fc, submarine, build);
        ImGui.EndChild();
        ImGui.Dummy(new Vector2(0, 2f * s));

        ImGui.BeginDisabled(!validation.IsRunnable);
        if (PlannerUi.PrimaryButton("Pin this route"))
        {
            Apply(validation.Route);
            Close();
        }
        ImGui.EndDisabled();
        if (this.setupSubmarineDrafts.GetValueOrDefault(submarine.SubmarineId)?.PinnedFarmingRoute is { Count: > 0 })
        {
            ImGui.SameLine();
            if (ImGui.Button("Unpin"))
            {
                Apply(null);
                Close();
            }
            PlannerUi.Tooltip(submarine.LastRoute.Count > 0
                ? $"Go back to repeating the last route you sent: {FormatCompactRoute(FarmingRoutePlanResolver.OrderedLastRoute(submarine, this.routeSelectionCatalog))}" : "Go back to repeating the last route you send");
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancel")) Close();
        ImGui.EndPopup();

        void Apply(IReadOnlyList<uint>? route) => EditSubmarine(submarine.SubmarineId,
            this.setupSubmarineDrafts.GetValueOrDefault(submarine.SubmarineId, SubmarineSetupDraft.Automatic).WithPinnedFarmingRoute(route));

        void Close()
        {
            CloseRoutePicker();
            ImGui.CloseCurrentPopup();
        }
    }

    private void DrawStops()
    {
        var s = Kit.S;
        var stops = this.routePickerStops;
        var side = ImGui.GetFrameHeight();
        for (var index = 0; index < stops.Count; index++)
        {
            var origin = ImGui.GetCursorScreenPos();
            var right = origin.X + ImGui.GetContentRegionAvail().X;
            var y = origin.Y + (side - Kit.Line) / 2;
            Kit.Fill(origin, new Vector2(right, origin.Y + side), PlannerTheme.Input, 5);
            Kit.Text(origin.X + 10f * s, y, $"{index + 1}", Kit.Faint);
            var stop = this.routeSelectionCatalog.RouteDestinations.FirstOrDefault(item => item.SectorId == stops[index]);
            Kit.Text(origin.X + 34f * s, y, stop?.Code ?? "?", PlannerTheme.Text);
            Kit.Text(origin.X + 60f * s, y, Kit.Fit(stop is null ? this.catalog.PointName(stops[index]) : StopName(stop), right - origin.X - side - 72f * s), PlannerTheme.Muted);
            ImGui.SetCursorScreenPos(new Vector2(right - side, origin.Y));
            ImGui.PushID(index);
            var remove = Kit.IconButton("remove", FontAwesomeIcon.Times, "Remove");
            ImGui.PopID();
            ImGui.SetCursorScreenPos(new Vector2(origin.X, origin.Y + side + 3f * s));
            if (!remove) continue;
            SetStops(stops.Where((_, at) => at != index));
            break;
        }
    }

    private void DrawDestinations(FcState fc, SubmarineState submarine, SubmarineBuild? build)
    {
        var s = Kit.S;
        var search = this.routePickerSearch.Trim();
        // A route stays on one map, so once it has a stop the other maps are only in the way.
        var onMap = this.routePickerStops.Count == 0 ? null
            : this.routeSelectionCatalog.RouteDestinations.FirstOrDefault(stop => stop.SectorId == this.routePickerStops[0]);
        var maps = this.routeSelectionCatalog.RouteDestinations
            .Where(stop => onMap is null || stop.MapId == onMap.MapId)
            .Where(stop => fc.UnlockedPoints.Contains(stop.SectorId) && stop.RequiredRank <= submarine.Rank)
            .Where(stop => search.Length == 0 || stop.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                           stop.Code.Contains(search, StringComparison.OrdinalIgnoreCase) || stop.MapName.Contains(search, StringComparison.OrdinalIgnoreCase))
            .GroupBy(stop => (stop.MapId, stop.MapName))
            .OrderBy(map => map.Key.MapId)
            .ToArray();
        if (maps.Length == 0)
        {
            PlannerUi.WrappedText(fc.UnlockDataKnown ? "No unlocked stop matches this search and rank." : "Submarine Tracker has not recorded which stops this FC has unlocked.",
                fc.UnlockDataKnown ? PlannerTheme.Muted : PlannerTheme.Amber);
            return;
        }

        var height = 26f * s;
        foreach (var map in maps)
        {
            ImGui.Dummy(new Vector2(0, 2f * s));
            ImGui.TextColored(PlannerTheme.Muted, map.Key.MapName);
            if (onMap is not null)
            {
                ImGui.SameLine(0, 10f * s);
                ImGui.SetCursorPosY(ImGui.GetCursorPosY() - 2f * s);
                if (Kit.Link("other-map", "Use another map")) SetStops([]);
                PlannerUi.Tooltip("A route stays on one map. This removes the stops above.");
            }
            foreach (var stop in map)
            {
                var origin = ImGui.GetCursorScreenPos();
                var size = new Vector2(ImGui.GetContentRegionAvail().X - 4f * s, height);
                Row(stop, origin, size);
                ImGui.SetCursorScreenPos(origin);
                ImGui.Dummy(size);
                ImGui.SetCursorScreenPos(origin + new Vector2(0, height));
            }
            ImGui.Dummy(Vector2.One);
        }

        void Row(RouteDestination stop, Vector2 origin, Vector2 size)
        {
            var clicked = Kit.Hit($"##stop-{stop.SectorId}", origin, size);
            // Checking and drawing a stop is skipped out of sight. Focus needs the target there to scroll to it.
            if (!ImGui.IsItemVisible()) return;
            var chosen = this.routePickerStops.Contains(stop.SectorId);
            var errors = chosen ? [] : StopErrors(fc, build, stop.SectorId);
            var available = errors.Count == 0;
            if (clicked && available)
                SetStops(chosen ? this.routePickerStops.Where(item => item != stop.SectorId) : this.routePickerStops.Append(stop.SectorId));
            if (available && ImGui.IsItemHovered()) Kit.Fill(origin, origin + size, PlannerTheme.Input, 5);
            Kit.Focus(origin, origin + size);
            PlannerUi.Tooltip(chosen ? "On the route. Click to remove it." : available ? "Click to add it" : string.Join('\n', errors));
            var y = origin.Y + (size.Y - Kit.Line) / 2;
            var color = chosen ? PlannerTheme.Teal : available ? PlannerTheme.Text : Kit.Faint;
            Kit.Text(origin.X + 10f * s, y, stop.Code, color);
            var rank = $"Rank {stop.RequiredRank}";
            Kit.Text(origin.X + 44f * s, y, Kit.Fit(StopName(stop), size.X - 60f * s - Kit.W(rank)), color);
            Kit.TextRight(origin.X + size.X - 8f * s, y, chosen ? $"Stop {this.routePickerStops.IndexOf(stop.SectorId) + 1}" : rank, chosen ? color : Kit.Faint);
        }
    }

    private IReadOnlyList<string> StopErrors(FcState fc, SubmarineBuild? build, uint stop)
    {
        if (!ReferenceEquals(fc, this.routePickerBlocksFc)) this.routePickerBlocks.Clear();
        this.routePickerBlocksFc = fc;
        if (!this.routePickerBlocks.TryGetValue(stop, out var errors))
            this.routePickerBlocks[stop] = errors = FarmingRoutePlanResolver.ValidatePin(
                fc, this.routeSelectionCatalog.OrderStops([.. this.routePickerStops, stop]), build, this.routeSelectionCatalog).Errors;
        return errors;
    }

    // Game names end with the letter, which has a column of its own here.
    private static string StopName(RouteDestination stop)
        => stop.Name.EndsWith($" ({stop.Code})", StringComparison.Ordinal) ? stop.Name[..^(stop.Code.Length + 3)] : stop.Name;
}
