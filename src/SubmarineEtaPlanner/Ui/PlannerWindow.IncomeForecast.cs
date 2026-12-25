using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>What the farming submarines are expected to bring in, and the returns each number rests on.</summary>
public sealed partial class PlannerWindow
{
    private const string ForecastHelp = "For each farming submarine: its average return on its route over the last 90 days, and how often it sails. " +
        "That is the voyage plus the time under Resend after in Settings, or the submarine's own in FC setup. Later ranks and fuel are not part of it.";
    private readonly IncomeProjectionCache incomeProjectionCache = new();
    private readonly IncomeHistoryCache recentIncomeCache = new();
    private (DateTimeOffset At, string Search, bool PreviousRank) forecastKey;
    private ForecastView? forecastView;

    private sealed record ForecastView(IReadOnlyList<IncomeFcProjection> Fleets, IncomeProjectionTotals Totals, IReadOnlyDictionary<string, FcState> States,
        IReadOnlyDictionary<string, IncomeFcMetrics> Recent, decimal? RecentPerDay, IReadOnlyList<string> NotFarming, decimal Highest, bool FollowsSetting);

    private ForecastView GetForecastView(EtaPlannerSnapshot current)
    {
        var key = (this.fleetNow, this.incomeSearch, this.configuration.AllowPreviousRankIncomeApproximations);
        if (this.forecastView is not null && this.forecastKey == key) return this.forecastView;
        var states = this.fleetVisits.Select(visit => visit.Fleet.State).Where(IncomeMatches).ToDictionary(fc => fc.FcIdKey, StringComparer.OrdinalIgnoreCase);
        var result = this.incomeProjectionCache.Get(current.FreeCompanies, this.configuration.FreeCompanyPreferences, this.configuration.Settings,
            this.catalog, this.operationalCatalog, this.fleetNow, this.configuration.AllowPreviousRankIncomeApproximations);
        var fleets = IncomeProjectionPresentation.Select(result, states.ContainsKey,
            id => this.configuration.FreeCompanyPreferences.GetValueOrDefault(id)?.Favorite == true);
        var recent = this.recentIncomeCache.Get(current.FreeCompanies, states.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase),
            TimeSpan.FromDays(IncomeProjectionCalculator.HistoryDays), this.fleetNow, this.catalog).ToDictionary(metric => metric.FcIdKey, StringComparer.OrdinalIgnoreCase);
        var amounts = fleets.Select(fc => IncomeText.RecentPerDay(fc.Submarines, recent.GetValueOrDefault(fc.FcIdKey))).OfType<decimal>().ToArray();
        var farming = fleets.Select(fc => fc.FcIdKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        this.forecastKey = key;
        return this.forecastView = new(fleets, IncomeProjectionPresentation.Summarize(fleets), states, recent, amounts.Length == 0 ? null : amounts.Sum(),
            states.Values.Where(fc => !farming.Contains(fc.FcIdKey)).Select(fc => fc.FreeCompanyTag).ToArray(),
            fleets.Max(fc => fc.Totals.GilPerDay) ?? 1,
            fleets.Any(fc => fc.Submarines.Any(sub => sub.IsAvailable &&
                this.configuration.FreeCompanyPreferences.GetValueOrDefault(fc.FcIdKey)?.Submarines.GetValueOrDefault(sub.SubmarineId)?.CollectionDelayMinutes is null)));
    }

