namespace SubmarineEtaPlanner.Planner;

/// <summary>A build and the rank a submarine changes to it.</summary>
internal sealed record BuildStep(int From, string Code);

/// <summary>
/// The saved profile holds ranges that can overlap or leave gaps. The page edits it as a list of changes instead, where
/// neither can happen. Reading gives the build that is really used at each rank, so nothing moves by opening the page.
/// </summary>
internal static class BuildSteps
{
    private const int LastRank = 999;

    public static List<BuildStep> Read(IReadOnlyList<BuildProfileStep> profile)
    {
        var steps = new List<BuildStep>();
        for (var rank = 1; rank <= LastRank; rank++)
        {
            var code = Normalize(BuildResolver.ProfileCode(rank, profile));
            if (steps.Count == 0 || steps[^1].Code != code) steps.Add(new(rank, code));
        }
        return steps;
    }

    /// <summary>Neighbours with the same build become one range.</summary>
    public static List<BuildProfileStep> Write(IReadOnlyList<BuildStep> steps)
    {
        var kept = steps.Where((step, index) => index == 0 || steps[index - 1].Code != step.Code).ToArray();
        return kept.Select((step, index) => new BuildProfileStep(index == 0 ? 1 : step.From,
            index + 1 < kept.Length ? kept[index + 1].From - 1 : LastRank, step.Code)).ToList();
    }

    /// <summary>
    /// The changes farmers can take part in, which are the ones that start at their target rank or later. The default profile
    /// has none, because nobody chose it for farming. This reads every rank, so keep the result while drawing.
    /// </summary>
    public static IReadOnlyList<BuildStep> ForFarmers(IReadOnlyList<BuildProfileStep> profile, int maximumRank)
        => IsDefault(profile) ? [] : Read(profile).TakeWhile(step => step.From <= maximumRank).ToArray();

    /// <summary>The changes from one target rank on. Called while drawing, so it only copies when there is something to leave out.</summary>
    public static IReadOnlyList<BuildStep> From(IReadOnlyList<BuildStep> steps, int targetRank)
        => steps.Count == 0 || steps[0].From >= targetRank ? steps : steps.Where(step => step.From >= targetRank).ToArray();

    /// <summary>"As fitted", "WSCC" or "As fitted, WSCC from 100". A long list of changes is only counted.</summary>
    public static string FarmingLabel(IReadOnlyList<BuildStep> steps, int targetRank)
    {
        var now = steps.Count > 0 && steps[0].From <= targetRank;
        var later = now ? [.. steps.Skip(1)] : steps;
        return (now ? steps[0].Code : "As fitted") + (later.Count == 0 ? "" : ", ") +
            (later.Count > 2 || now && later.Count > 1 ? $"{later.Count} changes from {later[0].From}" : Changes(later));
    }

    /// <summary>"SSUC from 95, WSCC from 105"</summary>
    public static string Changes(IEnumerable<BuildStep> steps) => string.Join(", ", steps.Select(step => $"{step.Code} from {step.From}"));

    public static bool IsDefault(IReadOnlyList<BuildProfileStep> profile) => Same(profile, EtaSettings.CreateDefault().BuildProfile);

    public static bool Same(IReadOnlyList<BuildProfileStep> left, IReadOnlyList<BuildProfileStep> right) => Read(left).SequenceEqual(Read(right));

    /// <summary>The ranks a change can move to without passing its neighbours. The first build always starts at rank 1.</summary>
    public static (int Low, int High) Room(IReadOnlyList<BuildStep> steps, int index, int maximumRank) => index == 0 ? (1, 1)
        : (steps[index - 1].From + 1, Math.Max(steps[index - 1].From + 1, index + 1 < steps.Count ? Math.Min(steps[index + 1].From - 1, maximumRank) : maximumRank));

    public static void Move(List<BuildStep> steps, int index, int from, int maximumRank)
    {
        var (low, high) = Room(steps, index, maximumRank);
        steps[index] = steps[index] with { From = Math.Clamp(from, low, high) };
    }

    public static void Remove(List<BuildStep> steps, int index)
    {
        steps.RemoveAt(index);
        // Whatever comes first covers the lowest ranks.
        if (index == 0 && steps.Count > 0) steps[0] = steps[0] with { From = 1 };
    }

    /// <summary>
    /// Adds a change that still has the build before it, ready to be edited. The target rank is where most people want one,
    /// because farming starts there. If it is taken, the middle of the widest range is.
    /// </summary>
    /// <returns>Where the new change is, or null when every rank has one.</returns>
    public static int? Add(List<BuildStep> steps, int targetRank, int maximumRank)
    {
        var from = targetRank;
        if (from <= 1 || from > maximumRank || steps.Any(step => step.From == from))
        {
            var widest = Enumerable.Range(0, steps.Count).Where(at => steps[at].From <= maximumRank)
                .MaxBy(at => End(steps, at, maximumRank) - steps[at].From);
            var end = End(steps, widest, maximumRank);
            if (end <= steps[widest].From) return null;
            from = (steps[widest].From + end + 1) / 2;
        }
        var index = steps.FindLastIndex(step => step.From < from) + 1;
        steps.Insert(index, new(from, steps[index - 1].Code));
        return index;
    }

    /// <summary>The last rank with this build.</summary>
    public static int End(IReadOnlyList<BuildStep> steps, int index, int maximumRank)
        => index + 1 < steps.Count ? Math.Min(steps[index + 1].From - 1, maximumRank) : maximumRank;

    /// <summary>"SSSS, SSUS from 15, SSUW from 25"</summary>
    public static string Describe(IReadOnlyList<BuildStep> steps)
        => string.Join(", ", steps.Select((step, index) => index == 0 ? step.Code : $"{step.Code} from {step.From}"));

    /// <summary>The four parts of a build. A letter that names no part is 0, so it can be shown as missing.</summary>
    public static int[] Slots(string code)
    {
        var slots = SubmarineParts.Slots(SubmarineParts.FromCode(code.PadRight(4, '?')));
        for (var place = 0; place < slots.Length; place++)
            if (place >= code.Length || !SubmarineParts.IsProfileCode(new string(code[place], 4))) slots[place] = 0;
        return slots;
    }

    /// <summary>The code with one part changed. Places that named no part become Shark, which is what forecasts use for them.</summary>
    public static string With(string code, int place, int type)
    {
        var letters = SubmarineParts.Format(SubmarineParts.FromCode(code.PadRight(4, '?'))).ToCharArray();
        letters[place] = SubmarineParts.Letter(type, false)[0];
        return new(letters);
    }

    // Kept as it was saved, so a code the Parts page rejects is shown as one that needs fixing.
    private static string Normalize(string? code) => string.IsNullOrWhiteSpace(code) ? "?" : code.Trim().ToUpperInvariant();
}
