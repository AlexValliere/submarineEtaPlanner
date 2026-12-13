namespace SubmarineEtaPlanner;

internal sealed class FuelRemovalConfirmation
{
    private ulong? pendingId;
    private bool openRequested;

    public void RequestOpen(ulong characterId)
    {
        pendingId = characterId;
        openRequested = true;
    }

    // The trigger is inside a card. Consume its request once in the popup's own ID scope.
    public bool TakeOpenRequest()
    {
        var requested = openRequested;
        openRequested = false;
        return requested;
    }

    public CharacterFuelObservation? FindPending(IReadOnlyList<CharacterFuelObservation> observations)
        => pendingId is { } id ? observations.FirstOrDefault(item => item.CharacterId == id) : null;

    public bool CanConfirm(CharacterFuelObservation? current, bool writesBlocked)
        => !writesBlocked && current is { IsLive: false, CharacterId: > 0 } && current.CharacterId == pendingId;

    // Return true only when the window should close the popup.
    public bool HandleButtons(bool confirmed, bool cancelled, CharacterFuelObservation? current,
        bool writesBlocked, Action<ulong> forget)
    {
        if (openRequested || pendingId is not { } id)
            return false;
        if (!cancelled && (!confirmed || !CanConfirm(current, writesBlocked)))
            return false;

        pendingId = null;
        if (!cancelled)
            forget(id);
        return true;
    }
}
