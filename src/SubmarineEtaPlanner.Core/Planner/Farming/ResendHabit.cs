namespace SubmarineEtaPlanner.Planner;

/// <summary>One cycle of a submarine without its voyage: in port before it left, and back until its result was opened.</summary>
/// <param name="Rank">The rank it sailed with, which says whether it was leveling then.</param>
internal readonly record struct ResendWait(string FcIdKey, long SubmarineId, int Rank, DateTimeOffset CollectedAtUtc, TimeSpan Length)
{
    /// <summary>Enough to hold three waits of someone who is away once a month.</summary>
    public const int HistoryWeeks = 16;

    // The game and the voyage data round differently, and a submarine can be collected the minute it is back.
    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(10);

    /// <summary>
    /// SubmarineTracker dates a voyage by when its result was opened. The time between two of them is one voyage and one wait,
    /// which is what forecasts add up for every cycle.
    /// </summary>
    public static ResendWait[] Read(IEnumerable<FcState> fleets, ISubmarineCatalog catalog, IRouteSelectionCatalog routes, DateTimeOffset now)
    {
        var since = now.AddDays(-7 * HistoryWeeks);
        var builds = new Dictionary<(SubmarineBuildParts, int), SubmarineBuild?>();
        var orders = new Dictionary<SectorSetSignature, IReadOnlyList<uint>>();
        var voyages = new Dictionary<(SectorSetSignature, int Speed), TimeSpan>();
        var waits = new List<ResendWait>();
        foreach (var fleet in fleets)
        foreach (var submarine in fleet.Submarines)
        {
            var history = submarine.VoyageHistory;
            var start = waits.Count;
            var impossible = 0;
            for (var index = 1; index < history.Count; index++)
            {
                var voyage = history[index];
                if (voyage.ReturnAtUtc < since || voyage.ReturnAtUtc > now) continue;
                if (Duration(submarine.BuildParts, voyage) is not { } duration) continue;
                var wait = voyage.ReturnAtUtc - history[index - 1].ReturnAtUtc - duration;
                if (wait < -Tolerance) impossible++;
                else waits.Add(new(fleet.FcIdKey, submarine.SubmarineId, voyage.Rank, voyage.ReturnAtUtc, wait < TimeSpan.Zero ? TimeSpan.Zero : wait));
            }
            // Parts of another speed can have the same stats. Most voyages do not fit between two returns then.
            if (impossible > waits.Count - start) waits.RemoveRange(start, waits.Count - start);
        }
        return [.. waits];

        // The history has no parts. Today's count for a voyage only if they had the stats that were recorded.
        TimeSpan? Duration(SubmarineBuildParts parts, VoyageObservation voyage)
        {
            if (!builds.TryGetValue((parts, voyage.Rank), out var build))
                builds.Add((parts, voyage.Rank), build = catalog.ResolveBuild(parts, voyage.Rank));
            if (build is null || build.Surveillance != voyage.Surveillance || build.Retrieval != voyage.Retrieval || build.Favor != voyage.Favor) return null;
            var sectors = SectorSetSignature.Create(voyage.SectorIds);
            if (!voyages.TryGetValue((sectors, build.Speed), out var duration))
            {
                if (!orders.TryGetValue(sectors, out var order)) orders.Add(sectors, order = routes.OrderStops(voyage.SectorIds));
                voyages.Add((sectors, build.Speed), duration = catalog.CalculateDuration(order, build));
            }
            return duration > TimeSpan.Zero ? duration : null;
        }
    }
}

/// <summary>How long submarines usually wait, as one number for a forecast.</summary>
/// <param name="Average">Forecasts add up many cycles, so only the average gives the right total.</param>
/// <param name="Returns">The returns it is the average of.</param>
/// <param name="Breaks">Returns after a long break, such as a holiday. They are not part of the average.</param>
/// <param name="Weeks">How far back it looks.</param>
/// <param name="FewestWeeks">The same for the FC that needs to go back the least.</param>
internal sealed record ResendHabit(TimeSpan Average, int Returns, int Breaks, int Weeks, int FewestWeeks)
{
    public const int MinimumReturns = 10;

