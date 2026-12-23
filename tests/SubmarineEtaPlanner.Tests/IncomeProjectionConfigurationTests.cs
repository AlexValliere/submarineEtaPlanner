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
    public void VersionTwelveIncomeSettingsUpgrade()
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
        Assert.False(config.Migrate());
    }

    [Fact]
    public void RemovedSettingsAreIgnoredAndTheOthersKept()
    {
        var config = JsonSerializer.Deserialize<Configuration>("""
            { "Version": 13, "IncomePeriod": 2, "IncomeSort": 3, "IncomeView": 0, "ShowIncomeChart": false,
              "IncomeProjectionHorizon": 90, "ShowIncomeProjectionChart": true }
            """)!;
        config.Migrate();
        Assert.Equal(IncomeDisplayMode.History, config.IncomeDisplayMode);
        Assert.True(config.AllowPreviousRankIncomeApproximations);
        Assert.Equal(IncomePeriod.Days90, config.IncomePeriod);
        Assert.Equal(IncomeSort.FcName, config.IncomeSort);
        var saved = JsonSerializer.Serialize(config);
        foreach (var removed in new[] { "IncomeView", "ShowIncomeChart", "IncomeProjectionHorizon", "ShowIncomeProjectionChart" })
            Assert.DoesNotContain(removed, saved);
    }

    [Fact]
    public void InvalidValuesNormalizeAndSavedProjectionPreferencesRoundTrip()
    {
        var config = new Configuration { IncomeDisplayMode = (IncomeDisplayMode)99 };
        Assert.True(config.Migrate());
        Assert.Equal(IncomeDisplayMode.History, config.IncomeDisplayMode);
        config.IncomeDisplayMode = IncomeDisplayMode.Projection;
        config.AllowPreviousRankIncomeApproximations = false;
        var restored = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(config))!;
        restored.Migrate(); // Deserialization restores the default dictionary comparer; migration normalizes it.
        Assert.False(restored.Migrate());
        Assert.Equal(IncomeDisplayMode.Projection, restored.IncomeDisplayMode);
        Assert.False(restored.AllowPreviousRankIncomeApproximations);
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
