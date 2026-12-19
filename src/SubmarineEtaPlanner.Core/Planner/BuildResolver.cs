namespace SubmarineEtaPlanner.Planner;

public sealed class BuildResolver(ISubmarineCatalog catalog)
{
    private static readonly IReadOnlyList<BuildProfileStep> DefaultProfile = EtaSettings.CreateDefault().BuildProfile;

    public string GetBuildCodeForRank(int rank, EtaSettings settings)
        => ProfileCode(rank, settings.EtaModel == EtaModel.PracticalLeveling ? DefaultProfile : settings.BuildProfile);

    internal static string ProfileCode(int rank, IReadOnlyList<BuildProfileStep> profile)
    {
        var step = profile
            .Where(s => s.Contains(rank))
            .MinBy(s => s.MinRank);

        return step?.BuildCode ?? DefaultProfile.First(s => s.Contains(Math.Clamp(rank, 1, 999))).BuildCode;
    }

    public SubmarineBuild ResolveBuildForRank(int rank, EtaSettings settings)
    {
        var code = GetBuildCodeForRank(rank, settings);
        return catalog.ResolveBuild(code, rank);
    }
}
