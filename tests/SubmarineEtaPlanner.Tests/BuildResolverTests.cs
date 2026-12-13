using SubmarineEtaPlanner.Planner;
using SubmarineEtaPlanner.SubmarineTrackerCompat;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class BuildResolverTests
{
    [Theory]
    [InlineData(EtaModel.PracticalLeveling, 15, "SSUS")]
    [InlineData(EtaModel.ExactRouteSearch, 15, "SSSS")]
    [InlineData(EtaModel.ExactRouteSearch, 25, "SSUW")]
    public void OnlyExactSearchUsesCustomBuildsAndGapsFallBackToDefaults(EtaModel model, int rank, string expected)
    {
        var resolver = new BuildResolver(new CompatSubmarineCatalog());
        var settings = EtaSettings.CreateDefault() with { EtaModel = model, BuildProfile = [new(15, 24, "SSSS")] };

        Assert.Equal(expected, resolver.GetBuildCodeForRank(rank, settings));
    }

    [Theory]
    [InlineData(1, "SSSS")]
    [InlineData(14, "SSSS")]
    [InlineData(15, "SSUS")]
    [InlineData(24, "SSUS")]
    [InlineData(25, "SSUW")]
    [InlineData(149, "SSUW")]
    [InlineData(999, "SSUW")]
    public void ReturnsDefaultBuildForRankBoundaries(int rank, string expected)
    {
        var resolver = new BuildResolver(new CompatSubmarineCatalog());
        var settings = EtaSettings.CreateDefault();

        Assert.Equal(expected, resolver.GetBuildCodeForRank(rank, settings));
    }
}
