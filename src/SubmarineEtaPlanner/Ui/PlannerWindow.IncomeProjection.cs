using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private readonly IncomeProjectionCache incomeProjectionCache = new();

    private void DrawProjectionHorizonButtons()
    {
        AlignIncomePeriods("30 days", "90 days", "365 days");
        var first = true;
        foreach (var horizon in new[] { IncomeProjectionHorizon.Days30, IncomeProjectionHorizon.Days90, IncomeProjectionHorizon.Days365 })
        {
            var label = $"{(int)horizon} days";
            if (!first) PlannerUi.SameLineIfFits(label);
            first = false;
            if (PlannerUi.SegmentedButton($"projection-horizon-{horizon}", label, this.configuration.IncomeProjectionHorizon == horizon))
            {
                this.configuration.IncomeProjectionHorizon = horizon;
                this.saveConfiguration();
            }
        }
    }

    private void DrawIncomeProjection(EtaPlannerSnapshot currentSnapshot)
    {
        var allowPreviousRank = this.configuration.AllowPreviousRankIncomeApproximations;
        if (ImGui.Checkbox("Allow previous-rank approximations", ref allowPreviousRank))
        {
            this.configuration.AllowPreviousRankIncomeApproximations = allowPreviousRank;
            this.saveConfiguration();
        }
        PlannerUi.Tooltip("Saved automatically. When exact history is insufficient, allow at least 10 compatible returns from the immediately previous rank. Exact matches always take priority.");
        var selectedHorizon = this.configuration.IncomeProjectionHorizon;
        var now = DateTimeOffset.UtcNow;
        var result = this.incomeProjectionCache.Get(currentSnapshot.FreeCompanies,
            this.configuration.FreeCompanyPreferences, this.configuration.Settings, this.catalog, this.operationalCatalog, now,
            allowPreviousRank);
        var fleets = IncomeProjectionPresentation.Select(result, this.incomeFcScope,
            fcId => this.configuration.FreeCompanyPreferences.GetValueOrDefault(fcId)?.Favorite == true);
        var totals = IncomeProjectionPresentation.Summarize(fleets);
        if (totals.FarmingSubmarines == 0)
        {
            PlannerUi.Callout("projection-no-farmers", FontAwesomeIcon.InfoCircle, "No farming submarines",
                this.incomeFcScope is null ? "Assign a submarine to Farming in FC Setup to estimate its income."
                    : "This FC has no submarines with the Farming role. Leveling and paused submarines are excluded.", PlannerUi.Muted);
            return;
        }

        DrawIncomeContext($"{fleets.Count} FC{(fleets.Count == 1 ? "" : "s")} · Farming · Next {(int)selectedHorizon} days");
        DrawIncomeCards("projection-summary",
            new(FontAwesomeIcon.Coins, totals.IsPartial ? PlannerUi.Amber : PlannerUi.Green, "Gross estimate",
                FormatProjectedGil(totals.ProjectedGil(selectedHorizon), compact: true), "Before costs",
                totals.IsPartial ? "· Partial" : null),
            new(FontAwesomeIcon.CalendarDay, PlannerUi.Teal, "Est. gil / day",
                FormatProjectedGil(totals.GilPerDay, compact: true), "90 days of history"),
            new(FontAwesomeIcon.Ship, PlannerUi.Cyan, "Farming subs",
                $"{totals.EstimatedSubmarines} / {totals.FarmingSubmarines}", $"{totals.ExactSubmarines} exact",
                totals.IncludesApproximations ? $"· {totals.ApproximateSubmarines} prev. rank" : null));
        if (totals.IsPartial)
            PlannerUi.WrappedText("The total excludes farming submarines without an estimate. Expand an FC for details.", PlannerUi.Amber);
        if (totals.EstimatedSubmarines == 0)
            PlannerUi.WrappedText("No estimate is available yet. Expand an FC to see missing setup or matching history.", PlannerUi.Amber);
        if (result.HistoryNotices.Count > 0)
        {
            PlannerUi.WrappedText($"History availability is unknown or unavailable for {result.HistoryNotices.Count} visible FCs.", PlannerUi.Amber);
            if (ImGui.IsItemHovered())
            {
                PlannerUi.BeginTooltip();
                foreach (var notice in result.HistoryNotices.Take(6)) PlannerUi.WrappedText(notice);
                PlannerUi.EndTooltip();
            }
        }
        DrawIncomeProjectionChart(totals, selectedHorizon, now);

        var layout = CalculateCompactFcHeaderLayout(
            [MeasureHeaderColumn(fleets.Select(fc => fc.FreeCompanyTag), "FC tag", 70f, 135f),
             MeasureHeaderColumn(fleets.Select(fc => fc.World), "World", 90f, 150f),
             MeasureHeaderColumn(fleets.Select(fc => (fc.Totals.IsPartial ? "Partial  " : string.Empty)
                 + FormatProjectedGil(fc.Totals.ProjectedGil(selectedHorizon))), "Est. gil", 110f, 220f),
             MeasureHeaderColumn(fleets.Select(fc => FormatProjectedGil(fc.Totals.GilPerDay)), "Gil/day", 100f, 160f),
             MeasureHeaderColumn(fleets.Select(fc => (fc.Totals.IncludesApproximations ? "Approx.  " : string.Empty)
                 + $"{fc.Totals.EstimatedSubmarines} / {fc.Totals.FarmingSubmarines}"), "Subs", 80f, 150f)],
            [0f, 0f, 1f, 1f, 1f], 2, ImGui.GetContentRegionAvail().X - FavoriteControlWidth);
        DrawCompactFcHeaderLegend(layout, ["FC tag", "World", "Est. gil", "Gil/day", "Subs"], rightAlignFrom: 2);
        foreach (var fc in fleets) DrawIncomeProjectionFleet(fc, selectedHorizon, layout);
    }

    private void DrawIncomeProjectionFleet(IncomeFcProjection fc, IncomeProjectionHorizon horizon, CompactFcHeaderLayout layout)
    {
        var open = DrawCompactFcHeader(fc.FcIdKey, $"projection-fc-{fc.FcIdKey}", fc.FreeCompanyTag, fc.World,
            layout, out var origin);
        var color = fc.Totals.GilPerDay is null ? PlannerUi.Muted : PlannerTheme.Text;
        DrawCompactFcHeaderCell(origin, layout, 2, FormatProjectedGil(fc.Totals.ProjectedGil(horizon)), color,
            rightAligned: true, warning: fc.Totals.IsPartial ? "Partial" : null);
        DrawCompactFcHeaderCell(origin, layout, 3, FormatProjectedGil(fc.Totals.GilPerDay), color, rightAligned: true);
        DrawCompactFcHeaderCell(origin, layout, 4, $"{fc.Totals.EstimatedSubmarines} / {fc.Totals.FarmingSubmarines}",
            fc.Totals.EstimatedSubmarines == 0 ? PlannerUi.Amber : PlannerTheme.Text,
            rightAligned: true, warning: fc.Totals.IncludesApproximations ? "Approx." : null);
        if (ImGui.IsItemHovered())
        {
            PlannerUi.BeginTooltip();
            PlannerUi.WrappedText(fc.DisplayName, PlannerUi.Teal);
            PlannerUi.WrappedText($"Estimated over {(int)horizon} days: {FormatProjectedGil(fc.Totals.ProjectedGil(horizon))} gil");
            PlannerUi.WrappedText(fc.Totals.Coverage);
            PlannerUi.WrappedText(fc.Totals.MatchCoverage);
            if (fc.Totals.IncludesApproximations) PlannerUi.WrappedText("This total includes previous-rank approximations.", PlannerUi.Amber);
            if (fc.Totals.IsPartial) PlannerUi.WrappedText("Partial: this total includes only submarines with an estimate.", PlannerUi.Amber);
            PlannerUi.EndTooltip();
        }
        if (!open) return;
        ImGui.Spacing();
        DrawFcShortcuts(fc.FcIdKey);
        if (fc.Totals.IsPartial) PlannerUi.WrappedText("Partial estimate · missing submarines are excluded from the total.", PlannerUi.Amber);
        DrawIncomeProjectionSubmarines(fc, horizon);
        foreach (var sub in fc.Submarines.Where(sub => !sub.IsAvailable))
            PlannerUi.WrappedText($"{sub.Name}: {sub.UnavailableReason}" +
                (sub.Sample.ReturnCount < IncomeProjectionCalculator.MinimumReturns
                    ? $" · {FormatProjectionMatchCounts(sub)}." : string.Empty), PlannerUi.Amber);
    }

    private void DrawIncomeProjectionSubmarineTooltip(IncomeSubmarineProjection sub, IncomeProjectionHorizon horizon)
    {
        if (!ImGui.IsItemHovered()) return;
        PlannerUi.BeginTooltip();
        PlannerUi.WrappedText($"{sub.Name} · R{sub.Rank} · {sub.Build.Code}", PlannerUi.Teal);
        if (sub.UnavailableReason is { } reason) PlannerUi.WrappedText(reason, PlannerUi.Amber);
        PlannerUi.WrappedText(sub.Sample.Source == IncomeProjectionSampleSource.Own
            ? "Source: this submarine's matching history."
            : "Source: matching history pooled across visible FCs, including this submarine.");
        PlannerUi.WrappedText($"Matching returns: {sub.Sample.ReturnCount} · contributing FCs: {sub.Sample.ContributingFcCount}");
        PlannerUi.WrappedText($"Sample dates: {FormatIncomeDate(sub.Sample.FirstReturnAtUtc)} – {FormatIncomeDate(sub.Sample.LastReturnAtUtc)}");
        if (sub.Sample.MatchKind == IncomeProjectionMatchKind.PreviousRank)
        {
            PlannerUi.WrappedText($"Using rank {sub.Sample.ReferenceRank} history for current rank {sub.Rank}.", PlannerUi.Amber);
            PlannerUi.WrappedText("Approximate: recorded stats match today's parts at the previous rank. Historical parts are not reconstructed, and the observed average is used without adjustment.");
        }
        else PlannerUi.WrappedText("Exact stats: history matches current surveillance, retrieval and favor.");
        PlannerUi.WrappedText($"Current stats (surveillance / retrieval / favor): {FormatProjectionStats(sub.CurrentStats)}");
        PlannerUi.WrappedText($"Sample matching stats: {FormatProjectionStats(sub.Sample.MatchedStats)}");
        PlannerUi.WrappedText($"Pooled history: {FormatProjectionMatchCounts(sub)}.");
        if (sub.PreviousRankMatchingReturnCount is null)
            PlannerUi.WrappedText(this.configuration.AllowPreviousRankIncomeApproximations
                ? "Previous-rank matching is unavailable for this setup." : "Previous-rank approximations are disabled.", PlannerUi.Muted);
        PlannerUi.WrappedText("Last 90 days · same sector set. Historical sector order is unknown. Exact and previous-rank samples are not combined.");
        PlannerUi.WrappedText($"Estimated gil/day: {FormatProjectedGil(sub.GilPerDay)} · {(int)horizon} days: {FormatProjectedGil(sub.ProjectedGil(horizon))}");
        PlannerUi.WrappedText("A steady estimate with fractional cycles; current voyage timing and future leveling are not modeled. Sample counts are not a confidence guarantee.", PlannerUi.Muted);
        PlannerUi.EndTooltip();
    }

    private static string FormatProjectionBasis(IncomeSubmarineProjection sub)
        => !sub.IsAvailable ? "Unavailable" : sub.IsApproximate ? "Approximate" : "Exact stats";

    private static string FormatProjectionStats(IncomeProjectionStats? stats)
        => stats is { } value ? $"{value.Surveillance} / {value.Retrieval} / {value.Favor}" : "—";

    private static string FormatProjectionMatchCounts(IncomeSubmarineProjection sub)
        => $"{sub.ExactMatchingReturnCount} / {IncomeProjectionCalculator.MinimumReturns} exact returns" +
            (sub.PreviousRankMatchingReturnCount is { } previous
                ? $" · {previous} / {IncomeProjectionCalculator.MinimumReturns} previous-rank returns" : string.Empty);

    private static string FormatProjectionCycle(TimeSpan? duration)
        => duration is { } value ? $"{value.TotalHours:0.#}h" : "—";

    private static string FormatProjectedGil(decimal? value, bool compact = false)
        => value is not { } gil ? "—" : !compact ? gil.ToString("N0")
            : gil >= 1_000_000_000 ? $"{gil / 1_000_000_000:0.#}b"
            : gil >= 1_000_000 ? $"{gil / 1_000_000:0.#}m"
            : gil >= 1_000 ? $"{gil / 1_000:0.#}k" : gil.ToString("N0");
}
