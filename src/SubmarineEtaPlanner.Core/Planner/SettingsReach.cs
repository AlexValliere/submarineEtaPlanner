namespace SubmarineEtaPlanner.Planner;

/// <summary>An FC with a value of its own, so the one in Settings does not apply to it.</summary>
internal sealed record OwnSetting(string FcId, string Tag, string Value);

/// <summary>Who the settings apply to: they are for every FC, except where FC setup says otherwise.</summary>
/// <param name="Following">Ranks of the submarines whose role depends on the target rank in Settings.</param>
/// <param name="Submarines">Every submarine of the visible FCs.</param>
/// <param name="FixedRoles">Submarines that stay leveling, farming or paused at any rank, in FCs that use the target rank in Settings.</param>
internal sealed record SettingsReach(int[] Following, SubmarineState[] Submarines, OwnSetting[] Targets, OwnSetting[] Strategies, OwnSetting[] Delays,
    OwnSetting[] Builds, int FixedRoles)
{
    public static SettingsReach Of(IEnumerable<FcState> fleets, IReadOnlyDictionary<string, FcPreferences> preferences, IReadOnlyList<string> strategies)
    {
        var following = new List<int>();
        var submarines = new List<SubmarineState>();
        List<OwnSetting> targets = [], own = [], delays = [], builds = [];
        var fixedRoles = 0;
        foreach (var fleet in fleets.OrderBy(fleet => fleet.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            var saved = preferences.GetValueOrDefault(fleet.FcIdKey);
            if (saved?.Hidden == true) continue;
            submarines.AddRange(fleet.Submarines);
            void Own(List<OwnSetting> list, string value) => list.Add(new(fleet.FcIdKey, fleet.FreeCompanyTag, value));
            if (saved?.TargetRankOverride is { } rank) Own(targets, rank.ToString());
            if (saved?.StrategyOverride is { } strategy) Own(own, strategies[(int)strategy]);
            if (saved?.FarmingBuildOverride is { } build) Own(builds, build);
            var waits = fleet.Submarines.Select(submarine => saved?.Submarines.GetValueOrDefault(submarine.SubmarineId)?.CollectionDelayMinutes).OfType<int>().Distinct().ToArray();
            if (waits.Length > 0) Own(delays, string.Join(", ", waits.Order().Select(SettingsText.Delay)));
            if (saved?.TargetRankOverride is not null) continue;
            foreach (var submarine in fleet.Submarines)
                if ((saved?.Submarines.GetValueOrDefault(submarine.SubmarineId)?.Assignment ?? SubmarineAssignment.Auto) == SubmarineAssignment.Auto)
                    following.Add(submarine.Rank);
                else fixedRoles++;
        }
        return new([.. following], [.. submarines], [.. targets], [.. own], [.. delays], [.. builds], fixedRoles);
    }

    public int LevelingAt(int target) => Following.Count(rank => rank < target);

    /// <summary>What a new target rank does to submarines that already have a role, before it is saved.</summary>
    public string? Moved(int saved, int target)
    {
        var moved = Following.Count(rank => rank >= Math.Min(saved, target) && rank < Math.Max(saved, target));
        if (moved == 0) return null;
        var (one, them) = (moved == 1, moved == 1 ? "1 submarine" : $"{moved} submarines");
        return target > saved ? $"{them} that farm{(one ? "s" : "")} now would go back to leveling."
            : $"{them} that {(one ? "is" : "are")} still leveling would start farming.";
    }

    /// <summary>Builds that submarines in this rank range already have, the most common first. The profile holds plain parts only.</summary>
    public IEnumerable<(string Code, int Count)> Fitted(int from, int to) => Submarines
        .Where(submarine => submarine.Rank >= from && submarine.Rank <= to && SubmarineParts.IsComplete(submarine.BuildParts))
        .GroupBy(submarine => SubmarineParts.Format(submarine.BuildParts)).Where(group => SubmarineParts.IsProfileCode(group.Key))
        .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).Select(group => (group.Key, group.Count()));

    /// <summary>"MIST and TIDE have their own target rank."</summary>
    public static string Say(IReadOnlyList<OwnSetting> own, string what)
        => $"{PartsText.Names([.. own.Select(item => item.Tag)])} {(own.Count == 1 ? "has its own" : "have their own")} {what}.";
}
