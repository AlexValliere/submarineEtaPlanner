using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private int shoppingMonths = 1;

    private void DrawFuelShoppingList(IReadOnlyList<FcOperationalProjection> fleets,
        IReadOnlyDictionary<string, FleetFuelPresentation> fuel, DateTimeOffset now)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(PlannerUi.Muted, "Buy enough for");
        ImGui.SameLine();
        var periods = FuelShoppingList.Periods;
        this.shoppingMonths = periods[Kit.Segments("shop-months", periods.IndexOf(this.shoppingMonths), "1 month", "3 months", "6 months", "12 months")];

        var list = FuelShoppingList.Create(fleets, fuel, now, this.shoppingMonths);
        var count = list.Rows.Count + list.Omitted.Count;
        if (count == 0)
        {
            PlannerUi.WrappedText("No farming submarines match this view. Show every FC in view options or clear the search.", PlannerUi.Muted);
            return;
        }

        ImGui.Spacing();
        using (this.typography.Heading())
        {
            PlannerUi.WrappedText(list.Rows.Count == 0 ? "Purchase estimate unavailable" : $"{list.Total:N0} tanks to buy",
                list.Rows.Count == 0 ? PlannerUi.Amber : PlannerTheme.Text);
        }
        var cutoff = now.ToUniversalTime().AddMonths(this.shoppingMonths);
        PlannerUi.WrappedText($"For {(list.Omitted.Count > 0 ? $"{list.Rows.Count} of {Kit.Count(count, "farming FC")}" : Kit.Count(count, "farming FC"))}, every departure until {PlannerTime.Day(cutoff, now)}.",
            list.Omitted.Count > 0 ? PlannerUi.Amber : PlannerUi.Muted);
        PlannerUi.WrappedText("Each FC keeps its own safety stock. Extra tanks stay with that FC." +
            (list.Rows.Sum(row => row.Fuel.LevelingCount) is > 0 and var leveling ? $" {Kit.Count(leveling, "leveling submarine")} in these FCs {(leveling == 1 ? "is" : "are")} included." : ""), PlannerUi.Muted);
        foreach (var row in list.Rows)
            if (row.Fuel.UncountedNote is { } uncounted) PlannerUi.WrappedText($"{row.Fleet.DisplayName}: {uncounted}", PlannerUi.Amber);
        if (list.Rows.Count > 0)
        {
            ImGui.Spacing();
            if (ImGui.GetContentRegionAvail().X < 730f * ImGuiHelpers.GlobalScale)
            {
                foreach (var row in list.Rows)
                {
                    ImGui.Separator();
                    PlannerUi.WrappedText($"{row.Fleet.DisplayName} · {row.TanksToBuy:N0} to buy");
                    PlannerUi.WrappedText($"{row.Fuel.HolderLabel} · {row.Fuel.Forecast.Reserve:N0} safety stock", PlannerUi.Muted);
                    PlannerUi.WrappedText($"Refill by: {ShoppingDeadline(row, now)}", FuelStatusColor(row.Fuel));
                }
            }
            else DrawShoppingTable(list.Rows, now);
        }

        if (list.Omitted.Count == 0) return;
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextColored(PlannerUi.Amber, $"Not in this total: {Kit.Count(list.Omitted.Count, "FC")}");
        foreach (var omitted in list.Omitted)
        {
            ImGui.Spacing();
            PlannerUi.WrappedText(omitted.Fleet.DisplayName);
            var label = omitted.CheckStock ? "Enter count" : "Fuel setup";
            PlannerUi.SameLineIfFits(label);
            if (ImGui.SmallButton($"{label}##shop-setup-{omitted.Fleet.FcIdKey}"))
                RequestFcNavigation(omitted.Fleet.FcIdKey, PlannerPage.FcSetup, fuel: true);
            PlannerUi.WrappedText(omitted.Reason, PlannerUi.Amber);
        }
    }

    private static string ShoppingDeadline(FuelShoppingRow row, DateTimeOffset now)
        => row.Fuel.Forecast.RefillBeforeUtc is { } time
            ? time <= now ? "Now" : PlannerTime.When(time, now)
            : "Not soon";

    private static void DrawShoppingTable(IReadOnlyList<FuelShoppingRow> rows, DateTimeOffset now)
    {
        if (!ImGui.BeginTable("shop-purchases", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV |
                ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.NoSavedSettings)) return;
        ImGui.TableSetupColumn("Refill by", ImGuiTableColumnFlags.WidthStretch, 1.15f);
        ImGui.TableSetupColumn("FC", ImGuiTableColumnFlags.WidthStretch, 1.1f);
        ImGui.TableSetupColumn("Carried by", ImGuiTableColumnFlags.WidthStretch, 1.6f);
        ImGui.TableSetupColumn("Safety stock", ImGuiTableColumnFlags.WidthStretch, .72f);
        ImGui.TableSetupColumn("To buy", ImGuiTableColumnFlags.WidthStretch, .8f);
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        DrawTableText("Refill by");
        DrawTableText("FC");
        DrawTableText("Carried by");
        DrawTableText("Safety stock", rightAligned: true);
        DrawTableText("To buy", rightAligned: true);
        foreach (var row in rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(ShoppingDeadline(row, now), FuelStatusColor(row.Fuel));
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(row.Fleet.DisplayName);
            ImGui.TableNextColumn();
            PlannerUi.WrappedText(row.Fuel.HolderLabel);
            PlannerUi.Tooltip(FuelStockPresentation.Describe(row.Fuel.Stock, now).ResultLine);
            DrawTableText(row.Fuel.Forecast.Reserve.ToString("N0"), rightAligned: true);
            DrawTableText(row.TanksToBuy.ToString("N0"), rightAligned: true);
        }
        ImGui.EndTable();
    }
}
