namespace SubmarineEtaPlanner.Planner;

/// <summary>One setting that would change, in the words of the page.</summary>
internal sealed record SettingsChange(string Name, string From, string To)
{
    public override string ToString() => $"{Name} {From} → {To}";
}

/// <summary>The Settings page in words.</summary>
internal static class SettingsText
{
    // The page shows the same words on its buttons, in this order.
    public static readonly string[] Models = ["Recommended", "Custom"];
    public static readonly string[] ExpEstimates = ["Average", "Guaranteed"];
    public static readonly string[] UnknownVoyages = ["Forecast without its EXP", "Leave it out"];
    public static readonly string[] Timeouts = ["Keep the last complete forecast", "Show the part that is done"];
    public static readonly string[] Simulations = ["Together", "Each on its own"];
    public static readonly string[] Rankings = ["EXP per hour", "EXP per voyage"];
    public static readonly string[] Slots = ["Unlock first", "No priority"];
    public static readonly string[] UnlockVoyages = ["May take longer", "Keep the limit"];

    /// <summary>In the order they are shown, from nothing to everything.</summary>
    public static readonly (RouteGoal Goal, string Label)[] Goals =
    [
        (RouteGoal.FastestLevelingOnly, "Nothing"),
        (RouteGoal.UnlockSubSlotsThenLevel, "Submarine slots"),
        (RouteGoal.UnlockLevelingRoutesThenLevel, "Leveling routes"),
        (RouteGoal.UnlockEverythingThenLevel, "Everything"),
    ];

    public static string Goal(RouteGoal goal) => Goals.FirstOrDefault(item => item.Goal == goal).Label ?? Goals[0].Label;

    public static string Delay(int minutes)
        => minutes == 0 ? "at once" : minutes % 60 == 0 ? $"{minutes / 60}h" : minutes < 60 ? $"{minutes} min" : $"{minutes / 60}h {minutes % 60:00}m";

    /// <summary>A link that fills a time in. "Use at once" would read as an order to hurry.</summary>
    public static string Use(int minutes) => $"Use {(minutes == 0 ? "0h" : Delay(minutes))}";

    public static string Voyage(int hours) => hours <= 0 ? "any length" : $"{hours}h";
    public static string Limit(int seconds) => seconds <= 0 ? "no limit" : $"{seconds}s";
    public static string Percent(double chance) => $"{Math.Round(chance * 100):0}%";

    /// <summary>A button's label inside a sentence, with EXP as it is.</summary>
    public static string InSentence(string label)
        => label.Length > 1 && char.IsUpper(label[1]) ? label : char.ToLowerInvariant(label[0]) + label[1..];

    /// <summary>What the chance means for someone sending submarines.</summary>
    public static string Visits(double chance)
    {
        if (chance >= .995) return "every visit finds the sector";
        var visits = 1 / Math.Clamp(chance, .01, 1);
        if (visits < 1.05) return "almost every visit finds the sector";
        // Halves matter for a few visits, and nobody plans with half a visit out of twenty.
        var said = visits < 1.95 ? Math.Round(visits, 1) : visits < 5 ? Math.Round(visits * 2) / 2 : Math.Round(visits);
        return $"about {said:0.#} visits to find a sector";
    }

    /// <summary>The slot setting only matters while the strategy has other sectors to unlock.</summary>
    public static bool UsesSlots(EtaSettings settings)
        => settings.GetEffectiveRouteGoal() is RouteGoal.UnlockLevelingRoutesThenLevel or RouteGoal.UnlockEverythingThenLevel;

    /// <summary>
    /// Only a limit can be kept or passed. The strategy does not matter: an FC can have one of its own, and this is the only place to choose for it.
    /// </summary>
    public static bool UsesUnlockVoyages(EtaSettings settings) => settings.PracticalMaxVoyageHours > 0 || settings.DurationLimitHours > 0;

