using System.Text.Json;
using SubmarineEtaPlanner.Planner;
using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class OperationsConfigurationTests
{
    [Fact]
    public void SettingsFromBeforeTheFleetPageStillLoadAndKeepTheViewAndWindow()
    {
        // Written by 1.2.21: a sort order, a time mode and compact rows no longer exist.
        var config = JsonSerializer.Deserialize<Configuration>("""
            {
              "OperationsView": 3, "OperationsSort": 2, "OperationsTimeMode": 1, "OperationsReturnWindowHours": 24,
              "Settings": { "CompactOperationsRows": true, "CollectionDelayMinutes": 45 }
            }
            """)!;

        config.Migrate();

        Assert.Equal(OperationsView.Farming, config.OperationsView);
        Assert.Equal(24, config.OperationsReturnWindowHours);
        Assert.Equal(45, config.Settings.CollectionDelayMinutes);
        Assert.False(config.Migrate());

        var saved = JsonSerializer.Serialize(config);
        Assert.DoesNotContain("OperationsSort", saved);
        Assert.DoesNotContain("OperationsTimeMode", saved);
        Assert.DoesNotContain("CompactOperationsRows", saved);
        var restored = JsonSerializer.Deserialize<Configuration>(saved)!;
        restored.Migrate();
        Assert.Equal((OperationsView.Farming, 24), (restored.OperationsView, restored.OperationsReturnWindowHours));
    }

    [Fact]
    public void ViewAndWindowDoNotAffectForecasts()
    {
        var config = new Configuration();
        config.Migrate();
        var fingerprint = CalculationSettingsFingerprint.Create(config.Settings);
        config.OperationsView = OperationsView.Leveling;
        config.OperationsReturnWindowHours = 8;
        config.Migrate();
        Assert.Equal(fingerprint, CalculationSettingsFingerprint.Create(config.Settings));
    }
}
