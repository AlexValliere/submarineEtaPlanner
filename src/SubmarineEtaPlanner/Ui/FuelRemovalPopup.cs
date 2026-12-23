using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace SubmarineEtaPlanner.Ui;

internal sealed class FuelRemovalPopup(
    Func<IReadOnlyList<CharacterFuelObservation>> getFuelObservations,
    Func<ObservationStorageStatus> getFuelStorageStatus,
    Action<ulong> forgetFuelObservation)
{
    private const string ForgetFuelPopupId = "Forget this count?###forget-fuel-observation";
    private readonly FuelRemovalConfirmation confirmation = new();

    public void DrawTrigger(CharacterFuelObservation observation)
    {
        if (!ImGui.SmallButton($"Forget this count##forget-fuel-{observation.CharacterId}"))
            return;

        confirmation.RequestOpen(observation.CharacterId);
    }

    public void DrawModal()
    {
        // The button is inside the stock card. Open and render the popup together outside that ID scope.
        if (confirmation.TakeOpenRequest())
            ImGui.OpenPopup(ForgetFuelPopupId);
        if (!ImGui.BeginPopupModal(ForgetFuelPopupId, ImGuiWindowFlags.AlwaysAutoResize))
            return;

        var observation = confirmation.FindPending(getFuelObservations());
        var character = observation is null
            ? "this character"
            : FuelStockPresentation.CharacterLabel(observation);
        ImGui.TextWrapped($"Forget the tank count remembered for {character}?");
        ImGui.TextColored(PlannerUi.Muted, "Nothing changes in game. The tanks are counted again the next time you play this character.");
        var blocked = getFuelStorageStatus().WritesBlocked;
        if (blocked)
            ImGui.TextColored(PlannerUi.Amber, "Reload the plugin after restoring access to the fuel file.");
        else if (observation?.IsLive == true)
            ImGui.TextColored(PlannerUi.Amber, "This character is logged in. Switch characters first.");
        else if (observation is null)
            ImGui.TextColored(PlannerUi.Amber, "This count is no longer there.");
        ImGui.Spacing();
        ImGui.BeginDisabled(!confirmation.CanConfirm(observation, blocked));
        var confirmed = PlannerUi.IconButtonWithText("confirm-forget-fuel", FontAwesomeIcon.Trash, "Forget");
        ImGui.EndDisabled();
        ImGui.SameLine();
        var cancelled = PlannerUi.IconButtonWithText("cancel-forget-fuel", FontAwesomeIcon.Times, "Cancel");
        if (confirmation.HandleButtons(confirmed, cancelled, observation, blocked, forgetFuelObservation))
            ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }
}