    // Whole weeks, or a weekend more or less would move the number of someone who plays on weekends.
    private const int RecentWeeks = 4;
    private const int LongestWeeks = 12;
    private const int Step = 30;
    private const int HabitFromTimes = 3;
    private static readonly TimeSpan ShortestBreak = TimeSpan.FromDays(2);

    // Weekends are different from other days, so less than a week says little.
    private static readonly TimeSpan MinimumSpan = TimeSpan.FromDays(7);
    private static readonly TimeSpan FirstWeeks = TimeSpan.FromDays(28);

    /// <summary>In half hours. It is not more exact than that, and every return would move it otherwise.</summary>
    public int Minutes => (int)Math.Round(Average.TotalMinutes / Step, MidpointRounding.AwayFromZero) * Step;

    /// <summary>Each FC by its last 4 weeks, or by 12 when it is often left alone for days or there is too little in 4.</summary>
    /// <returns>Null while there are too few returns, or less than a week of them.</returns>
    public static ResendHabit? Of(IEnumerable<ResendWait> waits, DateTimeOffset now)
    {
        var used = new List<ResendWait>();
        var (perDay, minutesPerDay) = (0d, 0d);
        var (breaks, most, fewest) = (0, 0, int.MaxValue);
        foreach (var fleet in waits.GroupBy(wait => wait.FcIdKey, StringComparer.OrdinalIgnoreCase))
        {
            // What is rare shows over the whole time. Judged by 12 weeks, a visit once a month would come and go as a break.
            var known = Within(fleet, ResendWait.HistoryWeeks);
            var kept = WithoutBreaks(known);
            // How many of the long waits fall into 4 weeks is luck, and they decide the average.
            var weeks = kept.All(wait => wait.Length <= ShortestBreak) && SaysEnough(Within(kept, RecentWeeks)) ? RecentWeeks : LongestWeeks;
            var counted = Within(kept, weeks);
            breaks += Within(known, weeks).Length - counted.Length;
            if (counted.Length == 0 || IsTooNew(known, kept, now)) continue;
            // By the day, or an FC that needs 12 weeks would weigh three times as much as one with enough in 4.
            var span = Math.Clamp((now - counted.Min(wait => wait.CollectedAtUtc - wait.Length)).TotalDays, 1, 7 * weeks);
            perDay += counted.Length / span;
            minutesPerDay += counted.Sum(wait => wait.Length.TotalMinutes) / span;
            used.AddRange(counted);
            (most, fewest) = (Math.Max(most, weeks), Math.Min(fewest, weeks));
        }
        return SaysEnough(used) ? new(TimeSpan.FromMinutes(minutesPerDay / perDay), used.Count, breaks, most, fewest) : null;

        ResendWait[] Within(IEnumerable<ResendWait> all, int weeks)
            => [.. all.Where(wait => wait.CollectedAtUtc >= now.AddDays(-7 * weeks) && wait.CollectedAtUtc <= now)];
    }

    /// <summary>
    /// After a new start or other parts, the first free weekends look like breaks. An average without them would be far too short.
    /// </summary>
    public static bool IsTooNew(IReadOnlyCollection<ResendWait> fleet, DateTimeOffset now) => IsTooNew(fleet, WithoutBreaks(fleet), now);

    private static bool IsTooNew(IReadOnlyCollection<ResendWait> fleet, ResendWait[] kept, DateTimeOffset now)
    {
        if (kept.Length == fleet.Count) return false;
        if (kept.Length == 0) return true;
        // The wait before the first of them does not count. After months away, that is the absence itself.
        var began = kept.Min(wait => wait.CollectedAtUtc - wait.Length);
        return now - began < FirstWeeks && fleet.Except(kept).Any(wait => wait.CollectedAtUtc - wait.Length >= began);
    }

    private static bool SaysEnough(IReadOnlyCollection<ResendWait> waits) => waits.Count >= MinimumReturns &&
        waits.Max(wait => wait.CollectedAtUtc) - waits.Min(wait => wait.CollectedAtUtc) >= MinimumSpan;

