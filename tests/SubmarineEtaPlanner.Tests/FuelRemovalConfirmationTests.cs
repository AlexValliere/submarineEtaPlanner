using Xunit;

namespace SubmarineEtaPlanner.Tests;

public sealed class FuelRemovalConfirmationTests
{
    private static readonly CharacterFuelObservation Offline = new(
        42, 7, "Pilot", "World", 100, DateTimeOffset.UnixEpoch, IsLive: false);
    private readonly FuelRemovalConfirmation dialog = new();
    private readonly List<ulong> forgotten = [];

    [Fact]
    public void OpenAndIdleFramesNeverForgetAndConfirmationConsumesTheSelectedIdOnce()
    {
        var other = Offline with { CharacterId = 99 };
        Assert.False(dialog.TakeOpenRequest());
        dialog.RequestOpen(Offline.CharacterId);
        Assert.True(dialog.TakeOpenRequest());
        Assert.False(dialog.TakeOpenRequest());

        var current = dialog.FindPending([other, Offline]);
        Assert.Same(Offline, current);
        Assert.True(dialog.CanConfirm(current, false));
        Assert.False(dialog.HandleButtons(false, false, current, false, forgotten.Add));
        Assert.Empty(forgotten);

        Assert.True(dialog.HandleButtons(true, false, current, false, forgotten.Add));
        Assert.Null(dialog.FindPending([Offline]));
        Assert.False(dialog.HandleButtons(true, false, current, false, forgotten.Add));
        Assert.Equal([42UL], forgotten);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelClearsTheSelectionEvenIfBothButtonsAreReported(bool confirmed)
    {
        dialog.RequestOpen(Offline.CharacterId);
        Assert.True(dialog.TakeOpenRequest());
        Assert.True(dialog.HandleButtons(confirmed, true, Offline, false, forgotten.Add));
        Assert.False(dialog.HandleButtons(true, false, Offline, false, forgotten.Add));
        Assert.Empty(forgotten);
    }

    [Theory]
    [InlineData("logged-in")]
    [InlineData("removed")]
    [InlineData("different-character")]
    [InlineData("blocked")]
    public void ChangesWhileOpenPreventConfirmationButStillAllowCancel(string change)
    {
        dialog.RequestOpen(Offline.CharacterId);
        Assert.True(dialog.TakeOpenRequest());
        Assert.True(dialog.CanConfirm(dialog.FindPending([Offline]), false));

        var current = change switch
        {
            "logged-in" => dialog.FindPending([Offline with { IsLive = true }]),
            "removed" => dialog.FindPending([]),
            "different-character" => Offline with { CharacterId = 99 },
            _ => Offline,
        };
        var blocked = change == "blocked";
        Assert.False(dialog.CanConfirm(current, blocked));
        Assert.False(dialog.HandleButtons(true, false, current, blocked, forgotten.Add));
        Assert.True(dialog.HandleButtons(false, true, current, blocked, forgotten.Add));
        Assert.Empty(forgotten);
    }
}
