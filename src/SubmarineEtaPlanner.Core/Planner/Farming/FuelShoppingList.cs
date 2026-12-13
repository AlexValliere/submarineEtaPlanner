namespace SubmarineEtaPlanner.Planner;

internal sealed record FuelShoppingRow(FcState Fleet, FleetFuelPresentation Fuel, long TanksToBuy);
internal sealed record OmittedFuelPurchase(FcState Fleet, string Reason, bool CheckStock);

internal sealed record FuelShoppingList(IReadOnlyList<FuelShoppingRow> Rows,
    IReadOnlyList<OmittedFuelPurchase> Omitted, Int128 Total)
{
    public static ReadOnlySpan<int> Periods => [1, 3, 6, 12];

    /// <summary>The caller supplies the visible FCs after search and role filters. Each FC keeps its own reserve and surplus.</summary>
    public static FuelShoppingList Create(IReadOnlyList<FcOperationalProjection> visible,
        IReadOnlyDictionary<string, FleetFuelPresentation> fuelByFc, DateTimeOffset now, int months)
    {
        if (!Periods.Contains(months)) throw new ArgumentOutOfRangeException(nameof(months));
        var rows = new List<FuelShoppingRow>();
        var omitted = new List<OmittedFuelPurchase>();
        Int128 total = 0;
        foreach (var projection in visible)
        {
            var fc = projection.State;
            var fuel = fuelByFc[fc.FcIdKey];
            if (!fuel.HasFarming) continue;
            // Do this on every draw, just like the individual FC cards. A departure can cross a
            // calendar-month cutoff while both the stock and the cached forecast remain valid.
            if (fuel.NeedsStockCheck || fuel.NeedsSetup ||
                FuelRunwayCalculator.CalculatePurchasePlan(fuel.Forecast, fuel.Cycles, now) is not { } plan)
            {
                var reason = fuel.NeedsStockCheck ? fuel.StockCheckMessage
                    : fuel.Stock.UnavailableReason ?? fuel.Forecast.Warnings.FirstOrDefault()
                    ?? "The farming schedule is incomplete. Check the routes and fuel source.";
                omitted.Add(new(fc, reason, fuel.NeedsStockCheck));
                continue;
            }
            var tanks = months switch
            {
                1 => plan.OneMonth,
                3 => plan.ThreeMonths,
                6 => plan.SixMonths,
                _ => plan.TwelveMonths,
            };
            total += tanks;
            rows.Add(new(fc, fuel, tanks));
        }

        return new(rows.OrderBy(row => row.Fuel.Forecast.RefillBeforeUtc ?? DateTimeOffset.MaxValue)
                .ThenBy(row => row.Fleet.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Fleet.FcIdKey, StringComparer.Ordinal).ToArray(),
            omitted.OrderBy(row => row.Fleet.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray(), total);
    }
}
