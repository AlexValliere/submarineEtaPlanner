namespace SubmarineEtaPlanner.Planner;

/// <summary>One thing to do before an FC shows up in the planner.</summary>
internal readonly record struct TrackingStep(string Text, bool Done);

/// <summary>How an FC gets into the planner. SubmarineTracker only records submarines while someone looks at them in the workshop.</summary>
internal static class TrackingHelp
{
    private const int NamesShown = 3;

    /// <param name="playing">The FC being played right now, when SubmarineTracker does not know it yet.</param>
    public static TrackingStep[] Steps(bool trackerInstalled, bool trackerOn, string? playing) =>
    [
        new(trackerOn ? "Submarine Tracker is on" : trackerInstalled ? "Turn on Submarine Tracker" : "Install Submarine Tracker", trackerOn),
        new(playing is null ? "Log in on a character of the FC" : $"You are playing in {playing}", playing is not null),
        new("In the FC's workshop, open Submersible Management at the Voyage Control Panel", false),
    ];

    /// <summary>Whether there is a list to compare with. A first read that failed has no FCs, but says nothing about SubmarineTracker.</summary>
    public static bool WasRead(EtaPlannerSnapshot? snapshot)
        => snapshot is not null && (snapshot.Status != CalculationStatus.Failed || snapshot.FreeCompanies.Count > 0);

    /// <summary>Whether SubmarineTracker had submarines at any time. Then someone needs it back on, not the first steps.</summary>
    public static bool HadSubmarines(PartWatchlist list) => list.Companies.Any(company => company.FromTracker && company.LastTrackedCount > 0);

    /// <summary>FCs with one of the player's characters in them, and that SubmarineTracker has no submarines of.</summary>
    /// <param name="known">Every FC the planner knows. It keeps those that were left or deleted in SubmarineTracker.</param>
    /// <param name="joined">The FCs that recorded characters are in now.</param>
    public static PartCompany[] Untracked(IEnumerable<PartCompany> known, IReadOnlyList<PartCompany> joined, IReadOnlyList<FcState> tracked)
        => known.Where(company => company.GameFreeCompanyId is > 0 and var id && joined.Any(item => item.GameFreeCompanyId == id) &&
            !tracked.Any(fc => fc.GameFreeCompanyId == id || string.Equals(fc.FcIdKey, company.FcIdKey, StringComparison.OrdinalIgnoreCase))).ToArray();

    /// <returns>Null when there is none to name.</returns>
    public static string? UntrackedNote(IReadOnlyList<PartCompany> companies)
    {
        if (companies.Count == 0) return null;
        var names = companies.Take(NamesShown).Select(company => company.DisplayName).ToList();
        if (companies.Count > NamesShown) names.Add($"{companies.Count - NamesShown} more");
        var list = names.Count == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
        return $"Submarine Tracker has no submarines yet for {list}, where you have {(companies.Count == 1 ? "a character" : "characters")}.";
    }
}
