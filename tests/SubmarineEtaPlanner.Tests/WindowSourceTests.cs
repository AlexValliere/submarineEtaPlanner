using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class WindowSourceTests
{
    private static readonly string Ui = Path.Combine(RepositoryFiles.Root, "src", "SubmarineEtaPlanner", "Ui");

    // ImGui resolves the popup ID against the current stack. Its trigger is inside a different card.
    [Fact]
    public void FuelRemovalPopupOpensAndRendersInTheSameScopeAfterTheTankCount()
    {
        var page = File.ReadAllText(Path.Combine(Ui, "PlannerWindow.FcSetupEditor.cs"));
        var stock = page.IndexOf("DrawSetupFuel(selected, fuel, characters);", StringComparison.Ordinal);
        var draw = page.IndexOf("fuelRemovalPopup.DrawModal()", StringComparison.Ordinal);
        Assert.True(stock >= 0 && draw > stock);
        var popup = File.ReadAllText(Path.Combine(Ui, "FuelRemovalPopup.cs"));
        var open = popup.IndexOf("ImGui.OpenPopup(ForgetFuelPopupId)", StringComparison.Ordinal);
        var begin = popup.IndexOf("ImGui.BeginPopupModal(ForgetFuelPopupId,", StringComparison.Ordinal);
        Assert.True(open >= 0 && begin > open);
        Assert.DoesNotContain("PushID", popup[open..begin]);
        Assert.DoesNotContain("PopID", popup[open..begin]);
    }

    // The window and the plugin only run in game, and a forecast without one of these looks fine but is wrong.
    [Theory]
    [InlineData("../Plugin.cs", "SubmarineTrackerStateReader.DatabaseBeside(PluginInterface.GetPluginConfigDirectory())")]
    [InlineData("PlannerWindow.cs", "PlannedFleetSizes = this.configuration.PartWatchlist.PlannedFleetSizes()")]
    [InlineData("PlannerWindow.cs", "PlannedFleetSizeOfNewFcs = this.configuration.PartWatchlist.FleetSizeOfNewFcs")]
    [InlineData("PlannerWindow.PartsPlanned.cs", "RefreshForSavedSettings(ForecastRefreshMode.Incremental)")]
    [InlineData("PlannerWindow.SettingsForecast.cs", "draft.AllowLongerUnlockVoyages = unlocking == 0;")]
    public void ForecastsGetWhatTheyDependOn(string file, string code) => Assert.Contains(code, File.ReadAllText(Path.Combine(Ui, file)));

    [Fact]
    public void IncomeUiUsesPlainMetricNames()
    {
        string Read(string page) => File.ReadAllText(Path.Combine(Ui, $"PlannerWindow.{page}.cs"));
        var earned = Read("IncomeEarned");
        var pages = Read("Income") + earned + Read("IncomeChart") + Read("IncomeForecast") + Read("Balances");
        foreach (var jargon in new[] { "covered day", "valid voyage", "run rate", "gross gil", "projection", "observed gil", "unassigned wallet" })
            Assert.DoesNotContain($" {jargon}", string.Join(' ', System.Text.RegularExpressions.Regex.Matches(pages, "\"[^\"]* [^\"]*\"").Select(match => match.Value)), StringComparison.OrdinalIgnoreCase);
        foreach (var heading in new[] { "Gil", "Per day", "Per return" }) Assert.Contains($"Column(\"{heading}\"", earned);
        Assert.Contains("\"7 days\", \"30 days\", \"90 days\", \"1 year\", \"All\"", earned);
    }
}
