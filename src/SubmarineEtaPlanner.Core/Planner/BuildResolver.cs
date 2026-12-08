namespace SubmarineEtaPlanner.Planner;

public sealed class BuildResolver(ISubmarineCatalog catalog)
{
    public string GetBuildCodeForRank(int rank, EtaSettings settings)
    {
        var profile = settings.EtaModel == EtaModel.PracticalLeveling
            ? EtaSettings.CreateDefault().BuildProfile
            : settings.BuildProfile;

        var step = profile
            .OrderBy(s => s.MinRank)
            .FirstOrDefault(s => s.Contains(rank));

        return step?.BuildCode ?? EtaSettings.CreateDefault().BuildProfile.First(s => s.Contains(Math.Clamp(rank, 1, 999))).BuildCode;
    }

    public SubmarineBuild ResolveBuildForRank(int rank, EtaSettings settings)
    {
        var code = GetBuildCodeForRank(rank, settings);
        return catalog.ResolveBuild(code, rank);
    }
}
