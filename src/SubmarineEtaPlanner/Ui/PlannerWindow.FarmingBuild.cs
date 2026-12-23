using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

/// <summary>The build one FC farms with. Four choices instead of a code to type, the same in FC setup and on the Parts page.</summary>
public sealed partial class PlannerWindow
{
    private string? farmingBuildFcId;
    private (EtaSettings? Settings, IReadOnlyList<BuildStep> Steps) farmingSteps = (null, []);

    private int FarmingRank(FcPreferences preferences)
        => EffectiveEtaSettingsResolver.ResolveTargetRank(this.configuration.Settings, preferences.TargetRankOverride, this.catalog.MaximumRank);

    /// <summary>
    /// The changes of the build profile for an FC's farmers. None when the profile is only about leveling, so they keep
    /// the parts they have. They also keep them until a first change that starts after the target rank.
    /// </summary>
    private IReadOnlyList<BuildStep> ProfileBuilds(FcPreferences preferences)
    {
        var settings = this.configuration.Settings;
        if (!ReferenceEquals(this.farmingSteps.Settings, settings))
            this.farmingSteps = (settings, BuildSteps.ForFarmers(settings.BuildProfile, this.catalog.MaximumRank));
        return BuildSteps.From(this.farmingSteps.Steps, FarmingRank(preferences));
    }

    private string FarmingBuildLabel(string key)
    {
        var preferences = this.configuration.GetFcPreferences(key);
        return preferences.FarmingBuildOverride ?? BuildSteps.FarmingLabel(ProfileBuilds(preferences), FarmingRank(preferences));
    }

    /// <returns>The line below it.</returns>
    private float DrawFarmingBuildPicker(string key, float left, float top, float right)
    {
        var s = Kit.S;
        var preferences = this.configuration.GetFcPreferences(key);
        var rank = FarmingRank(preferences);
        var steps = ProfileBuilds(preferences);
        var profile = steps.Count > 0 && steps[0].From <= rank ? steps[0].Code : null;
        var later = BuildSteps.Changes(profile is null ? steps : steps.Skip(1));
        var fitted = (this.snapshot?.FreeCompanies.FirstOrDefault(fc => fc.FcIdKey == key)?.Submarines ?? [])
            .Where(sub => SubmarineParts.IsComplete(sub.BuildParts)).GroupBy(sub => sub.BuildParts).ToArray();
        var own = SubmarineParts.TryParseFarmingBuild(preferences.FarmingBuildOverride, out var parts);
        // Without a build to farm with, the parts most of its submarines have are the place to start from.
        if (!own) parts = profile is null && fitted.Length > 0 ? fitted.MaxBy(group => (group.Count(), group.Max(sub => sub.Rank)))!.Key
            : SubmarineParts.FromCode((profile ?? BuildResolver.ProfileCode(rank, this.configuration.Settings.BuildProfile)).PadRight(4, 'S'));
        var change = $"Submarines you set to Farming change now, the others at rank {rank}.";
        var y = Kit.Wrapped(left, top, right - left, own ? profile is null ? $"Farms with its own build. {change}" : $"Farms with its own build instead of {profile} from your build profile. {change}"
            : steps.Count == 0 ? "Farmers keep the parts they have. Choose a build here if this FC should farm with another one."
            : profile is null ? $"Farmers keep the parts they have until rank {steps[0].From}, then {(steps.Count == 1 ? $"change to {steps[0].Code} from your build profile" : $"follow your build profile: {later}")}. Choose a build here to use that one instead."
            : $"Farms with {(later.Length > 0 ? $"your build profile: {profile}, {later}" : $"{profile} from your build profile")}. Choose other parts to give this FC its own build.", PlannerTheme.Muted) + 8f * s;

        var slots = SubmarineParts.Slots(parts);
        if (DrawPartChoices($"build-{key}", slots, plainOnly: false, own, left, right, ref y) is { } picked)
        {
            slots[picked.Place] = picked.Part;
            SaveFarmingBuild(preferences, new((ushort)slots[0], (ushort)slots[1], (ushort)slots[2], (ushort)slots[3]));
        }

        // What is fitted already is the most likely wish, so it is one click away.
        var current = CurrentBuildCodeFormatter.Format(SubmarineParts.Format(parts));
        var links = new List<(string Id, string Label, SubmarineBuildParts? Parts)>();
        if (own) links.Add(("profile", steps.Count == 0 ? "Keep what is fitted" : later.Length > 0 ? "Follow the build profile" : $"Use {profile} from the build profile", null));
        foreach (var group in fitted.Take(4))
        {
            var code = CurrentBuildCodeFormatter.Format(SubmarineParts.Format(group.Key));
            if (code != current || !own && profile is null) links.Add((code, $"Use {code} like {group.First().Name}", group.Key));
        }
        var x = left;
        foreach (var (id, label, build) in links)
        {
            if (x > left && x + Kit.W(label) > right)
            {
                x = left;
                y += Kit.Line + 7f * s;
            }
            ImGui.SetCursorScreenPos(new Vector2(x, y));
            if (Kit.Link($"build-{key}-{id}", label)) SaveFarmingBuild(preferences, build);
            x += Kit.W(label) + 18f * s;
        }
        if (links.Count > 0) y += Kit.Line + 6f * s;
        ImGui.SetCursorScreenPos(new Vector2(left, y));
        ImGui.Dummy(new Vector2(1, 0));
        return y;
    }

