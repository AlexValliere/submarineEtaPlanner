namespace SubmarineEtaPlanner.Planner;

public enum FuelRunwayStatus
{
    Healthy,
    Low,
    Critical,
    Unavailable,
}

public enum FuelStockUsability
{
    Current,
    LastObservedScheduleCompatible,
    StaleAfterKnownDeparture,
    Unavailable,
}

public sealed record FuelRunwayForecast(
    int? StockBasis,
    DateTimeOffset? StockObservedAtUtc,
    FuelStockSourceKind? StockSource,
    FuelStockUsability StockUsability,
    int Reserve,
    int? TanksPerFullResend,
    double TanksPerDay,
    int FullFleetSendsRemaining,
    DateTimeOffset? RefillBeforeUtc,
    TimeSpan? ApproximateRunway,
    FuelRunwayStatus Status,
    IReadOnlyList<string> Warnings);

/// <summary>Alternative tank purchases for the same FC, each including its safety stock.</summary>
public sealed record FuelPurchasePlan(long OneMonth, long ThreeMonths, long SixMonths, long TwelveMonths);

public static class FuelRunwayCalculator
{
    public static readonly TimeSpan LowRunwayThreshold = TimeSpan.FromDays(7);
    public static readonly TimeSpan DefensiveSimulationHorizon = TimeSpan.FromDays(3650);

    private const int MaximumDepartureGroups = 100_000;

    /// <param name="activeFarmingSubmarineCount">How many submarines have to be in <paramref name="farmingCycles"/> for it to be complete.</param>
    /// <param name="departures">When the voyages under way left, for every submarine of the FC whatever its role.</param>
    public static FuelRunwayForecast Calculate(
        ResolvedFuelStock stock,
        IReadOnlyList<FarmingCyclePlan> farmingCycles,
        int activeFarmingSubmarineCount,
        int? fixedReserve,
        DateTimeOffset now,
        IEnumerable<DateTimeOffset?>? departures = null)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(farmingCycles);
        if (activeFarmingSubmarineCount < 0)
            throw new ArgumentOutOfRangeException(nameof(activeFarmingSubmarineCount));
        if (fixedReserve is < 0)
            throw new ArgumentOutOfRangeException(nameof(fixedReserve));

        var nowUtc = now.ToUniversalTime();
        var warnings = new List<string>();
        var cycles = farmingCycles
            .OrderBy(cycle => cycle.SubmarineId)
            .ToArray();
        var distinctCycleCount = cycles.Select(cycle => cycle.SubmarineId).Distinct().Count();
        var cyclesAreComplete =
            cycles.Length == distinctCycleCount &&
            cycles.All(cycle => cycle.TanksPerVoyage > 0 && cycle.FullCycleDuration > TimeSpan.Zero) &&
            distinctCycleCount == activeFarmingSubmarineCount;

        if (!cyclesAreComplete)
        {
            warnings.Add(
                "Fuel forecast is unavailable because one or more active farming submarines do not have complete route, fuel, and duration data.");
        }

        var usableCycles = cycles
            .Where(cycle => cycle.TanksPerVoyage > 0 && cycle.FullCycleDuration > TimeSpan.Zero)
            .GroupBy(cycle => cycle.SubmarineId)
            .Select(group => group.First())
            .ToArray();
        var tanksPerDay = usableCycles.Sum(cycle => TanksPerDay(cycle, nowUtc));
        var fullDispatchTanks = usableCycles.Sum(cycle => checked((long)cycle.NextTanks));
        if (fullDispatchTanks > int.MaxValue)
        {
            warnings.Add("The fuel required for one fleet departure exceeds the supported tank count.");
            return CreateUnavailableForecast(stock, FuelStockUsability.Unavailable, fixedReserve ?? 0,
                null, tanksPerDay, warnings);
        }
        var automaticReserve = (int)fullDispatchTanks;
        int? tanksPerFullResend = cyclesAreComplete ? automaticReserve : null;
        var reserve = fixedReserve ?? automaticReserve;

        if (activeFarmingSubmarineCount == 0)
            warnings.Add("No active farming submarines consume ceruleum tanks.");