    /// <summary>
    /// Leaves out long waits that are rare in an FC. One that comes back, such as from Sunday to Saturday, is how the player plays and has to count.
    /// </summary>
    private static ResendWait[] WithoutBreaks(IReadOnlyCollection<ResendWait> fleet)
    {
        var inOrder = fleet.OrderBy(wait => wait.CollectedAtUtc).ToArray();
        return [.. fleet.Where(wait => wait.Length <= ShortestBreak || Times(wait.Length / 2) >= HabitFromTimes)];

        // All submarines of an FC wait through the same holiday, so waits that overlap are one time.
        int Times(TimeSpan atLeast)
        {
            var times = 0;
            var until = DateTimeOffset.MinValue;
            foreach (var wait in inOrder)
            {
                if (wait.Length < atLeast || wait.CollectedAtUtc - wait.Length < until) continue;
                times++;
                until = wait.CollectedAtUtc;
            }
            return times;
        }
    }

    public bool Matches(int minutes) => Math.Abs(minutes - Minutes) < Step;

    /// <summary>Far enough from what forecasts count to move their dates.</summary>
    public bool IsFarFrom(int minutes)
    {
        var apart = Math.Abs(minutes - Minutes);
        return apart >= 60 && apart * 4 >= Math.Max(minutes, Minutes);
    }

    /// <summary>What submarines usually do, to go behind who they are.</summary>
    public string Waiting => Minutes == 0 ? "are usually sent again at once" : $"usually wait {SettingsText.Delay(Minutes)}";

    /// <summary>What the number rests on.</summary>
    public string Evidence => $"The average of {IncomeText.Returns(Returns)} in the last {FewestWeeks} weeks{(Weeks == FewestWeeks ? "" : $", or {Weeks} for FCs you visit less often")}: " +
        "the time from one return you collected to the next, without the voyage." +
        (Breaks == 0 ? "" : $" {IncomeText.Returns(Breaks)} after a long break {(Breaks == 1 ? "is" : "are")} left out.");
}

/// <summary>The usual wait of some submarines, and of each FC with enough returns of its own.</summary>
internal sealed record ResendGroup(ResendHabit Habit, IReadOnlyList<(FcState Fleet, ResendHabit Habit)> Fleets)
{
    public static ResendGroup? Of(IReadOnlyList<FcState> fleets, IEnumerable<ResendWait> waits, DateTimeOffset now)
    {
        var all = waits.ToArray();
        if (ResendHabit.Of(all, now) is not { } habit) return null;
        var byFleet = all.ToLookup(wait => wait.FcIdKey, StringComparer.OrdinalIgnoreCase);
        var habits = new List<(FcState, ResendHabit)>();
        foreach (var fleet in fleets.OrderBy(fleet => fleet.DisplayName, StringComparer.OrdinalIgnoreCase))
            if (ResendHabit.Of(byFleet[fleet.FcIdKey], now) is { } own) habits.Add((fleet, own));
        return new(habit, habits);
    }

    /// <summary>"from 2h to 60h" when FCs are so different that the average may be true for none of them.</summary>
    public string? Range
    {
        get
        {
            if (Fleets.Count < 2) return null;
            var (least, most) = (Fleets.Min(fleet => fleet.Habit.Minutes), Fleets.Max(fleet => fleet.Habit.Minutes));
            return most - least < 240 || most < least * 2 ? null : $"from {(least == 0 ? "0h" : SettingsText.Delay(least))} to {SettingsText.Delay(most)}";
        }
    }

    /// <summary>For a page that rests on the setting, when the setting is far from what these submarines do.</summary>
    public string? Hint(string what, string who, int current) => !Habit.IsFarFrom(current) ? null
        : $"{what} {(current == 0 ? "no wait" : SettingsText.Delay(current))} before each resend. {who} {(Range is { } range ? $"wait {range}, depending on the FC" : Habit.Waiting)}.";
}

/// <summary>What the setting for every FC is compared with. Null where there is too little to go by.</summary>
/// <param name="All">Everything that follows the setting. Nothing is forecast for paused submarines.</param>
/// <param name="Leveling">Leveling dates always count the setting, also for a submarine that got its own delay as a farmer.</param>
/// <param name="Farming">Farmers without a delay of their own.</param>
/// <param name="LeavesOutOwn">Whether farmers with their own delay were skipped.</param>
internal sealed record ResendRhythm(ResendGroup? All, ResendGroup? Leveling, ResendGroup? Farming, bool LeavesOutOwn)
{
    public static readonly ResendRhythm Unknown = new(null, null, null, false);

