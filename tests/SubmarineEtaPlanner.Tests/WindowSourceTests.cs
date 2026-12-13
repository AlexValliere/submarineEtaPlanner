using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class WindowSourceTests
{
    private static readonly string Ui = Path.Combine(RepositoryFiles.Root, "src", "SubmarineEtaPlanner", "Ui");

    // ImGui resolves the popup ID against the current stack. Its trigger is inside a different card.
    [Fact]
    public void FuelRemovalPopupOpensAndRendersInTheSameScopeAfterTheStockCard()
    {
        var page = File.ReadAllText(Path.Combine(Ui, "PlannerWindow.FcSetup.cs"));
        var stock = page.IndexOf("DrawCeruleumStockCard(selected)", StringComparison.Ordinal);
        var draw = page.IndexOf("fuelRemovalPopup.DrawModal()", StringComparison.Ordinal);
        Assert.True(stock >= 0 && draw > stock);
        var popup = File.ReadAllText(Path.Combine(Ui, "FuelRemovalPopup.cs"));
        var open = popup.IndexOf("ImGui.OpenPopup(ForgetFuelPopupId)", StringComparison.Ordinal);
        var begin = popup.IndexOf("ImGui.BeginPopupModal(ForgetFuelPopupId,", StringComparison.Ordinal);
        Assert.True(open >= 0 && begin > open);
        Assert.DoesNotContain("PushID", popup[open..begin]);
        Assert.DoesNotContain("PopID", popup[open..begin]);
    }

    [Fact]
    public void IncomeUiUsesPlainMetricNames()
    {
        var incomePage = File.ReadAllText(Path.Combine(Ui, "PlannerWindow.Income.cs"));
        var details = File.ReadAllText(Path.Combine(Ui, "PlannerWindow.IncomeDetails.cs"));
        var chart = File.ReadAllText(Path.Combine(Ui, "PlannerWindow.IncomeChart.cs"));
        var fleetHeaders = File.ReadAllText(Path.Combine(Ui, "PlannerWindow.FleetHeaders.cs"));

        Assert.DoesNotContain("covered day", incomePage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("valid voyage", incomePage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"Recorded avg / day\"", incomePage);
        Assert.Contains("\"Avg. gil / day\"", incomePage);
        Assert.Contains("\"Avg / day\"", details);
        Assert.Contains("\"Avg. gil/day\"", fleetHeaders);
        Assert.DoesNotContain("Observed run rate", incomePage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not guaranteed income", chart);
        Assert.Contains("\"Gil / salvage return\"", incomePage);
        Assert.Contains("\"Salvage returns\"", fleetHeaders);
        Assert.Contains("DrawIncomePeriodButton(\"1 year\", IncomePeriod.Days365)", incomePage);
    }
}