        var stockUsability = EvaluateStockUsability(stock, cycles, departures ?? [], cyclesAreComplete, warnings);
        var stockCanDriveForecast = stock.IsAvailable &&
                                    stock.CeruleumTanks is not null &&
                                    stockUsability is FuelStockUsability.Current or
                                        FuelStockUsability.LastObservedScheduleCompatible;
        if (!stockCanDriveForecast || !cyclesAreComplete)
        {
            return CreateUnavailableForecast(
                stock,
                stockUsability,
                reserve,
                tanksPerFullResend,
                tanksPerDay,
                warnings);
        }

        var stockBasis = stock.CeruleumTanks!.Value;
        var fullFleetSendsRemaining = fullDispatchTanks == 0
            ? 0
            : checked((int)Math.Max(0, ((long)stockBasis - reserve) / fullDispatchTanks));
        var approximateRunway = CalculateApproximateRunway(stockBasis, reserve, tanksPerDay, warnings);

        if (stockBasis < reserve)
        {
            warnings.Add("Ceruleum stock is already below the configured reserve.");
            return new FuelRunwayForecast(
                stockBasis,
                stock.ObservedAtUtc?.ToUniversalTime(),
                stock.Source,
                stockUsability,
                reserve,
                tanksPerFullResend,
                tanksPerDay,
                fullFleetSendsRemaining,
                nowUtc,
                TimeSpan.Zero,
                FuelRunwayStatus.Critical,
                warnings.ToArray());
        }

        var simulation = Simulate(stockBasis, reserve, usableCycles, nowUtc);
        if (simulation.HorizonExceeded)
        {
            warnings.Add(
                $"The precise refill deadline is beyond the defensive {DefensiveSimulationHorizon.TotalDays:N0}-day simulation horizon.");
        }

        // An average says little once the routes change, and the refill date already follows every planned send.
        if (usableCycles.Any(cycle => cycle.SendsBefore.Count > 0))
            approximateRunway = simulation.RefillBeforeUtc is { } refill ? refill - nowUtc : null;