    public static ResendRhythm Of(IReadOnlyList<FcState> fleets, IReadOnlyList<ResendWait> waits,
        IReadOnlyDictionary<string, FcPreferences> preferences, int targetRank, DateTimeOffset now)
    {
        var roles = new Dictionary<(string, long), (EffectiveSubmarineRole Now, SubmarineAssignment Assignment, int Target)>();
        var leavesOut = false;
        foreach (var fleet in fleets)
        {
            var saved = preferences.GetValueOrDefault(fleet.FcIdKey);
            if (saved?.Hidden == true) continue;
            foreach (var submarine in fleet.Submarines)
            {
                var own = saved?.Submarines.GetValueOrDefault(submarine.SubmarineId);
                var (assignment, target) = (own?.Assignment ?? SubmarineAssignment.Auto, saved?.TargetRankOverride ?? targetRank);
                var role = SubmarineRoleResolver.Resolve(assignment, submarine.Rank, target);
                if (role == EffectiveSubmarineRole.Paused) continue;
                if (own?.CollectionDelayMinutes is null || role == EffectiveSubmarineRole.Leveling) roles[(fleet.FcIdKey, submarine.SubmarineId)] = (role, assignment, target);
                else leavesOut |= submarine.VoyageHistory.Count > 0;
            }
        }
        // A farmer's voyages from before the target rank were other routes, with other waits after them.
        var counted = waits.Where(wait => roles.TryGetValue((wait.FcIdKey, wait.SubmarineId), out var role) &&
            SubmarineRoleResolver.Resolve(role.Assignment, wait.Rank, role.Target) == role.Now)
            // For both roles at once, or one page would speak about an FC while the other cannot tell yet.
            .GroupBy(wait => wait.FcIdKey).Where(fleet => !ResendHabit.IsTooNew([.. fleet], now)).SelectMany(fleet => fleet).ToArray();
        ResendGroup? Only(EffectiveSubmarineRole role) => ResendGroup.Of(fleets, counted.Where(wait => roles[(wait.FcIdKey, wait.SubmarineId)].Now == role), now);
        return new(ResendGroup.Of(fleets, counted, now), Only(EffectiveSubmarineRole.Leveling), Only(EffectiveSubmarineRole.Farming), leavesOut);
    }

    /// <summary>What to say under the setting. Leveling submarines and farmers get a line each when one number would be wrong for both.</summary>
    /// <returns>Each line with the minutes it offers, or null when the setting is that already.</returns>
    public IReadOnlyList<(string Text, int? Use, ResendGroup Group)> Lines(int current)
    {
        if (Leveling is { } leveling && Farming is { } farming && leveling.Habit.IsFarFrom(farming.Habit.Minutes))
            return [Line("Leveling submarines", leveling), Line("Farmers", farming)];
        // While only one of them is known, a few returns of the other can pull the number away from both.
        if (Leveling is null && Farming is { } farmers && All?.Habit.IsFarFrom(farmers.Habit.Minutes) != false) return [Line("Farmers", farmers)];
        if (Farming is null && Leveling is { } levelers && All?.Habit.IsFarFrom(levelers.Habit.Minutes) != false) return [Line("Leveling submarines", levelers)];
        if (All is not { } all) return [];
        var minutes = all.Habit.Minutes;
        return [all.Habit.Matches(current) ? (all.Range is { } range ? $"That matches your average. FCs take {range}." : "That matches how long you usually take.", null, all)
            : ($"You usually resend {(minutes == 0 ? "at once" : $"after {SettingsText.Delay(minutes)}")}{Spread(all)}.", minutes, all)];

        (string, int?, ResendGroup) Line(string who, ResendGroup group)
            => ($"{who} {group.Habit.Waiting}{Spread(group)}.", group.Habit.Matches(current) ? null : group.Habit.Minutes, group);
        static string Spread(ResendGroup group) => group.Range is { } range ? $", {range} depending on the FC" : "";
    }
}