    /// <summary>
    /// Every setting that would differ, in the order of the page. Settings that the chosen strategy does not show are left out:
    /// they would be a change nobody can find.
    /// </summary>
    public static IReadOnlyList<SettingsChange> Changes(EtaSettings from, EtaSettings to)
    {
        var changes = new List<SettingsChange>();
        Add("target rank", from.TargetRank.ToString(), to.TargetRank.ToString());
        Add("strategy", InSentence(Models[(int)from.EtaModel]), InSentence(Models[(int)to.EtaModel]));
        if (to.EtaModel == EtaModel.ExactRouteSearch)
        {
            // Compared with what applied before, so turning Custom on without touching it changes nothing else.
            Add("unlock first", InSentence(Goal(from.GetEffectiveRouteGoal())), InSentence(Goal(to.RouteGoal)));
            Add("best route by", Ranking(from.GetEffectiveOptimizeExpPerHour()), Ranking(to.OptimizeExpPerHour));
            Add("EXP", Exp(from.GetEffectiveExpMode()), Exp(to.ExpMode));
        }
        if (UsesSlots(to)) Add("submarine slots", Slot(from.PrioritizeSubSlots), Slot(to.PrioritizeSubSlots));
        Add("longest voyage", Voyage(from.GetEffectiveDurationLimitHours()), Voyage(to.GetEffectiveDurationLimitHours()));
        // Both saved limits move together. If only the one that Settings does not use moves, FCs with the other strategy still feel it.
        if (from.GetEffectiveDurationLimitHours() == to.GetEffectiveDurationLimitHours())
        {
            Add("longest voyage of FCs on a custom strategy", Voyage(from.DurationLimitHours), Voyage(to.DurationLimitHours));
            Add("longest voyage of FCs on the recommended strategy", Voyage(from.PracticalMaxVoyageHours), Voyage(to.PracticalMaxVoyageHours));
        }
        if (UsesUnlockVoyages(to)) Add("voyages that unlock", Unlocking(from.AllowLongerUnlockVoyages), Unlocking(to.AllowLongerUnlockVoyages));
        Add("resend after", Delay(from.CollectionDelayMinutes), Delay(to.CollectionDelayMinutes));
        Add("unlock chance", Percent(from.UnlockSuccessProbability), Percent(to.UnlockSuccessProbability));
        if (!BuildSteps.Same(from.BuildProfile, to.BuildProfile))
            changes.Add(new("builds", BuildSteps.Describe(BuildSteps.Read(from.BuildProfile)), BuildSteps.Describe(BuildSteps.Read(to.BuildProfile))));
        var (before, after) = (Path(from), Path(to));
        if (before != after)
            changes.Add(new("database", before.Length == 0 ? "standard place" : "own file", after.Length == 0 ? "standard place" : before.Length == 0 ? "own file" : "another file"));
        Add("simulation", InSentence(Simulations[(int)from.SimulationMode]), InSentence(Simulations[(int)to.SimulationMode]));
        Add("unknown voyage", Unknown(from), Unknown(to));
        Add("time for each FC", Limit(from.CalculationTimeLimitSeconds), Limit(to.CalculationTimeLimitSeconds));
        Add("when time runs out", InSentence(Timeouts[(int)from.TimeoutResultBehavior]), InSentence(Timeouts[(int)to.TimeoutResultBehavior]));
        Add("voyage limit", $"{from.SimulationSafetyVoyageCapPerSubmarine:N0}", $"{to.SimulationSafetyVoyageCapPerSubmarine:N0}");
        Add("voyage details", Shown(from.ShowRouteDiagnostics), Shown(to.ShowRouteDiagnostics));
        // Older versions could store these. They have no place on the page, but a reset removes them.
        Add("routes entered by hand", from.ManualCurrentRouteOverrides.Count.ToString(), to.ManualCurrentRouteOverrides.Count.ToString());
        return changes;

        void Add(string name, string old, string now)
        {
            if (old != now) changes.Add(new(name, old, now));
        }

        static string Exp(ExpMode mode) => InSentence(ExpEstimates[mode == ExpMode.Average ? 0 : 1]);
        static string Ranking(bool perHour) => Rankings[perHour ? 0 : 1];
        static string Slot(bool first) => InSentence(Slots[first ? 0 : 1]);
        static string Unlocking(bool longer) => InSentence(UnlockVoyages[longer ? 0 : 1]);
        static string Shown(bool shown) => shown ? "shown" : "hidden";
        static string Unknown(EtaSettings settings) => InSentence(UnknownVoyages[UnknownVoyage(settings.UnknownCurrentVoyagePolicy)]);
        static string Path(EtaSettings settings) => settings.SubmarineTrackerDatabasePathOverride?.Trim() ?? "";
    }

    /// <summary>Two of the three saved policies do the same: a route entered by hand counts under either.</summary>
    public static int UnknownVoyage(UnknownCurrentVoyagePolicy policy) => policy == UnknownCurrentVoyagePolicy.BlockSimulation ? 1 : 0;

    /// <summary>False when only the way results are shown differs, so a save does not calculate anything.</summary>
    public static bool NeedsForecast(EtaSettings from, EtaSettings to)
        => CalculationSettingsFingerprint.Create(from) != CalculationSettingsFingerprint.Create(to) ||
            // An FC with its own strategy can follow the limit that the general one does not use.
            Limits(from) != Limits(to) ||
            (from.SubmarineTrackerDatabasePathOverride ?? "") != (to.SubmarineTrackerDatabasePathOverride ?? "");

    private static (int, int, bool) Limits(EtaSettings settings)
        => (settings.DurationLimitHours, settings.PracticalMaxVoyageHours, UsesUnlockVoyages(settings) && settings.AllowLongerUnlockVoyages);

    /// <summary>The same changes with less and less detail, for a bar that has to fit on one line.</summary>
    public static IEnumerable<string> Summaries(IReadOnlyList<SettingsChange> changes)
    {
        yield return $"Unsaved: {string.Join(", ", changes)}";
        yield return $"Unsaved: {PartsText.Names([.. changes.Select(change => change.Name)], changes.Count)}";
        yield return $"{changes.Count} unsaved change{(changes.Count == 1 ? "" : "s")}";
    }

    /// <summary>How the last calculation got on with its time limit.</summary>
    public static (string Text, bool OutOfTime)? Timing(IEnumerable<FcCalculationProgress> progress, Func<string, string> tag)
    {
        var done = progress.Where(item => item is { StartedAtUtc: not null, CompletedAtUtc: not null }).ToArray();
        var late = done.Where(item => item.Status == FcCalculationStatus.TimedOut).Select(item => tag(item.FcIdKey)).ToArray();
        if (late.Length > 0) return ($"{PartsText.Names(late)} ran out of time in the last calculation.", true);
        if (done.MaxBy(item => item.CompletedAtUtc - item.StartedAtUtc) is not { } slowest) return null;
        var seconds = (slowest.CompletedAtUtc!.Value - slowest.StartedAtUtc!.Value).TotalSeconds;
        return ($"The slowest FC, {tag(slowest.FcIdKey)}, took {(seconds < 1 ? "less than a second" : $"{seconds:0}s")} last time.", false);
    }
}