        var status = DetermineStatus(simulation.RefillBeforeUtc, simulation.FirstDepartureAtUtc, nowUtc);
        return new FuelRunwayForecast(
            stockBasis,
            stock.ObservedAtUtc?.ToUniversalTime(),
            stock.Source,
            stockUsability,
            reserve,
            tanksPerFullResend,
            tanksPerDay,
            fullFleetSendsRemaining,
            simulation.RefillBeforeUtc,
            approximateRunway,
            status,
            warnings.ToArray());
    }

    /// <summary>Count departures from now up to, but excluding, each UTC calendar-month anniversary.</summary>
    public static FuelPurchasePlan? CalculatePurchasePlan(
        FuelRunwayForecast forecast,
        IReadOnlyList<FarmingCyclePlan> cycles,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        ArgumentNullException.ThrowIfNull(cycles);
        if (forecast.Status == FuelRunwayStatus.Unavailable ||
            forecast.StockUsability is not (FuelStockUsability.Current or FuelStockUsability.LastObservedScheduleCompatible) ||
            forecast.StockBasis is not { } stock || stock < 0 || forecast.Reserve < 0 ||
            forecast.TanksPerFullResend is not > 0 || cycles.Count == 0)
            return null;

        var nowUtc = now.ToUniversalTime();
        if (nowUtc.Year == DateTimeOffset.MaxValue.Year)
            return null; // No representable twelve-month endpoint.
        var oneMonthEnd = nowUtc.AddMonths(1);
        var threeMonthsEnd = nowUtc.AddMonths(3);
        var sixMonthsEnd = nowUtc.AddMonths(6);
        var twelveMonthsEnd = nowUtc.AddMonths(12);

        // Every horizon uses the same stock once. Very short cycles can exceed a long in tank costs.
        Int128 oneMonth = (long)forecast.Reserve - stock;
        Int128 threeMonths = oneMonth;
        Int128 sixMonths = oneMonth;
        Int128 twelveMonths = oneMonth;
        long fullResend = 0;
        foreach (var cycle in cycles)
        {
            if (cycle.TanksPerVoyage <= 0 || cycle.FullCycleDuration <= TimeSpan.Zero ||
                cycle.Route.Count == 0 || cycle.RouteSource == FarmingRouteSource.Missing)
                return null;

            fullResend += cycle.NextTanks;
            oneMonth += ScheduledTanks(cycle, nowUtc, oneMonthEnd);
            threeMonths += ScheduledTanks(cycle, nowUtc, threeMonthsEnd);
            sixMonths += ScheduledTanks(cycle, nowUtc, sixMonthsEnd);
            twelveMonths += ScheduledTanks(cycle, nowUtc, twelveMonthsEnd);
        }

        if (fullResend != forecast.TanksPerFullResend || twelveMonths > long.MaxValue)
            return null;

        return new FuelPurchasePlan(
            Math.Max(0, (long)oneMonth),
            Math.Max(0, (long)threeMonths),
            Math.Max(0, (long)sixMonths),
            Math.Max(0, (long)twelveMonths));
    }

    private static Int128 ScheduledTanks(FarmingCyclePlan cycle, DateTimeOffset now, DateTimeOffset end)
    {
        Int128 tanks = 0;
        foreach (var send in cycle.SendsBefore)
            if (send.AtUtc < end) tanks += send.Tanks;
        var remainingTicks = (end - RepeatsFrom(cycle, now)).Ticks;
        if (remainingTicks <= 0) return tanks;
        // The last eligible instant is one tick before the end of the window.
        var departures = 1 + (remainingTicks - 1) / cycle.FullCycleDuration.Ticks;
        return tanks + (Int128)departures * cycle.TanksPerVoyage;
    }

    private static DateTimeOffset RepeatsFrom(FarmingCyclePlan cycle, DateTimeOffset now)
    {
        var from = cycle.RepeatsFromUtc ?? cycle.NextDepartureAtUtc;
        return from > now ? from : now;
    }

    /// <summary>The routes of a leveling submarine change, so the month ahead says more than any one of them.</summary>
    private static double TanksPerDay(FarmingCyclePlan cycle, DateTimeOffset now)
        => cycle.SendsBefore.Count == 0 ? cycle.TanksPerVoyage / cycle.FullCycleDuration.TotalDays
            : (double)ScheduledTanks(cycle, now, AddClamped(now, TimeSpan.FromDays(30))) / 30;

    private static FuelStockUsability EvaluateStockUsability(
        ResolvedFuelStock stock,
        IReadOnlyList<FarmingCyclePlan> cycles,
        IEnumerable<DateTimeOffset?> departures,
        bool cyclesAreComplete,
        ICollection<string> warnings)
    {
        if (!stock.IsAvailable || stock.CeruleumTanks is null || stock.Source is null)
        {
            warnings.Add(stock.UnavailableReason ?? "Ceruleum stock is unavailable.");
            return FuelStockUsability.Unavailable;
        }

        if (stock.RecountReason is { } recount)
        {
            warnings.Add(recount);
            return FuelStockUsability.StaleAfterKnownDeparture;
        }

        if (stock.Source is FuelStockSourceKind.LiveCharacter or FuelStockSourceKind.Manual)
            return FuelStockUsability.Current;

        if (stock.Source != FuelStockSourceKind.LastObservedCharacter || stock.ObservedAtUtc is null)
        {
            warnings.Add("The locally observed tank count has no usable observation timestamp.");
            return FuelStockUsability.Unavailable;
        }

        if (!cyclesAreComplete || cycles.Any(cycle => !cycle.IsLeveling &&
                cycle.CurrentVoyageAlreadyPaid && cycle.CurrentVoyageDepartureAtUtc is null))
        {
            warnings.Add(
                "The locally observed tank count cannot be checked against every current farming voyage departure.");
            return FuelStockUsability.Unavailable;
        }

        var observedAtUtc = stock.ObservedAtUtc.Value.ToUniversalTime();
        if (cycles.Select(cycle => cycle.CurrentVoyageDepartureAtUtc).Concat(departures)
            .Any(departure => departure?.ToUniversalTime() > observedAtUtc))
        {
            warnings.Add("A tracked submarine departed after this stock count was observed.");
            var character = string.IsNullOrWhiteSpace(stock.CharacterName) || string.IsNullOrWhiteSpace(stock.World)
                ? "the fuel-holder character"
                : $"{stock.CharacterName}@{stock.World}";
            warnings.Add($"Log into {character} or enter a manual count to refresh it.");
            return FuelStockUsability.StaleAfterKnownDeparture;
        }

        return FuelStockUsability.LastObservedScheduleCompatible;
    }

    private static FuelRunwayForecast CreateUnavailableForecast(
        ResolvedFuelStock stock,
        FuelStockUsability stockUsability,
        int reserve,
        int? tanksPerFullResend,
        double tanksPerDay,
        IReadOnlyList<string> warnings)
        => new(
            stock.CeruleumTanks,
            stock.ObservedAtUtc?.ToUniversalTime(),
            stock.Source,
            stockUsability,
            reserve,
            tanksPerFullResend,
            tanksPerDay,
            FullFleetSendsRemaining: 0,
            RefillBeforeUtc: null,
            ApproximateRunway: null,
            FuelRunwayStatus.Unavailable,
            warnings.ToArray());

    private static TimeSpan? CalculateApproximateRunway(
        int stock,
        int reserve,
        double tanksPerDay,
        ICollection<string> warnings)
    {
        if (stock <= reserve)
            return TimeSpan.Zero;
        if (tanksPerDay <= 0)
            return null;

        var days = (stock - (double)reserve) / tanksPerDay;
        if (days > TimeSpan.MaxValue.TotalDays)
        {
            warnings.Add("The approximate fuel runway exceeds the supported time range.");
            return null;
        }

        return TimeSpan.FromDays(days);
    }

    private static SimulationResult Simulate(
        int stock,
        int reserve,
        IReadOnlyList<FarmingCyclePlan> cycles,
        DateTimeOffset nowUtc)
    {
        if (cycles.Count == 0)
            return new SimulationResult(null, null, HorizonExceeded: false);

        var events = cycles.Select(cycle => Departure(cycle, 0)).ToArray();
        var firstDepartureAtUtc = events.Min(item => item.AtUtc);
        var horizonAtUtc = AddClamped(nowUtc, DefensiveSimulationHorizon);
        long remaining = stock;

        for (var groupNumber = 0; groupNumber < MaximumDepartureGroups; groupNumber++)
        {
            var eventAtUtc = events.Min(item => item.AtUtc);
            if (eventAtUtc > horizonAtUtc)
                return new SimulationResult(null, firstDepartureAtUtc, HorizonExceeded: true);

            long debit = 0;
            for (var index = 0; index < events.Length; index++)
            {
                if (events[index].AtUtc != eventAtUtc)
                    continue;
                debit += events[index].Tanks;
            }

            if (remaining - debit < reserve)
                return new SimulationResult(eventAtUtc, firstDepartureAtUtc, HorizonExceeded: false);

            remaining -= debit;
            for (var index = 0; index < events.Length; index++)
            {
                if (events[index].AtUtc == eventAtUtc)
                    events[index] = events[index].Number < events[index].Cycle.SendsBefore.Count
                        ? Departure(events[index].Cycle, events[index].Number + 1)
                        : events[index] with { AtUtc = AddClamped(events[index].AtUtc, events[index].Cycle.FullCycleDuration) };
            }
        }

        return new SimulationResult(null, firstDepartureAtUtc, HorizonExceeded: true);

        // The planned sends first, then the route that repeats.
        DepartureEvent Departure(FarmingCyclePlan cycle, int number)
        {
            if (number >= cycle.SendsBefore.Count) return new(RepeatsFrom(cycle, nowUtc).ToUniversalTime(), cycle.TanksPerVoyage, number, cycle);
            var send = cycle.SendsBefore[number];
            return new(send.AtUtc > nowUtc ? send.AtUtc.ToUniversalTime() : nowUtc, send.Tanks, number, cycle);
        }
    }

    private static FuelRunwayStatus DetermineStatus(
        DateTimeOffset? refillBeforeUtc,
        DateTimeOffset? firstDepartureAtUtc,
        DateTimeOffset nowUtc)
    {
        if (refillBeforeUtc is null)
            return FuelRunwayStatus.Healthy;
        if (refillBeforeUtc <= nowUtc || refillBeforeUtc == firstDepartureAtUtc)
            return FuelRunwayStatus.Critical;
        return refillBeforeUtc <= AddClamped(nowUtc, LowRunwayThreshold)
            ? FuelRunwayStatus.Low
            : FuelRunwayStatus.Healthy;
    }

    private static DateTimeOffset AddClamped(DateTimeOffset value, TimeSpan duration)
    {
        var utc = value.ToUniversalTime();
        return duration > DateTimeOffset.MaxValue - utc
            ? DateTimeOffset.MaxValue
            : utc + duration;
    }

    private sealed record DepartureEvent(DateTimeOffset AtUtc, int Tanks, int Number, FarmingCyclePlan Cycle);

    private sealed record SimulationResult(
        DateTimeOffset? RefillBeforeUtc,
        DateTimeOffset? FirstDepartureAtUtc,
        bool HorizonExceeded);
}
