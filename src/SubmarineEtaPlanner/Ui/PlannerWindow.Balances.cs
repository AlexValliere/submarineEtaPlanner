using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>The gil that was seen, with each character and FC chest it was seen on.</summary>
public sealed partial class PlannerWindow
{
    private const string BalancesHelp = "A character's gil is counted while you are logged in on it, an FC chest when you open it. " +
        "After moving gil from one to the other, look at both again. Retainers are not counted.";
    private const string ForgetWalletPopupId = "Forget this character's gil?###forget-wallet-observation";
    // The order of the columns. The FC name comes before all of them.
    private static readonly BalanceSort[] BalanceColumns = [BalanceSort.Characters, BalanceSort.Chest, BalanceSort.Total, BalanceSort.Seen];
    private BalanceSort balanceSort;
    private (DateTimeOffset At, GilBalanceSnapshot? Source, string Search, BalanceSort Sort) balanceKey;
    private BalanceView? balanceView;
    private string[]? heldBalanceOrder;
    private int balanceFrame;
    private ulong? pendingForgottenWalletCharacterId;
    private bool openForgetWalletModal;

    private sealed record BalanceView(IReadOnlyList<FcBalanceRow> Rows, IReadOnlyList<CharacterGilObservation> Unassigned, GilBalanceOverview Overview, long Highest);

    private BalanceView GetBalanceView()
    {
        var source = this.getGilBalances();
        var key = (this.fleetNow, source, this.incomeSearch, this.balanceSort);
        // Sorting, searching or coming back to this view puts the rows in order again.
        var frame = ImGui.GetFrameCount();
        if (frame > this.balanceFrame + 1 || this.balanceKey.Search != this.incomeSearch || this.balanceKey.Sort != this.balanceSort) this.heldBalanceOrder = null;
        this.balanceFrame = frame;
        if (this.balanceView is not null && this.balanceKey == key) return this.balanceView;
        var searching = !string.IsNullOrWhiteSpace(this.incomeSearch);
        bool Named(CharacterGilObservation wallet) => wallet.CharacterName.Contains(this.incomeSearch, StringComparison.OrdinalIgnoreCase);
        var rows = FcBalanceRow.Order(this.fleetVisits.Select(visit => visit.Fleet.State)
                .Select(fc => new FcBalanceRow(fc, GilBalanceCalculator.ForFreeCompany(fc.GameFreeCompanyId, source)))
                .Where(row => IncomeMatches(row.State) || row.Balance.Characters.Any(Named)),
            this.balanceSort, id => this.configuration.GetFcPreferences(id).Favorite, this.heldBalanceOrder);
        var unassigned = GilBalanceCalculator.UnassignedCharacters(source).Where(wallet => !searching || Named(wallet)).ToArray();
        var overview = searching ? GilBalanceOverview.Create(rows.Select(row => row.State.GameFreeCompanyId), source, includeUnassigned: false) : GetHeaderBalanceOverview();
        this.balanceKey = key;
        return this.balanceView = new(rows, unassigned, overview, Math.Max(1, rows.Select(row => row.Balance.RecordedGil ?? 0).DefaultIfEmpty().Max()));
    }