    /// <summary>Four places with a tile for every hull type, and the names of what is chosen under them.</summary>
    /// <param name="slots">The chosen parts. 0 leaves a place without one.</param>
    /// <param name="strong">Whether this is the user's own choice, or only what applies without one.</param>
    /// <returns>The place that was clicked and the part to put there.</returns>
    private static (int Place, int Part)? DrawPartChoices(string id, IReadOnlyList<int> slots, bool plainOnly, bool strong, float left, float right, ref float y)
    {
        var s = Kit.S;
        string[] places = ["Hull", "Stern", "Bow", "Bridge"];
        var tile = new Vector2(23f, 23f) * s;
        var choices = SubmarineParts.TypeCount + (plainOnly ? 0 : 1);
        var group = choices * (tile.X + 2f * s) + (plainOnly ? 0 : 6f * s);
        var between = Math.Min(16f * s, (right - left - 4 * group) / 3);
        var perRow = between >= 8f * s ? 4 : 2;
        if (perRow == 2) between = 16f * s;
        var x = left;
        (int, int)? picked = null;
        for (var place = 0; place < 4; place++)
        {
            if (place > 0 && place % perRow == 0)
            {
                x = left;
                y += Kit.Line + tile.Y + 13f * s;
            }
            var (type, modified) = slots[place] == 0 ? (-1, false) : SubmarineParts.TypeOf(slots[place]);
            Kit.Text(x, y, places[place], Kit.Faint);
            var row = y + Kit.Line + 4f * s;
            for (var choice = 0; choice < choices; choice++)
            {
                // The last tile switches between the plain and the modified part.
                var plus = choice == SubmarineParts.TypeCount;
                var part = SubmarineParts.Slots(SubmarineParts.Set(plus ? Math.Max(0, type) : choice, plus ? !modified : modified))[place];
                var min = new Vector2(x + choice * (tile.X + 2f * s) + (plus ? 6f * s : 0), row);
                var active = plus ? modified : choice == type;
                if (Kit.Hit($"##{id}-{place}-{choice}", min, tile)) picked = (place, part);
                var hovered = ImGui.IsItemHovered();
                Kit.Fill(min, min + tile, active || hovered ? PlannerTheme.Hover : PlannerTheme.Sidebar, 4);
                if (active) Kit.Outline(min, min + tile, strong ? PlannerTheme.Text : PlannerTheme.Muted, 4);
                Kit.TextCenter(min.X + tile.X / 2, MathF.Round(min.Y + (tile.Y - Kit.Line) / 2), plus ? "+" : SubmarineParts.Letter(choice, false), active || hovered ? PlannerTheme.Text : PlannerTheme.Muted);
                Kit.Focus(min, min + tile, 4);
                PlannerUi.Tooltip(plus && modified ? $"Modified. Choose it for the plain part: {SubmarineParts.Name(part)}" : SubmarineParts.Name(part));
            }
            x += group + between;
        }
        y += Kit.Line + tile.Y + 10f * s;
        y = Kit.Wrapped(left, y, right - left, string.Join(", ", slots.Select(part => part == 0 ? "no part" : SubmarineParts.Name(part))), PlannerTheme.Text) + 5f * s;
        return picked;
    }

    private void SaveFarmingBuild(FcPreferences preferences, SubmarineBuildParts? parts)
    {
        preferences.FarmingBuildOverride = parts is null ? null : CurrentBuildCodeFormatter.Format(SubmarineParts.Format(parts));
        SaveWatchlist();
    }
}
