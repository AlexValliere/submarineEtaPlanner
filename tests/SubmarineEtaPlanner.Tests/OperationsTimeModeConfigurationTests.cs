using System.Text.Json;
using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class OperationsTimeModeConfigurationTests
{
    [Fact]
    public void NewAndExistingConfigurationsDefaultToTimeLeftWithoutResettingOperations()
    {
        Assert.Equal(OperationsTimeMode.TimeLeft, new Configuration().OperationsTimeMode);
        var config = JsonSerializer.Deserialize<Configuration>("""
            { "OperationsView": 3, "OperationsSort": 2, "OperationsReturnWindowHours": 8 }
            """)!;

        config.Migrate();

        Assert.Equal(OperationsTimeMode.TimeLeft, config.OperationsTimeMode);
        Assert.False(config.Settings.CompactOperationsRows);
        Assert.Equal(OperationsView.Farming, config.OperationsView);
        Assert.Equal(OperationsSort.FcName, config.OperationsSort);
        Assert.Equal(8, config.OperationsReturnWindowHours);
    }

    [Theory]
    [InlineData(OperationsTimeMode.TimeLeft, 0)]
    [InlineData(OperationsTimeMode.LocalReturn, 1)]
    public void TimeModeRoundTripsIndependentlyOfForecastSettings(OperationsTimeMode mode, int storedValue)
    {
        var config = new Configuration();
        config.Migrate();
        config.Settings.CollectionDelayMinutes = 240;
        var fingerprint = CalculationSettingsFingerprint.Create(config.Settings);
        config.OperationsTimeMode = mode;

        var json = JsonSerializer.Serialize(config);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(storedValue, document.RootElement.GetProperty(nameof(Configuration.OperationsTimeMode)).GetInt32());
        var restored = JsonSerializer.Deserialize<Configuration>(json)!;
        restored.Migrate();

        Assert.Equal(mode, restored.OperationsTimeMode);
        Assert.Equal(fingerprint, CalculationSettingsFingerprint.Create(restored.Settings));
        Assert.False(restored.Migrate());
    }

    [Theory]
    [InlineData(OperationsTimeMode.TimeLeft)]
    [InlineData(OperationsTimeMode.LocalReturn)]
    public void CompactRowsCanBeEnabledAndDisabledWithoutChangingTheTimeModeOrForecast(OperationsTimeMode mode)
    {
        var config = new Configuration { OperationsTimeMode = mode, OperationsReturnWindowHours = 24 };
        config.Migrate();
        var fingerprint = CalculationSettingsFingerprint.Create(config.Settings);

        foreach (var compact in new[] { true, false })
        {
            config.Settings.CompactOperationsRows = compact;
            config = JsonSerializer.Deserialize<Configuration>(JsonSerializer.Serialize(config))!;
            config.Migrate();
            Assert.Equal(compact, config.Settings.CompactOperationsRows);
            Assert.Equal(mode, config.OperationsTimeMode);
            Assert.Equal(24, config.OperationsReturnWindowHours);
            Assert.Equal(fingerprint, CalculationSettingsFingerprint.Create(config.Settings));

            var draft = config.Settings.DeepClone();
            Assert.Equal(compact, draft.CompactOperationsRows);
            draft.CompactOperationsRows = !compact;
            Assert.Equal(compact, config.Settings.CompactOperationsRows);
        }
    }

    [Fact]
    public void InvalidTimeModeIsRepairedOnce()
    {
        var config = new Configuration();
        config.Migrate();
        config.OperationsTimeMode = (OperationsTimeMode)99;

        Assert.True(config.Migrate());
        Assert.Equal(OperationsTimeMode.TimeLeft, config.OperationsTimeMode);
        Assert.False(config.Migrate());
    }
}