    private void DrawBalances()
    {
        var s = Kit.S;
        var view = GetBalanceView();
        var origin = ImGui.GetCursorScreenPos();
        var right = origin.X + ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ScrollbarSize - 8f * s;
        if (view.Rows.Count == 0 && view.Unassigned.Count == 0)
        {
            if (!string.IsNullOrWhiteSpace(this.incomeSearch)) DrawNoMatch(ref this.incomeSearch);
            else PlannerUi.WrappedText("No gil on record yet. Log in on a character to count what it carries, or show an FC again in FC setup.", PlannerTheme.Muted);
            return;
        }
        var overview = view.Overview;
        var y = DrawAnswer(overview.RecordedGil is { } gil ? $"{gil:N0} gil" : "No gil on record yet",
            overview.RecordedGil is null ? "" : "when last seen", BalancesHelp);
        var parts = new List<string>();
        if (overview.WalletGil is { } wallets) parts.Add($"{IncomeText.About(wallets)} on {Kit.Count(overview.ObservedWalletCount, "character")}");
        if (overview.ChestGil is { } chests) parts.Add($"{IncomeText.About(chests)} in {Kit.Count(overview.ObservedChestCount, "FC chest")}");
        var left = view.Unassigned.Where(wallet => !wallet.IsIncludedInTotals()).ToArray();
        var without = left.Length == 0 ? "" : $"{IncomeText.About(left.Sum(wallet => wallet.Gil))} on {Kit.Count(left.Length, "character")} without an FC {(left.Length == 1 ? "is" : "are")} not counted.";
        if (parts.Count > 0) y = Kit.Wrapped(origin.X, y, right - origin.X, $"{string.Join(" and ", parts)}. {without}", PlannerTheme.Muted);
        if (FcBalanceRow.Missing(view.Rows) is { } missing) y = Kit.Wrapped(origin.X, y + 2f * s, right - origin.X, missing, PlannerTheme.Amber);
        if (this.getBalanceStorageStatus().Notice("Gil counts") is { } notice) y = Kit.Wrapped(origin.X, y + 2f * s, right - origin.X, notice, PlannerTheme.Amber);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y + 12f * s));
        ImGui.Dummy(new Vector2(1, 0));

        string Seen(FcBalanceRow row) => row.OldestAtUtc is { } at ? PlannerTime.Ago(this.fleetNow - at) : "–";
        var columns = new[]
        {
            Column("Characters", view.Rows.Select(row => FormatGil(row.Balance.WalletGil)).Append("Not counted"), "Most gil on characters first", PlannerTheme.Gil),
            Column("FC chest", view.Rows.Select(row => FormatGil(row.Balance.ChestGil)).Append("Not seen"), "Fullest FC chest first", PlannerTheme.GilPart),
            Column("Total", view.Rows.Select(row => FormatGil(row.Balance.RecordedGil)), "Most gil first"),
            Column("Seen", view.Rows.Select(Seen).Append("just now"), "Oldest count first"),
        };
        var layout = CreateFcLayout("income", view.Rows.Select(row => row.State).ToArray(), columns);
        var sorted = Array.IndexOf(BalanceColumns, this.balanceSort);
        var chosen = DrawFcHeadings(layout, columns, sorted);
        this.balanceSort = chosen < 0 ? BalanceSort.Company : BalanceColumns[chosen];
        if (BeginFcList("income-list"))
        {
            foreach (var row in view.Rows) DrawBalanceRow(view, row, layout);
            DrawUnassignedWallets(view, layout);
        }
        EndFcList();

        // Opened here rather than inside the list so the popup ID matches the modal's ID stack.
        if (this.openForgetWalletModal)
        {
            ImGui.OpenPopup(ForgetWalletPopupId);
            this.openForgetWalletModal = false;
        }
        DrawForgetWalletModal();
    }

    private static string FormatGil(long? gil) => gil?.ToString("N0") ?? "–";

    private void DrawBalanceRow(BalanceView view, FcBalanceRow fc, FcLayout layout)
    {
        var row = BeginFcRow(fc.State, layout);
        var balance = fc.Balance;
        if (row.Visible)
        {
            if (balance.RecordedGil > 0)
                DrawFcBar(layout, (row.Min.Y + row.Max.Y) / 2, 8f, view.Highest, (balance.WalletGil ?? 0, PlannerTheme.Gil), (balance.ChestGil ?? 0, PlannerTheme.GilPart));
            DrawFcCell(layout, 0, row.Text, balance.WalletGil is { } wallets ? wallets.ToString("N0") : fc.CharactersMissing ? "Not seen" : "Not counted",
                balance.WalletGil is null ? Kit.Faint : PlannerTheme.Muted);
            DrawFcCell(layout, 1, row.Text, balance.ChestGil is { } chest ? chest.ToString("N0") : "Not seen", balance.ChestGil is null ? Kit.Faint : PlannerTheme.Muted);
            DrawFcCell(layout, 2, row.Text, FormatGil(balance.RecordedGil), balance.RecordedGil is null ? Kit.Faint : PlannerTheme.Text);
            DrawFcCell(layout, 3, row.Text, fc.OldestAtUtc is { } at ? PlannerTime.Ago(this.fleetNow - at) : "–", Kit.Faint);
        }
        if (!row.Open) return;

        var s = Kit.S;
        var start = ImGui.GetCursorScreenPos().Y;
        var unknown = fc.State.GameFreeCompanyId is null;
        var y = BeginFcDetail(fc.State.FcIdKey, layout, unknown ? "SubmarineTracker's ID for this FC could not be read, so no gil can be matched to it."
            : (fc.CharactersMissing, fc.ChestMissing) switch
            {
                (true, true) => "Log in on a character of this FC and open the FC chest to count their gil.",
                (true, false) => "Log in on a character of this FC to count its gil.",
                (false, true) => "Open the FC chest once to count its gil.",
                _ => balance.IncludedWalletCount == balance.Characters.Count ? "Everything here is part of the total."
                    : $"{balance.Characters.Count - balance.IncludedWalletCount} of {Kit.Count(balance.Characters.Count, "character")} left out of the total.",
            }, unknown ? PlannerTheme.Amber : PlannerTheme.Text);
        foreach (var wallet in balance.Characters)
        {
            Kit.Rule(layout.Name, layout.Right - 14f * s, y, .8f);
            y = DrawWalletRow(wallet, layout, y, wallet.World == fc.State.World ? "" : wallet.World);
        }
        if (balance.Chest is { } counted)
        {
            Kit.Rule(layout.Name, layout.Right - 14f * s, y, .8f);
            var text = MathF.Round(y + (WalletRowHeight * s - Kit.Line) / 2);
            Kit.Text(layout.Name, text, "FC chest", PlannerTheme.Text);
            DrawFcCell(layout, 1, text, counted.Gil.ToString("N0"), PlannerTheme.Muted);
            DrawSeen(layout, 3, text, counted.ObservedAtUtc, live: false);
            y += WalletRowHeight * s;
        }
        EndFcDetail(fc.State.FcIdKey, start, y, layout);
    }

    private const float WalletRowHeight = 33f;

    private void DrawUnassignedWallets(BalanceView view, FcLayout layout)
    {
        if (view.Unassigned.Count == 0) return;
        var s = Kit.S;
        var origin = ImGui.GetCursorScreenPos();
        var top = origin.Y + (view.Rows.Count == 0 ? 0 : 12f * s);
        var x = Kit.Text(layout.Name, top + (ImGui.GetFrameHeight() - Kit.Line) / 2, "Characters without an FC", Kit.Faint);
        ImGui.SetCursorScreenPos(new Vector2(x + 3f * s, top));
        Kit.Help("unassigned", "These belong to no FC, or their FC is not known yet. Tick the ones whose gil should be part of the total.");
        var y = top + ImGui.GetFrameHeight();
        foreach (var wallet in view.Unassigned)
        {
            y = DrawWalletRow(wallet, layout, y, wallet.World);
            Kit.Rule(layout.Name, layout.Right, y, .38f);
        }
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y));
        ImGui.Dummy(new Vector2(1, 0));
    }

    private float DrawWalletRow(CharacterGilObservation wallet, FcLayout layout, float top, string world)
    {
        var s = Kit.S;
        var height = WalletRowHeight * s;
        var text = MathF.Round(top + (height - Kit.Line) / 2);
        var control = top + (height - ImGui.GetFrameHeight()) / 2;
        var counted = wallet.IsIncludedInTotals();
        var name = world.Length == 0 ? wallet.CharacterName : $"{wallet.CharacterName} @ {world}";
        var room = layout.Bar - 12f * s - layout.Name;
        Kit.Text(layout.Name, text, Kit.Fit(name, room), counted ? PlannerTheme.Text : PlannerTheme.Muted);
        if (Kit.W(name) > room && Kit.Pointed(new Vector2(layout.Name, top), new Vector2(layout.Name + room, top + height)))
        {
            PlannerUi.BeginTooltip(260f * s);
            PlannerUi.WrappedText(name);
            PlannerUi.EndTooltip();
        }

        var blocked = this.getBalanceStorageStatus().WritesBlocked;
        ImGui.SetCursorScreenPos(new Vector2(layout.Bar, control));
        ImGui.BeginDisabled(blocked);
        if (ImGui.Checkbox($"Count##include-wallet-{wallet.CharacterId}", ref counted))
        {
            this.heldBalanceOrder ??= this.balanceView!.Rows.Select(row => row.State.FcIdKey).ToArray();
            this.setWalletIncluded(wallet.CharacterId, counted);
        }
        ImGui.EndDisabled();
        PlannerUi.Tooltip(blocked ? "The file with the gil counts cannot be written. Restore access to it, then reload the plugin."
            : counted ? "Part of the total. Untick to leave it out: the character is still counted when you log in." : "Tick to add this character's gil to the total.");
        DrawFcCell(layout, 0, text, wallet.Gil.ToString("N0"), wallet.IsIncludedInTotals() ? PlannerTheme.Muted : Kit.Faint);
        DrawSeen(layout, 3, text, wallet.ObservedAtUtc, wallet.IsLive);

        ImGui.SetCursorScreenPos(new Vector2(layout.Right - 28f * s, control));
        if (Kit.IconButton($"forget-wallet-{wallet.CharacterId}", FontAwesomeIcon.Trash, wallet.IsLive
                ? "This character is logged in. Switch characters before you forget its gil." : "Forget this character's gil, for example after it left the FC",
                Kit.Faint, enabled: !wallet.IsLive))
        {
            this.pendingForgottenWalletCharacterId = wallet.CharacterId;
            this.openForgetWalletModal = true;
        }
        return top + height;
    }

    private void DrawSeen(FcLayout layout, int column, float y, DateTimeOffset at, bool live)
    {
        var text = live ? "Now" : PlannerTime.Ago(this.fleetNow - at);
        DrawFcCell(layout, column, y, text, Kit.Faint);
        var right = layout.Cells[column];
        if (!Kit.Pointed(new Vector2(right - Kit.W(text), y), new Vector2(right, y + Kit.Line))) return;
        PlannerUi.BeginTooltip(230f * Kit.S);
        PlannerUi.WrappedText(live ? "This character is logged in" : PlannerTime.Exact(at));
        PlannerUi.EndTooltip();
    }

    private void DrawForgetWalletModal()
    {
        if (!ImGui.BeginPopupModal(ForgetWalletPopupId, ImGuiWindowFlags.AlwaysAutoResize)) return;
        var wallet = this.getGilBalances().Characters.FirstOrDefault(item => item.CharacterId == this.pendingForgottenWalletCharacterId);
        var name = wallet is null ? "this character" : string.IsNullOrWhiteSpace(wallet.World) ? wallet.CharacterName : $"{wallet.CharacterName} @ {wallet.World}";
        ImGui.TextUnformatted($"Forget the gil remembered for {name}?");
        ImGui.TextColored(PlannerTheme.Muted, "Nothing changes in game. It is counted again the next time you play this character.");
        var blocked = this.getBalanceStorageStatus().WritesBlocked;
        if (blocked) ImGui.TextColored(PlannerTheme.Amber, "The file with the gil counts cannot be written. Restore access to it, then reload the plugin.");
        else if (wallet?.IsLive == true) ImGui.TextColored(PlannerTheme.Amber, "This character is logged in. Switch characters first.");
        else if (wallet is null) ImGui.TextColored(PlannerTheme.Amber, "This count is no longer there.");
        ImGui.Spacing();
        ImGui.BeginDisabled(blocked || wallet is null || wallet.IsLive);
        var forget = PlannerUi.IconButtonWithText("confirm-forget-wallet", FontAwesomeIcon.Trash, "Forget");
        ImGui.EndDisabled();
        ImGui.SameLine();
        var cancel = PlannerUi.IconButtonWithText("cancel-forget-wallet", FontAwesomeIcon.Times, "Cancel");
        if (forget && wallet is not null) this.forgetWalletObservation(wallet.CharacterId);
        if (forget || cancel)
        {
            this.pendingForgottenWalletCharacterId = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }
}