    private void DrawForecast(EtaPlannerSnapshot current)
    {
        var s = Kit.S;
        var view = GetForecastView(current);
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 8f * s;
        if (view.States.Count == 0)
        {
            DrawNoMatch(ref this.incomeSearch);
            return;
        }
        if (view.Fleets.Count == 0)
        {
            ImGui.Dummy(new Vector2(0, 16f * s));
            PlannerUi.WrappedText("No farming submarines here. A forecast needs submarines that keep repeating one route.", PlannerTheme.Muted);
            if (Kit.Link("forecast-setup", "Set submarines to Farming in FC setup", PlannerTheme.Teal)) this.currentPage = PlannerPage.FcSetup;
            return;
        }
        const string label = "Use returns from one rank lower";
        ImGui.SetCursorScreenPos(new Vector2(origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemInnerSpacing.X - Kit.W(label), origin.Y));
        var previous = this.configuration.AllowPreviousRankIncomeApproximations;
        if (ImGui.Checkbox(label, ref previous))
        {
            this.configuration.AllowPreviousRankIncomeApproximations = previous;
            this.saveConfiguration();
        }
        PlannerUi.Tooltip($"Only for submarines with fewer than {IncomeProjectionCalculator.MinimumReturns} returns at their current rank. Right after a rank up this keeps their estimate.");
        ImGui.SetCursorScreenPos(origin);
        var rate = view.Totals.GilPerDay;
        var y = DrawAnswer(rate is { } gil ? $"{IncomeText.About(gil)} gil" : "No estimate yet", rate is null ? "" : "expected each day", ForecastHelp);
        y = Kit.Wrapped(origin.X, y, right - origin.X, IncomeText.Expected(view.Totals, view.RecentPerDay), PlannerTheme.Muted);
        if (IncomeText.NotEstimated(view.Totals) is { } missing) y = Kit.Wrapped(origin.X, y + 2f * s, right - origin.X, missing, PlannerTheme.Amber);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y + 2f * s));
        // The setting says nothing about farmers that all have a delay of their own.
        if (view.FollowsSetting && DrawResendHint("income", GetResendRhythm().Farming, "The forecast counts", "Your farmers", right - origin.X)) y = ImGui.GetItemRectMax().Y;
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y + 12f * s));
        ImGui.Dummy(new Vector2(1, 0));

        string[] Amounts(int days) => view.Fleets.Select(fc => fc.Totals.ProjectedGil(days) is { } amount ? IncomeText.About(amount) : "–").ToArray();
        var columns = new[]
        {
            Column("Per day", Amounts(1)), Column("30 days", Amounts(30)), Column("1 year", Amounts(365)),
            Column("Submarines", view.Fleets.Select(ForecastCount)),
        };
        var layout = CreateFcLayout("income", view.Fleets.Select(fc => view.States[fc.FcIdKey]).ToArray(), columns);
        DrawFcHeadings(layout, columns, 0, sortable: false);
        if (BeginFcList("income-list"))
        {
            foreach (var fc in view.Fleets) DrawForecastRow(view, fc, layout);
            if (view.NotFarming.Count > 0)
            {
                var at = ImGui.GetCursorScreenPos();
                var end = Kit.Wrapped(layout.Name, at.Y + 9f * s, layout.Right - layout.Name, $"Without farming submarines: {string.Join(", ", view.NotFarming)}", Kit.Faint);
                ImGui.SetCursorScreenPos(new Vector2(at.X, end));
            }
        }
        EndFcList();
    }

    private static string ForecastCount(IncomeFcProjection fc) => fc.Totals.EstimatedSubmarines == fc.Totals.FarmingSubmarines
        ? fc.Totals.FarmingSubmarines.ToString() : $"{fc.Totals.EstimatedSubmarines} of {fc.Totals.FarmingSubmarines}";

    private void DrawForecastRow(ForecastView view, IncomeFcProjection fc, FcLayout layout)
    {
        var row = BeginFcRow(view.States[fc.FcIdKey], layout);
        if (row.Visible)
        {
            if (fc.Totals.GilPerDay is { } rate) DrawFcBar(layout, (row.Min.Y + row.Max.Y) / 2, 8f, (double)view.Highest, ((double)rate, PlannerTheme.Gil));
            else Kit.Text(layout.Bar, row.Text, "No estimate yet", Kit.Faint);
            DrawForecastCells(layout, row.Text, fc.Totals.GilPerDay, PlannerTheme.Text);
            DrawFcCell(layout, 3, row.Text, ForecastCount(fc), fc.Totals.EstimatedSubmarines < fc.Totals.FarmingSubmarines ? PlannerTheme.Amber : PlannerTheme.Muted);
        }
        if (!row.Open) return;

        var s = Kit.S;
        var start = ImGui.GetCursorScreenPos().Y;
        var y = BeginFcDetail(fc.FcIdKey, layout, IncomeText.ExpectedOf(fc, IncomeText.RecentPerDay(fc.Submarines, view.Recent.GetValueOrDefault(fc.FcIdKey))), PlannerTheme.Text);
        var right = layout.Right - 14f * s;
        foreach (var sub in fc.Submarines)
        {
            Kit.Rule(layout.Name, right, y, .8f);
            var text = MathF.Round(y + 6f * s);
            DrawIncomeSubmarine(layout, text, sub.Name, sub.Rank, sub.Build.Code);
            if (sub.GilPerDay is { } rate) DrawFcBar(layout, text + Kit.Line / 2, 5f, (double)view.Highest, ((double)rate, PlannerTheme.GilPart));
            DrawForecastCells(layout, text, sub.GilPerDay, PlannerTheme.Muted);
            var bottom = Kit.Wrapped(layout.Name, text + Kit.Line + 2f * s, right - layout.Name, IncomeText.Evidence(sub, FormatCompactRoute(sub.Route)),
                sub.IsAvailable ? Kit.Faint : PlannerTheme.Amber);
            if (sub.IsAvailable && Kit.Pointed(new Vector2(layout.Name, y), new Vector2(layout.Right, bottom))) DrawForecastTooltip(sub);
            y = bottom + 6f * s;
        }
        EndFcDetail(fc.FcIdKey, start, y, layout);
    }

    private static void DrawForecastCells(FcLayout layout, float y, decimal? rate, Vector4 color)
    {
        foreach (var (column, days) in new[] { (0, 1), (1, 30), (2, 365) })
            DrawFcCell(layout, column, y, rate is { } gil ? IncomeText.About(gil * days) : "–", rate is null ? Kit.Faint : column == 0 ? color : PlannerTheme.Muted);
    }

    private static void DrawForecastTooltip(IncomeSubmarineProjection sub)
    {
        PlannerUi.BeginTooltip(330f * Kit.S);
        PlannerUi.WrappedText($"{sub.Name}: {IncomeText.About(sub.AverageGilPerVoyage!.Value)} gil for each return");
        PlannerUi.WrappedText($"Rank {sub.Rank}, {sub.Build.Code}", PlannerTheme.Muted);
        if (sub is { VoyageDuration: { } voyage, CollectionDelay: { } delay })
            PlannerUi.WrappedText($"The voyage takes {PlannerTime.Left(voyage)}{(delay > TimeSpan.Zero ? $", then {PlannerTime.Left(delay)} until you send it again" : "")}.", PlannerTheme.Muted);
        if (sub.Sample is { FirstReturnAtUtc: { } first, LastReturnAtUtc: { } last })
        {
            var now = DateTimeOffset.UtcNow;
            PlannerUi.WrappedText($"{IncomeText.Returns(sub.Sample.ReturnCount)} from {PlannerTime.Day(first, now)} to {PlannerTime.Day(last, now)}{(sub.Sample.ContributingFcCount > 1 ? $" on {sub.Sample.ContributingFcCount} FCs" : "")}.", PlannerTheme.Muted);
        }
        if (sub.Sample.MatchedStats is { } stats)
            PlannerUi.WrappedText($"Surveillance {stats.Surveillance}, retrieval {stats.Retrieval}, favor {stats.Favor}", PlannerTheme.Muted);
        if (sub.IsApproximate) PlannerUi.WrappedText($"Rank {sub.Rank} has fewer than {IncomeProjectionCalculator.MinimumReturns} returns so far, so this uses rank {sub.Sample.ReferenceRank}.", PlannerTheme.Muted);
        PlannerUi.EndTooltip();
    }
}
