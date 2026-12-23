using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    /// <summary>What to do on this visit, submarine by submarine, then the leveling date and the fuel.</summary>
    private void DrawFleetDetail(FleetVisit visit, float left, float edge)
    {
        var s = Kit.S;
        var start = ImGui.GetCursorScreenPos();
        var right = edge - 14f * s;
        // The panel is drawn behind text whose height is only known afterwards.
        Kit.Draw.ChannelsSplit(2);
        Kit.Draw.ChannelsSetCurrent(1);

        var y = start.Y + 10f * s;
        y = Kit.Wrapped(left, y, FcLinksLeft(right) - left - 20f * s, visit.Instruction(this.fleetNow), PlannerTheme.Text) + 10f * s;
        DrawFcLinks(visit.Id, right, start.Y + 10f * s);
        if (visit.Fleet.Notice is { } notice)
            y = Kit.Wrapped(left, y - 4f * s, right - left, notice.Detail, notice.IsWaiting ? PlannerTheme.Muted : PlannerTheme.Amber) + 10f * s;

        foreach (var slot in visit.Slots) y = DrawFleetSubmarine(visit, slot, left, right, y);

        var label2 = left + 122f * s;
        if (visit.LevelingSummary(this.fleetNow) is { } leveling)
        {
            Kit.Rule(left, right, y - s, .8f);
            Kit.Text(left, y + 6f * s, "Leveling", PlannerTheme.Muted);
            var bottom = Kit.Wrapped(label2, y + 6f * s, right - label2, leveling, PlannerTheme.Text);
            PlannerUi.Tooltip(ForecastExplanation.Of(visit.Fleet));
            y = bottom + 8f * s;
        }
        if (visit.Fuel.HasFarming)
        {
            Kit.Rule(left, right, y - s, .8f);
            Kit.Text(left, y + 6f * s, "Fuel", PlannerTheme.Muted);
            y = DrawFleetFuel(visit, label2, right, y + 6f * s) + 8f * s;
        }
        y += 4f * s;

        Kit.Draw.ChannelsSetCurrent(0);
        Kit.FillBottom(start, new Vector2(edge, y), PlannerTheme.Panel, 6);
        Kit.Draw.ChannelsMerge();
        ImGui.SetCursorScreenPos(new Vector2(start.X, y + 6f * s));
        ImGui.Dummy(new Vector2(1, 0));
    }

    private static readonly (PlannerPage Page, string Label)[] FcLinks = [(PlannerPage.Unlocks, "Unlocks"), (PlannerPage.Income, "Income"), (PlannerPage.FcSetup, "Setup")];

    private IEnumerable<(PlannerPage Page, string Label)> OtherPages => FcLinks.Where(link => link.Page != this.currentPage);

    private float FcLinksLeft(float right) => right + 16f * Kit.S - OtherPages.Sum(link => Kit.W(link.Label) + 16f * Kit.S);

    /// <summary>The same FC on the other pages, on the first line of an open row.</summary>
    private void DrawFcLinks(string fcId, float right, float y)
    {
        var x = FcLinksLeft(right);
        foreach (var (page, label) in OtherPages)
        {
            ImGui.SetCursorScreenPos(new Vector2(x, y - 2f * Kit.S));
            if (Kit.Link($"fc-go-{page}-{fcId}", label)) RequestFcNavigation(fcId, page);
            x += Kit.W(label) + 16f * Kit.S;
        }
    }

    private (string Text, Vector4 Color) VisitStatus(VisitSlot slot) => slot.Kind switch
    {
        VisitSlotKind.Underway => ($"Back {PlannerTime.When(slot.Return.ReturnAtUtc!.Value, this.fleetNow)}", PlannerTheme.Muted),
        VisitSlotKind.Ready or VisitSlotKind.Send => (SlotLook(slot).Label, PlannerTheme.Teal),
        VisitSlotKind.ChooseRoute => ("In port", PlannerTheme.Amber),
        VisitSlotKind.Check => (SlotLook(slot).Label, PlannerTheme.Amber),
        _ => (SlotLook(slot).Label, PlannerTheme.Muted),
    };

    private float DrawFleetSubmarine(FleetVisit visit, VisitSlot slot, float left, float right, float top)
    {
        var s = Kit.S;
        var sub = slot.Submarine;
        var wide = right - left >= 620f * s;
        var rank = left + 122f * s;
        var role = rank + 92f * s;
        var time = role + (wide ? 72f * s : 0);
        var route = time + 112f * s;
        Kit.Rule(left, right, top - s, .8f);
        var y = top + 5f * s;
        Kit.Text(left, y, Kit.Fit(sub.Name, 116f * s), PlannerTheme.Text);
        Kit.Text(rank, y, sub.ProjectedRank is { } next && next > sub.Rank ? $"Rank {sub.Rank} → {next}" : $"Rank {sub.Rank}", PlannerTheme.Muted);
        if (wide) Kit.Text(role, y, sub.EffectiveRole.ToString(), PlannerTheme.Muted);
        var status = VisitStatus(slot);
        Kit.Text(time, y, status.Text, status.Color);
        DrawVisitRoute(slot, route, right, y);
        var bottom = y + Kit.Line;
        if (!string.IsNullOrWhiteSpace(slot.Row.Reason))
            bottom = Kit.Wrapped(rank, bottom + 2f * s, right - rank, slot.Row.Reason, PlannerTheme.Amber);
        if (Kit.Pointed(new Vector2(left, top), new Vector2(right, bottom + 5f * s)))
            DrawSubmarineTooltip(visit, slot);
        return bottom + 5f * s;
    }

    /// <summary>The route it is on, then the next one. Without room for both, the next one is what a player has to pick.</summary>
    private void DrawVisitRoute(VisitSlot slot, float left, float right, float y)
    {
        var current = slot.Row.CurrentRoute;
        var next = slot.Row.NextRoute;
        var again = current.Count > 0 && current.SequenceEqual(next);
        var plan = next.Count == 0 ? current.Count > 0 ? FormatCompactRoute(current) : slot.Row.ActionLabel
            : current.Count == 0 || again ? FormatCompactRoute(next)
            : $"{FormatCompactRoute(current)}, then {FormatCompactRoute(next)}";
        if (next.Count > 0 && current.Count > 0 && !again && Kit.W(plan) > right - left) plan = $"Then {FormatCompactRoute(next)}";
        var end = Kit.Text(left, y, Kit.Fit(plan, right - left), current.Count + next.Count > 0 ? PlannerTheme.Text : PlannerTheme.Muted);
        if (again && end + Kit.W("again") + 8f * Kit.S < right) Kit.Text(end + 8f * Kit.S, y, "again", Kit.Faint);
    }

    /// <summary>Everything known about one submarine, for the slot in the list and its line in the detail.</summary>
    private void DrawSubmarineTooltip(FleetVisit visit, VisitSlot slot)
    {
        var sub = slot.Submarine;
        var row = slot.Row;
        var result = sub.IsLeveling && !sub.IsTargetComplete
            ? visit.Fleet.Result?.PerSubResults.FirstOrDefault(item => item.SubmarineId == sub.SubmarineId) : null;
        PlannerUi.BeginTooltip(330f * Kit.S);
        PlannerUi.WrappedText(sub.Name);
        PlannerUi.WrappedText($"Rank {sub.Rank}, build {sub.CurrentBuild.Code}, {sub.AssignmentLabel.ToLowerInvariant()}", PlannerTheme.Muted);
        ImGui.Dummy(new Vector2(0, 5f * Kit.S));
        PlannerUi.WrappedText(slot.Return is { ReturnAtUtc: { } at } && (slot.Kind == VisitSlotKind.Underway || sub.IsReturnDue)
            ? $"{(sub.IsReturnDue ? "Back since" : "Back")} {PlannerTime.Exact(at)}" : sub.StateLabel);
        if (row.CurrentRoute.Count > 0) PlannerUi.WrappedText($"Now: {FormatRoute(row.CurrentRoute)}", PlannerTheme.Muted);
        if (row.NextRoute.Count > 0) PlannerUi.WrappedText($"{row.NextRouteLabel}: {FormatRoute(row.NextRoute)}", PlannerTheme.Muted);
        PlannerUi.WrappedText($"{RecommendedActionFormatter.Format(row.Action)}.".Replace("..", "."), PlannerTheme.Muted);
        if (sub.AlternativeRoutes.Count > 1)
            PlannerUi.WrappedText("The next route depends on which sectors this voyage discovers.", PlannerTheme.Muted);
        if (sub.IsLeveling)
        {
            ImGui.Dummy(new Vector2(0, 5f * Kit.S));
            if (!sub.IsInactiveInPort) PlannerUi.WrappedText($"Expected EXP: {sub.ExpectedExpLabel}", PlannerTheme.Muted);
            PlannerUi.WrappedText(sub.IsTargetComplete ? $"Rank {sub.EffectiveTargetRank} reached"
                : sub.TargetEtaAtUtc is { } eta ? $"Rank {sub.EffectiveTargetRank} around {PlannerTime.When(eta, this.fleetNow)}" +
                    (result is { IncludedInLevelingTarget: true, EtaForecast: { } range } &&
                        PlannerTime.Range(range.P10AtUtc, range.P90AtUtc, this.fleetNow) is { } span ? $", likely {span}" : "")
                : $"No date for rank {sub.EffectiveTargetRank} yet", PlannerTheme.Muted);
        }
        foreach (var reason in new[] { sub.CurrentBuild.UnavailableReason, row.Reason, result?.IncompleteReason }
                     .Where(reason => !string.IsNullOrWhiteSpace(reason)).Distinct())
            PlannerUi.WrappedText(reason!, PlannerTheme.Amber);
        PlannerUi.EndTooltip();
    }

    private float DrawFleetFuel(FleetVisit visit, float left, float right, float y)
    {
        var s = Kit.S;
        var fuel = visit.Fuel;
        var forecast = fuel.Forecast;
        var blocked = fuel.NeedsStockCheck || fuel.NeedsSetup || forecast.Status == FuelRunwayStatus.Unavailable;
        var link = fuel.NeedsStockCheck ? "Enter count" : "Fuel setup";
        var linkX = right - Kit.W(link);
        float bottom;
        if (blocked)
            bottom = Kit.Wrapped(left, y, linkX - left - 16f * s, fuel.NeedsStockCheck ? fuel.StockCheckMessage : fuel.UnavailableReason, PlannerTheme.Amber);
        else
        {
            // Recalculated with the rest of the page: a scheduled send can enter the month between fuel cache refreshes.
            var plan = FuelRunwayCalculator.CalculatePurchasePlan(forecast, fuel.Cycles, this.fleetNow);
            var refill = forecast.RefillBeforeUtc is { } by
                ? by <= this.fleetNow ? "Refill now. " : $"Refill by {PlannerTime.When(by, this.fleetNow)}. " : "";
            var rest = $"{forecast.StockBasis:N0} tanks, {forecast.TanksPerFullResend:N0} for each full send." +
                (plan?.OneMonth > 0 ? $" Buy {plan.OneMonth:N0} to cover a month." : "");
            var x = Kit.Text(left, y, refill, forecast.Status == FuelRunwayStatus.Healthy ? PlannerTheme.Text : FuelStatusColor(fuel));
            if (x + Kit.W(rest) <= linkX - 16f * s)
            {
                Kit.Text(x, y, rest, PlannerTheme.Muted);
                bottom = y + Kit.Line;
            }
            else bottom = Kit.Wrapped(left, refill.Length == 0 ? y : y + Kit.Line, linkX - left - 16f * s, rest, PlannerTheme.Muted);
            if (Kit.Pointed(new Vector2(left, y), new Vector2(linkX - 16f * s, bottom)))
                DrawFuelTooltip(fuel, plan);
        }
        ImGui.SetCursorScreenPos(new Vector2(linkX, y - 2f * s));
        if (Kit.Link($"fleet-fuel-{visit.Id}", link, blocked ? PlannerTheme.Amber : null))
            RequestFcNavigation(visit.Id, PlannerPage.FcSetup, fuel: true);
        return bottom;
    }

    private void DrawFuelTooltip(FleetFuelPresentation fuel, FuelPurchasePlan? plan)
    {
        var forecast = fuel.Forecast;
        var source = FuelStockPresentation.Describe(fuel.Stock, this.fleetNow);
        PlannerUi.BeginTooltip(330f * Kit.S);
        PlannerUi.WrappedText(source.ResultLine);
        if (source.DetailLine is { } age) PlannerUi.WrappedText(age, PlannerTheme.Muted);
        ImGui.Dummy(new Vector2(0, 5f * Kit.S));
        PlannerUi.WrappedText($"{forecast.Reserve:N0} kept as safety stock, {forecast.TanksPerDay:N1} used per day.", PlannerTheme.Muted);
        if (fuel.LevelingNote is { } leveling) PlannerUi.WrappedText(leveling, PlannerTheme.Muted);
        PlannerUi.WrappedText($"{Kit.Count(forecast.FullFleetSendsRemaining, "full send")} left" + (fuel.LevelingCount > 0 ? " with the next routes" : "") +
            (forecast.ApproximateRunway is { } runway ? $", about {PlannerTime.Left(runway)} before the safety stock." : "."), PlannerTheme.Muted);
        if (plan is not null)
        {
            ImGui.Dummy(new Vector2(0, 5f * Kit.S));
            PlannerUi.WrappedText($"To buy: {plan.OneMonth:N0} for 1 month, {plan.ThreeMonths:N0} for 3, {plan.SixMonths:N0} for 6, {plan.TwelveMonths:N0} for 12.");
        }
        if (fuel.UncountedNote is { } uncounted) PlannerUi.WrappedText(uncounted, PlannerTheme.Amber);
        foreach (var warning in forecast.Warnings) PlannerUi.WrappedText(warning, PlannerTheme.Amber);
        PlannerUi.EndTooltip();
    }
}
