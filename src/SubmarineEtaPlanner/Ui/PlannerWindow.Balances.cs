using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private sealed record BalanceFleet(FcState State, FcGilBalance Balance)
    {
        public bool IsPartial => Balance.Characters.Count == 0 || Balance.ChestGil is null;
        public string WalletTotal => Balance.Characters.Count > 0 && Balance.IncludedWalletCount == 0
            ? "Excluded" : FormatBalanceGil(Balance.WalletGil);
        public string RecordedTotal => FormatBalanceGil(Balance.RecordedGil);
        public string? TotalWarning => Balance.RecordedGil is not null && IsPartial ? "Partial" : null;
    }

    private sealed record BalanceTableRow(string Source, long? Gil, DateTimeOffset? ObservedAtUtc,
        CharacterGilObservation? Wallet = null)
    {
        public bool IsLive => Wallet?.IsLive == true;
    }

    private const string ForgetWalletPopupId = "Forget recorded wallet?###forget-wallet-observation";
    private ulong? pendingForgottenWalletCharacterId;
    private bool openForgetWalletModal;

    private void DrawGilBalances(EtaPlannerSnapshot currentSnapshot)
    {
        var observations = this.getGilBalances();
        var fleets = VisibleFreeCompanies(currentSnapshot)
            .Where(fc => this.incomeFcScope is null || fc.FcIdKey == this.incomeFcScope)
            .OrderByDescending(fc => this.configuration.GetFcPreferences(fc.FcIdKey).Favorite)
            .ThenBy(fc => fc.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(fc => new BalanceFleet(fc, GilBalanceCalculator.ForFreeCompany(fc.GameFreeCompanyId, observations)))
            .ToArray();
        var overview = this.incomeFcScope is null
            ? GetHeaderBalanceOverview()
            : GilBalanceOverview.Create(fleets.Select(fc => fc.State.GameFreeCompanyId), observations, includeUnassigned: false);

        if (this.getBalanceStorageStatus().Notice("Wallet and chest records") is { } notice)
            PlannerUi.WrappedText(notice, PlannerUi.Amber);
        DrawGilBalanceSummary(overview);
        if (IncomeDisclosure("balance-method", "When balances update", this.showBalanceMethod))
            this.showBalanceMethod = !this.showBalanceMethod;
        if (this.showBalanceMethod)
            PlannerUi.WrappedText("Log in on each character to record its wallet. Use Include to choose which wallets count. FC chests update when open and ready. After a transfer, check both balances again to update the total.", PlannerUi.Muted);

        if (this.incomeFcScope is null)
        {
            var unassigned = GilBalanceCalculator.UnassignedCharacters(observations);
            if (unassigned.Count > 0)
            {
                ImGui.Spacing();
                var label = $"Unassigned wallets · {overview.IncludedUnassignedCount} of {unassigned.Count} included";
                if (ImGui.CollapsingHeader($"{label}###balance-unassigned", ImGuiTreeNodeFlags.DefaultOpen))
                {
                    PlannerUi.WrappedText("Include characters without a confirmed FC in your overall balance. These wallets stay separate from FC totals.", PlannerUi.Muted);
                    DrawGilBalanceTable("unassigned", unassigned.Select(CharacterBalanceRow).ToArray());
                }
            }
            else if (fleets.Length == 0)
                PlannerUi.WrappedText("Log in on a character without an FC to add its wallet, or show an FC in FC Setup.", PlannerUi.Muted);
        }

        if (fleets.Length > 0)
        {
            if (overview.ObservedFcCount == 0)
                PlannerUi.Callout("balances-empty", FontAwesomeIcon.Coins, "No FC balances observed yet",
                    "Log in on your FC characters and open each FC chest to record its gil. Last observed values remain available after switching characters.",
                    PlannerUi.Muted);
            ImGui.Spacing();
            var layout = CalculateBalanceHeaderLayout(fleets, ImGui.GetContentRegionAvail().X - FavoriteControlWidth);
            DrawCompactFcHeaderLegend(layout, ["FC tag", "World", "Wallets", "FC chest", "Recorded total"], rightAlignFrom: 2);
            foreach (var fc in fleets)
                DrawGilBalanceFleet(fc, layout);
        }

        // Opened here rather than inside the table so the popup ID matches the modal's ID stack.
        if (this.openForgetWalletModal)
        {
            ImGui.OpenPopup(ForgetWalletPopupId);
            this.openForgetWalletModal = false;
        }
        DrawForgetWalletModal(observations);
    }

    private void DrawForgetWalletModal(GilBalanceSnapshot observations)
    {
        if (!ImGui.BeginPopupModal(ForgetWalletPopupId, ImGuiWindowFlags.AlwaysAutoResize))
            return;

        var observation = this.pendingForgottenWalletCharacterId is { } characterId
            ? observations.Characters.FirstOrDefault(character => character.CharacterId == characterId)
            : null;
        var character = observation is null ? "this character" : CharacterBalanceRow(observation).Source;
        var loggedIn = observation?.IsLive == true;
        ImGui.TextUnformatted($"Forget the recorded wallet for {character}?");
        ImGui.TextColored(PlannerUi.Muted, "This deletes the local snapshot and its Include setting. In-game gil is unchanged.");
        ImGui.TextColored(loggedIn ? PlannerUi.Amber : PlannerUi.Muted, loggedIn
            ? "This character is logged in. Switch characters first, or the wallet is recorded again immediately."
            : "The wallet is recorded again the next time this character logs in.");
        ImGui.Spacing();
        var blocked = this.getBalanceStorageStatus().WritesBlocked;
        if (blocked)
            ImGui.TextColored(PlannerUi.Amber, "Reload the plugin after restoring access to the balance file.");
        ImGui.BeginDisabled(loggedIn || observation is null || blocked);
        if (PlannerUi.IconButtonWithText("confirm-forget-wallet", FontAwesomeIcon.Trash, "Forget"))
        {
            if (this.pendingForgottenWalletCharacterId is { } pending)
                this.forgetWalletObservation(pending);
            this.pendingForgottenWalletCharacterId = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (PlannerUi.IconButtonWithText("cancel-forget-wallet", FontAwesomeIcon.Times, "Cancel"))
        {
            this.pendingForgottenWalletCharacterId = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private void DrawGilBalanceSummary(GilBalanceOverview overview)
    {
        var fcCount = overview.VisibleFcCount;
        DrawIncomeCards("gil-balance-summary",
            new(FontAwesomeIcon.Coins, PlannerUi.Green, "Character wallets",
                FormatBalanceGil(overview.WalletGil, compact: true), $"{overview.ObservedWalletCount} included"),
            new(FontAwesomeIcon.Building, PlannerUi.Teal, "FC chests",
                FormatBalanceGil(overview.ChestGil, compact: true), fcCount == 0 ? "No visible FCs" : $"{overview.ObservedChestCount} / {fcCount} observed"),
            new(FontAwesomeIcon.Coins, overview.IsPartial ? PlannerUi.Amber : PlannerUi.Cyan, "Recorded total",
                FormatBalanceGil(overview.RecordedGil, compact: true), PlannerUi.FormatBalanceScope(overview),
                overview.IsPartial ? "· Partial coverage" : null));
    }

    private static CompactFcHeaderLayout CalculateBalanceHeaderLayout(IReadOnlyList<BalanceFleet> fleets, float availableWidth)
        => CalculateCompactFcHeaderLayout(
            [MeasureHeaderColumn(fleets.Select(fc => fc.State.FreeCompanyTag), "FC tag", 70f, 135f),
             MeasureHeaderColumn(fleets.Select(fc => fc.State.World), "World", 90f, 150f),
             MeasureHeaderColumn(fleets.Select(fc => fc.WalletTotal), "Wallets", 100f, 170f),
             MeasureHeaderColumn(fleets.Select(fc => FormatBalanceGil(fc.Balance.ChestGil)), "FC chest", 100f, 170f),
             MeasureHeaderColumn(fleets.Select(fc => fc.TotalWarning is { } warning
                 ? $"{warning}  {fc.RecordedTotal}" : fc.RecordedTotal), "Recorded total", 130f, 210f)],
            [0f, 0f, 1f, 1f, 1f], 2, availableWidth);

    private void DrawGilBalanceFleet(BalanceFleet fleet, CompactFcHeaderLayout layout)
    {
        var fc = fleet.State;
        var balance = fleet.Balance;
        var open = DrawCompactFcHeader(fc.FcIdKey, $"balance-fc-{fc.FcIdKey}", fc.FreeCompanyTag, fc.World,
            layout, out var origin);
        DrawCompactFcHeaderCell(origin, layout, 2, fleet.WalletTotal,
            balance.WalletGil is null ? PlannerUi.Muted : PlannerTheme.Text, rightAligned: true);
        DrawCompactFcHeaderCell(origin, layout, 3, FormatBalanceGil(balance.ChestGil),
            balance.ChestGil is null ? PlannerUi.Muted : PlannerTheme.Text, rightAligned: true);
        DrawCompactFcHeaderCell(origin, layout, 4, fleet.RecordedTotal,
            balance.RecordedGil is null ? PlannerUi.Muted : PlannerTheme.Text, rightAligned: true, warning: fleet.TotalWarning);
        if (ImGui.IsItemHovered())
        {
            PlannerUi.BeginTooltip();
            PlannerUi.WrappedText(fc.DisplayName, PlannerUi.Teal);
            PlannerUi.WrappedText($"Character wallets · {balance.IncludedWalletCount} of {balance.Characters.Count} included · {FormatBalanceGil(balance.WalletGil)} gil");
            PlannerUi.WrappedText($"FC chest: {FormatBalanceGil(balance.ChestGil)} gil");
            PlannerUi.WrappedText("Recorded total combines last observed balances. Unknown amounts and unobserved characters are excluded.", PlannerUi.Muted);
            PlannerUi.EndTooltip();
        }
        if (!open)
            return;

        ImGui.Spacing();
        DrawFcShortcuts(fc.FcIdKey);
        if (fc.GameFreeCompanyId is null)
            PlannerUi.WrappedText("The tracker's numeric FC ID could not be decoded, so local balances cannot be matched to this FC.", PlannerUi.Amber);
        else if (fleet.IsPartial)
            PlannerUi.WrappedText("Partial coverage · log in on this FC's characters and open its chest to record missing balances.", PlannerUi.Muted);
        var rows = balance.Characters.Select(CharacterBalanceRow)
            .Append(new BalanceTableRow("FC chest", balance.ChestGil, balance.Chest?.ObservedAtUtc))
            .ToArray();
        DrawGilBalanceTable(fc.FcIdKey, rows);
        if (balance.OldestWalletObservationAtUtc is { } oldest)
            PlannerUi.WrappedText($"Oldest wallet observation: {FormatIncomeDate(oldest)}", PlannerUi.Muted);
    }

    private static BalanceTableRow CharacterBalanceRow(CharacterGilObservation observation)
        => new(string.IsNullOrWhiteSpace(observation.World)
                ? observation.CharacterName : $"{observation.CharacterName} @ {observation.World}",
            observation.Gil, observation.ObservedAtUtc, observation);

    private void DrawGilBalanceTable(string id, IReadOnlyList<BalanceTableRow> rows)
    {
        var hasWallets = rows.Any(row => row.Wallet is not null);
        List<ResponsiveTableColumn> columns =
        [
            new("Character / source", rows.Select(row => row.Source), 150, 310, Flexible: true, FillRemaining: true),
            new("Gil", rows.Select(row => FormatBalanceGil(row.Gil)), 100, 170),
        ];
        if (hasWallets)
            columns.Add(new("Include", [], 60, 90));
        columns.Add(new("Last observed", rows.Select(FormatBalanceObservation), 150, 230));
        if (hasWallets)
            columns.Add(new("##forget", ["Forget", "Logged in"], 70, 110));
        if (!BeginIncomeDetailTable($"gil-balances-{id}", rows.Count, 1..2, columns.ToArray())) return;

        foreach (var row in rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            if (row.Wallet is not null) ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(row.Source);
            PlannerUi.Tooltip(row.Source);
            var muted = row.Gil is null || row.Wallet?.IsIncludedInTotals() == false;
            if (muted) ImGui.PushStyleColor(ImGuiCol.Text, PlannerUi.Muted);
            DrawTableText(FormatBalanceGil(row.Gil), rightAligned: true);
            if (muted) ImGui.PopStyleColor();
            if (hasWallets)
                DrawIncludeWalletCell(row.Wallet);
            DrawTableText(FormatBalanceObservation(row));
            if (row.ObservedAtUtc is { } observedAt)
                PlannerUi.Tooltip(observedAt.LocalDateTime.ToString("F") + (row.IsLive ? " · current character" : string.Empty));
            if (hasWallets)
                DrawForgetWalletCell(row);
        }
        ImGui.EndTable();
    }

    private void DrawIncludeWalletCell(CharacterGilObservation? wallet)
    {
        ImGui.TableNextColumn();
        if (wallet is null)
            return;

        var included = wallet.IsIncludedInTotals();
        var blocked = this.getBalanceStorageStatus().WritesBlocked;
        ImGui.BeginDisabled(blocked);
        if (ImGui.Checkbox($"##include-wallet-{wallet.CharacterId}", ref included))
            this.setWalletIncluded(wallet.CharacterId, included);
        ImGui.EndDisabled();
        PlannerUi.Tooltip(blocked
            ? "Restore access to the balance file and reload the plugin to change this choice."
            : included
            ? "Uncheck to exclude this wallet from totals. Its gil will still update when you log in."
            : "Check to count this wallet in your balance. Your choice is saved automatically.");
    }

    private void DrawForgetWalletCell(BalanceTableRow row)
    {
        ImGui.TableNextColumn();
        if (row.Wallet is not { } wallet)
            return;
        if (row.IsLive)
        {
            ImGui.TextColored(PlannerUi.Muted, "Logged in");
            PlannerUi.Tooltip("Switch characters before forgetting this wallet; it is recorded while you are logged in.");
            return;
        }
        if (ImGui.SmallButton($"Forget##forget-wallet-{wallet.CharacterId}"))
        {
            this.pendingForgottenWalletCharacterId = wallet.CharacterId;
            this.openForgetWalletModal = true;
        }
        PlannerUi.Tooltip("Remove this character's locally recorded wallet, for example an alt that left the FC.");
    }

    private static string FormatBalanceObservation(BalanceTableRow row)
        => row.ObservedAtUtc is null ? "Not observed" : FormatIncomeDate(row.ObservedAtUtc) + (row.IsLive ? " · current" : string.Empty);

    private static string FormatBalanceGil(long? value, bool compact = false)
        => value is null ? "—" : compact ? ResultsViewState.FormatCompactGil(value.Value) : value.Value.ToString("N0");
}
