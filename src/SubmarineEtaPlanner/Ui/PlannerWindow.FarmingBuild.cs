using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private string? farmingBuildFcId;
    private string farmingBuildDraft = string.Empty;

    private void DrawFarmingBuildButton(string key)
    {
        var saved = this.configuration.GetFcPreferences(key).FarmingBuildOverride;
        if (ImGui.SmallButton($"Farming build · {saved ?? "Profile"}###farm-build"))
        {
            this.farmingBuildFcId = this.farmingBuildFcId == key ? null : key;
            this.farmingBuildDraft = saved ?? string.Empty;
            this.removingCompanyKey = null;
            this.linkingCompany = null;
        }
        PlannerUi.Tooltip("Change the build used for this FC’s farming parts in Inventory.");
    }

    private void DrawFarmingBuildEditor(string key)
    {
        if (this.farmingBuildFcId != key) return;
        var preferences = this.configuration.GetFcPreferences(key);
        var settings = this.configuration.Settings;
        var rank = EffectiveEtaSettingsResolver.ResolveTargetRank(settings, preferences.TargetRankOverride, this.catalog.MaximumRank);
        var profile = BuildResolver.ProfileCode(rank, settings.BuildProfile);
        PlannerUi.WrappedText($"Saved target R{rank} · Profile {profile}. Automatic and planned submarines switch at the target. Assigned farmers switch now. Leveling keeps the profile.", PlannerUi.Muted);
        var fleet = this.snapshot?.FreeCompanies.FirstOrDefault(fc => fc.FcIdKey == key);
        if (fleet is not null && fleet.Submarines.Any(sub => SubmarineParts.IsComplete(sub.BuildParts)))
        {
            ImGui.SetNextItemWidth(Math.Min(280 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
            if (ImGui.BeginCombo("##fitted-build", "Use a fitted build…"))
            {
                foreach (var sub in fleet.Submarines.Where(sub => SubmarineParts.IsComplete(sub.BuildParts)))
                {
                    var fitted = CurrentBuildCodeFormatter.Format(SubmarineParts.Format(sub.BuildParts));
                    if (ImGui.Selectable($"{sub.Name} · {fitted}##{sub.SubmarineId}"))
                        this.farmingBuildDraft = fitted;
                }
                ImGui.EndCombo();
            }
        }
        ImGui.SetNextItemWidth(Math.Min(160 * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        ImGui.InputTextWithHint("##farming-build", "Build code", ref this.farmingBuildDraft, 24);
        PlannerUi.SameLineIfFits("Hull · Stern · Bow · Bridge");
        PlannerUi.WrappedText("Hull · Stern · Bow · Bridge", PlannerUi.Muted);
        var valid = SubmarineParts.TryParseFarmingBuild(this.farmingBuildDraft, out var parts);
        if (valid)
            PlannerUi.WrappedText(string.Join(" · ", SubmarineParts.Slots(parts).Select(SubmarineParts.Name)), PlannerUi.Teal);
        else
            PlannerUi.WrappedText("Use four letters from S, U, W, C and Y. Add + after a modified part or ++ for all four.",
                this.farmingBuildDraft.Length == 0 ? PlannerUi.Muted : PlannerUi.Amber);

        ImGui.BeginDisabled(!valid);
        if (PlannerUi.PrimaryButton("Apply build"))
            SaveFarmingBuild(preferences, CurrentBuildCodeFormatter.Format(SubmarineParts.Format(parts)));
        ImGui.EndDisabled();
        if (preferences.FarmingBuildOverride is not null)
        {
            PlannerUi.SameLineIfFits("Use profile");
            if (ImGui.Button("Use profile")) SaveFarmingBuild(preferences, null);
        }
        PlannerUi.SameLineIfFits("Cancel");
        if (ImGui.Button("Cancel##farm-build")) this.farmingBuildFcId = null;
        PlannerUi.WrappedText("Apply build and Use profile save immediately for Inventory only.", PlannerUi.Muted);
        ImGui.Spacing();
    }

    private void SaveFarmingBuild(FcPreferences preferences, string? code)
    {
        preferences.FarmingBuildOverride = code;
        this.farmingBuildFcId = null;
        SaveWatchlist();
    }
}
