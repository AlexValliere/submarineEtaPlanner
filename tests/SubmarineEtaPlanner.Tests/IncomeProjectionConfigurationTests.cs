using System.Text.Json;
using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class IncomeProjectionConfigurationTests
{
    [Theory]
    [InlineData(IncomeDisplayMode.History, 0)]
    [InlineData(IncomeDisplayMode.Projection, 1)]
    [InlineData(IncomeDisplayMode.Balances, 2)]
    public void IncomeModesPreserveSavedValuesAndRoundTrip(IncomeDisplayMode mode, int storedValue)
    {
        var config = new Configuration { IncomeDisplayMode = mode };
        config.Migrate();
        var json = JsonSerializer.Serialize(config);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(storedValue, document.RootElement.GetProperty(nameof(Configuration.IncomeDisplayMode)).GetInt32());

        var restored = JsonSerializer.Deserialize<Configuration>(json)!;
        restored.Migrate();
        Assert.Equal(mode, restored.IncomeDisplayMode);
    }

    [Fact]
    public void VersionTwelveIncomeSettingsUpgradeWithIndependentChartDefaults()
    {
        var config = JsonSerializer.Deserialize<Configuration>("""
            {
              "Version": 12,
              "Settings": { "TargetRank": 90 },
              "IncomePeriod": 3,
              "IncomeSort": 4,
              "IncomeView": 1
            }
            """)!;

        Assert.True(config.Migrate());
        Assert.Equal(EtaSettingsMigration.CurrentVersion, config.Version);
        Assert.Equal(IncomePeriod.Lifetime, config.IncomePeriod);
        Assert.Equal(IncomeSort.RecordedAverageGilPerDay, config.IncomeSort);
        Assert.Equal(IncomeView.Leveling, config.IncomeView);
        Assert.True(config.ShowIncomeChart);
        Assert.False(config.ShowIncomeProjectionChart);
        Assert.False(config.Migrate());
    }

    [Fact]
    public void ExistingConfigurationDefaultsToHistoryAndPreservesHistoryPreferences()
    {
        var config = JsonSerializer.Deserialize<Configuration>("""
            { "Version": 13, "IncomePeriod": 2, "IncomeSort": 3, "IncomeView": 0, "ShowIncomeChart": false }
            """)!;
        config.Migrate();
        Assert.Equal(IncomeDisplayMode.History, config.IncomeDisplayMode);
        Assert.Equal(IncomeProjectionHorizon.Days365, config.IncomeProjectionHorizon);
        Assert.False(config.ShowIncomeProjectionChart);
        Assert.True(config.AllowPreviousRankIncomeApproximations);
        Assert.Equal(IncomePeriod.Days90, config.IncomePeriod);
        Assert.Equal(IncomeSort.FcName, config.IncomeSort);
        Assert.Equal(IncomeView.AllFleets, config.IncomeView);
        Assert.False(config.ShowIncomeChart);
    }

    [Fact]
    public void InvalidValuesNormalizeAndSavedProjectionPreferencesRoundTrip()
    {
        var config = new Configuration { IncomeDisplayMode = (IncomeDisplayMode)99, IncomeProjectionHorizon = (IncomeProjectionHorizon)12 };
        Assert.True(config.Migrate());
        Assert.Equal(IncomeDisplayMode.History, config.IncomeDisplayMode);
        Assert.Equal(IncomeProjectionHorizon.Days365, config.IncomeProjectionHorizon);
        config.IncomeDisplayMode = IncomeDisplayMode.Projection;
        config.IncomeProjectionHorizon = IncomeProjectionHorizon.Days90;
        config.ShowIncomeProjectionChart = true;
        config.AllowPreviousRankIncomeApproximations = false;
        var restored = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(config))!;
        restored.Migrate(); // Deserialization restores the default dictionary comparer; migration normalizes it.
        Assert.False(restored.Migrate());
        Assert.Equal(IncomeDisplayMode.Projection, restored.IncomeDisplayMode);
        Assert.Equal(IncomeProjectionHorizon.Days90, restored.IncomeProjectionHorizon);
        Assert.True(restored.ShowIncomeProjectionChart);
        Assert.False(restored.AllowPreviousRankIncomeApproximations);
        Assert.True(restored.ShowIncomeChart);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ChartPreferencesRoundTripIndependently(bool history, bool projection)
    {
        var saved = new Configuration { ShowIncomeChart = history, ShowIncomeProjectionChart = projection };
        var restored = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(saved))!;
        restored.Migrate();
        Assert.Equal(history, restored.ShowIncomeChart);
        Assert.Equal(projection, restored.ShowIncomeProjectionChart);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ApproximationPreferenceRoundTripsIndependentlyOfSettings(bool enabled)
    {
        var config = new Configuration { AllowPreviousRankIncomeApproximations = enabled };
        config.Migrate();
        config.Settings.CollectionDelayMinutes = 240;
        var restored = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(config))!;
        restored.Migrate();
        Assert.Equal(enabled, restored.AllowPreviousRankIncomeApproximations);
        Assert.Equal(240, restored.Settings.CollectionDelayMinutes);
        Assert.Equal(IncomeDisplayMode.History, restored.IncomeDisplayMode);
    }

}
