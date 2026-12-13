using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private string levelingSearch = string.Empty;

    private void DrawLevelingPage()
    {
        var currentSnapshot = EnsureFleetSnapshot();
        if (currentSnapshot is null)
            return;

        DrawFleetNotices(currentSnapshot);
        if (DrawNoVisibleFreeCompanies(currentSnapshot))
            return;
        PlannerUi.WrappedText($"Global target R{this.configuration.Settings.TargetRank} · {EtaModelLabels[(int)this.configuration.Settings.EtaModel]}", PlannerUi.Muted);
        DrawSearch("##leveling-search", "Search all leveling fleets…", ref this.levelingSearch);
        PlannerUi.SameLineIfFits("", 210f * ImGuiHelpers.GlobalScale);
        DrawLevelingFilterCombo();
        PlannerUi.SameLineIfFits("", 210f * ImGuiHelpers.GlobalScale);
        DrawLevelingSortCombo();

        var now = DateTimeOffset.UtcNow;
        var projections = CreateProjections(currentSnapshot, now)
            .Where(projection => projection.RoleSummary.HasLeveling)
            .Where(projection => MatchesSearch(projection.State, this.levelingSearch))
            .Where(projection => this.configuration.LevelingFilter switch
            {
                LevelingFilter.Actionable => projection.ImmediateActionCount > 0,
                LevelingFilter.Favorites => IsFavorite(projection),
                _ => true,
            })
            .OrderByDescending(IsFavorite)
            .ThenBy(projection => this.configuration.LevelingSort switch
            {
                LevelingSort.LowestRank => projection.Submarines.Where(sub => sub.IsLeveling).Min(sub => sub.Rank),
                _ => 0,
            })
            .ThenBy(projection => this.configuration.LevelingSort switch
            {
                LevelingSort.FarmReadyEta => projection.CompletionP50AtUtc ?? DateTimeOffset.MaxValue,
                LevelingSort.NextAction => projection.Submarines.Select(submarine => submarine.NextActionAtUtc).Where(value => value is not null).Min() ?? DateTimeOffset.MaxValue,
                _ => DateTimeOffset.MinValue,
            })
            .ThenBy(projection => projection.State.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        ImGui.Spacing();
        ImGui.TextColored(PlannerUi.Muted, $"{projections.Length} leveling fleet{(projections.Length == 1 ? string.Empty : "s")} · every submarine remains visible when expanded");
        ImGui.Spacing();
        var headerContexts = projections.ToDictionary(
            projection => projection.State.FcIdKey,
            projection => new OperationsHeaderRenderContext(
                OperationsFcHeaderPresentation.Create(projection, false, now),
                CurrentVoyageProgressFormatter.CreateForFc(projection.Submarines)));
        var headerLayout = CalculateOperationsHeaderLayout(
            headerContexts.Values.Select(context => context.Presentation),
            ImGui.GetContentRegionAvail().X - FavoriteControlWidth);
        DrawOperationsHeaderLegend(headerLayout);
        foreach (var projection in projections)
            DrawLevelingFleetGroup(projection, now, headerContexts[projection.State.FcIdKey], headerLayout);
    }

    private void DrawLevelingFleetGroup(
        FcOperationalProjection projection,
        DateTimeOffset now,
        OperationsHeaderRenderContext headerContext,
        OperationsHeaderLayout layout)
    {
        ImGui.Spacing();
        DrawFavoriteControl(projection.State.FcIdKey);
        var open = DrawAlignedOperationsHeader(
            $"leveling-fc-{projection.State.FcIdKey}",
            headerContext,
            layout);
        DrawOperationsHeaderTooltip(projection, headerContext, now);
        if (!open)
            return;

        DrawFcShortcuts(projection.State.FcIdKey);
        if (projection.Notice is { } notice)
            PlannerUi.WrappedText(notice.Detail, PlannerUi.Amber);
        var overrides = this.configuration.GetFcPreferences(projection.State.FcIdKey);
        PlannerUi.WrappedText($"Effective target R{projection.EffectiveTargetRank} · Strategy: {(overrides.StrategyOverride is { } strategy ? FcStrategyLabels[(int)strategy] : EtaModelLabels[(int)this.configuration.Settings.EtaModel])}", PlannerUi.Muted);
        var completion = OperationsCompletionPresentation.Create(projection);
        var voyages = projection.Submarines.Sum(submarine => submarine.VoyagesRemaining);
        var bottleneck = projection.Submarines
            .Where(submarine => submarine.TargetEtaAtUtc is not null)
            .OrderByDescending(submarine => submarine.TargetEtaAtUtc)
            .FirstOrDefault();
        var showCount = projection.Result is { IsComplete: true } result &&
            !result.PerSubResults.Any(sub => sub.IncludedInLevelingTarget && sub.CurrentVoyageUnknown);
        var levelingDetails = completion.Label +
                              (showCount ? $" · {voyages} voyage{(voyages == 1 ? string.Empty : "s")} remaining" : "") +
                              (bottleneck is null ? string.Empty : $" · Bottleneck: {bottleneck.Name}");
        PlannerUi.WrappedText(levelingDetails, PlannerUi.Muted);
        PlannerUi.Tooltip(completion.Tooltip);
        ImGui.Spacing();
        DrawLevelingSubmarineTable(projection, now);
        DrawExpandedLevelingForecasts(projection, now);
    }

    private void DrawLevelingSubmarineTable(FcOperationalProjection projection, DateTimeOffset now)
    {
        string TargetEta(SubmarineOperationalProjection sub)
            => sub.TargetLabel(sub.TargetEtaAtUtc is { } eta ? FormatRelative(eta, now) : null);

        var layout = CalculateResponsiveTableLayout(
            ImGui.GetContentRegionAvail().X,
            new ResponsiveTableColumn("Submarine", projection.Submarines.Select(submarine => submarine.Name), 125, 230),
            new ResponsiveTableColumn("Rank", projection.Submarines.Select(submarine => OperationsRankPresentation.Create(submarine).Label), 105, 165),
            new ResponsiveTableColumn("Build", projection.Submarines.Select(submarine => submarine.CurrentBuild.Code), 72, 100),
            new ResponsiveTableColumn("State", projection.Submarines.Select(submarine => CompactOperationalStatePresentation.Create(submarine, now).Label), 115, 190),
            new ResponsiveTableColumn("Current / next route", projection.Submarines.Select(submarine => FormatCompactRoute(submarine.DisplayedRoute)), 170, 420, Flexible: true, FlexWeight: 1.5f, FillRemaining: true),
            new ResponsiveTableColumn("Assignment", projection.Submarines.Select(submarine => submarine.AssignmentLabel), 100, 175),
            new ResponsiveTableColumn("Expected EXP", projection.Submarines.Select(submarine => submarine.ExpectedExpLabel), 105, 145),
            new ResponsiveTableColumn("Target ETA", projection.Submarines.Select(TargetEta), 105, 230));
        var flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.SizingFixedFit;
        if (layout.RequiresHorizontalScroll)
            flags |= ImGuiTableFlags.ScrollX;
        var tableHeight = CalculateTableHeight(
            projection.Submarines.Count,
            layout.RequiresHorizontalScroll,
            includeRowItemSpacing: true);
        if (!ImGui.BeginTable(
                $"leveling-projection-table-{projection.State.FcIdKey}",
                8,
                flags,
                new Vector2(-1, tableHeight),
                layout.RequiresHorizontalScroll ? layout.InnerWidth : 0f))
            return;

        SetupResponsiveTableColumns(layout);
        ImGui.TableSetupScrollFreeze(1, 1);
        ImGui.TableHeadersRow();
        foreach (var submarine in projection.Submarines)
        {
            var expansionKey = GetLevelingForecastExpansionKey(projection.State.FcIdKey, submarine.SubmarineId);
            var expanded = this.expandedSubmarines.Contains(expansionKey);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            var rowStart = ImGui.GetCursorScreenPos();
            var clicked = ImGui.Selectable(
                $"##leveling-submarine-{projection.State.FcIdKey}-{submarine.SubmarineId}",
                false,
                ImGuiSelectableFlags.SpanAllColumns,
                new Vector2(0, ImGui.GetFrameHeight()));
            var rowHovered = ImGui.IsItemHovered();
            var rowEnd = ImGui.GetCursorScreenPos();
            ImGui.SetCursorScreenPos(rowStart + new Vector2(3f * ImGuiHelpers.GlobalScale, 1f * ImGuiHelpers.GlobalScale));
            PlannerUi.Icon(expanded ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight, PlannerUi.Teal);
            ImGui.SameLine();
            ImGui.TextUnformatted(submarine.Name);
            ImGui.SetCursorScreenPos(rowEnd);
            if (clicked)
            {
                if (!this.expandedSubmarines.Add(expansionKey))
                    this.expandedSubmarines.Remove(expansionKey);
            }
            if (rowHovered)
                PlannerUi.Tooltip(expanded ? "Hide voyage forecast" : "Show complete voyage forecast");

            ImGui.TableNextColumn();
            var rankPresentation = OperationsRankPresentation.Create(submarine);
            ImGui.TextUnformatted(rankPresentation.Label);
            if (rankPresentation.Tooltip is not null)
                PlannerUi.Tooltip(rankPresentation.Tooltip);
            ImGui.TableNextColumn();
            DrawCurrentBuild(submarine.CurrentBuild);
            ImGui.TableNextColumn();
            var compactState = CompactOperationalStatePresentation.Create(submarine, now);
            ImGui.TextUnformatted(compactState.Label);
            if (submarine.EffectiveRole == EffectiveSubmarineRole.Farming && ImGui.IsItemHovered())
            {
                // A tracked trip alone cannot tell us whether the saved next pin is still runnable.
                var tracked = projection.State.Submarines.First(sub => sub.SubmarineId == submarine.SubmarineId);
                var plan = GetFuelPresentation(projection, now).Routes.FirstOrDefault(r => r.SubmarineId == submarine.SubmarineId);
                var row = CompactSubmarinePresentation.Create(submarine, tracked, plan);
                PlannerUi.Tooltip($"{submarine.StateLabel}\n{RecommendedActionFormatter.Format(row.Action)}" +
                    (row.Reason is null ? "" : "\n" + row.Reason));
            }
            else
                PlannerUi.Tooltip(compactState.Tooltip);
            ImGui.TableNextColumn();
            DrawCompactRoute(submarine.DisplayedRoute);
            if ((submarine.State is OperationalState.Underway or OperationalState.ReadyToCollect) &&
                submarine.IsLeveling && !submarine.IsTargetComplete &&
                submarine.RecommendedNextRoute.Count > 0)
            {
                ImGui.SameLine();
                ImGui.TextColored(PlannerUi.Muted, "then");
                ImGui.SameLine();
                DrawCompactRoute(submarine.RecommendedNextRoute, PlannerUi.Teal);
            }
            if (submarine.AlternativeRoutes.Count > 1 && ImGui.IsItemHovered())
                PlannerUi.Tooltip("Conditional recommendation: alternative routes remain possible depending on unlock outcomes.");
            DrawTableText(submarine.AssignmentLabel);
            DrawTableText(submarine.ExpectedExpLabel);
            if (submarine.ExpectedExp is null && submarine.ProjectionUnavailableReason is not null)
                PlannerUi.Tooltip(submarine.ProjectionUnavailableReason);
            DrawTableText(TargetEta(submarine));
        }
        ImGui.EndTable();
    }

    private void DrawExpandedLevelingForecasts(FcOperationalProjection projection, DateTimeOffset now)
    {
        foreach (var submarine in projection.Submarines)
        {
            var expansionKey = GetLevelingForecastExpansionKey(projection.State.FcIdKey, submarine.SubmarineId);
            if (!this.expandedSubmarines.Contains(expansionKey))
                continue;

            ImGui.PushID(expansionKey);
            ImGui.Indent(12f * ImGuiHelpers.GlobalScale);
            ImGui.Spacing();
            PlannerUi.IconText(FontAwesomeIcon.Ship, $"{submarine.Name} voyage forecast", PlannerUi.Teal);
            var result = projection.Result?.PerSubResults.FirstOrDefault(item => item.SubmarineId == submarine.SubmarineId);
            if (!submarine.IsLeveling || submarine.IsTargetComplete)
            {
                PlannerUi.WrappedText($"{submarine.AssignmentLabel} · {submarine.TargetLabel(null)}", PlannerUi.Muted);
                var fuel = GetFuelPresentation(projection, now);
                DrawOperationsRouteDetails(OperationsReturn.Create(projection.State, submarine), fuel);
            }
            else if (result is null)
            {
                PlannerUi.Callout(
                    "forecast-unavailable",
                    FontAwesomeIcon.ExclamationTriangle,
                    "Forecast unavailable",
                    submarine.ProjectionUnavailableReason ?? "No modeled voyage forecast is available for this submarine.",
                    PlannerUi.Amber);
            }
            else
            {
                DrawSubDetails(result, this.configuration.Settings.ShowRouteDiagnostics, now);
            }
            ImGui.Unindent(12f * ImGuiHelpers.GlobalScale);
            ImGui.PopID();
        }
    }

    private static string GetLevelingForecastExpansionKey(string fcIdKey, long submarineId)
        => $"leveling:{fcIdKey}:{submarineId}";

    private void DrawLevelingSortCombo()
    {
        string[] labels = ["Farm-ready ETA", "Lowest rank", "Next action", "FC name"];
        var value = this.configuration.LevelingSort;
        if (DrawEnumCombo("##leveling-sort", labels, ref value, 210f))
        {
            this.configuration.LevelingSort = value;
            this.saveConfiguration();
        }
    }

    private void DrawLevelingFilterCombo()
    {
        string[] labels = ["All leveling fleets", "Actionable submarines", "Favorites"];
        var value = this.configuration.LevelingFilter;
        if (DrawEnumCombo("##leveling-filter", labels, ref value, 210f))
        {
            this.configuration.LevelingFilter = value;
            this.saveConfiguration();
        }
    }
}
