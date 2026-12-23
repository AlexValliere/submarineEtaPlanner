using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SubmarineEtaPlanner.Planner;
using System.Numerics;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    private readonly FcNavigationGuard<PlannerPage> fcNavigation = new();
    private FcNavigationRequest<PlannerPage>? requestedNavigation;
    private bool openNavigationDialog;
    private bool focusSetupFuel;
    private PlannerPage? fleetReturn;

    /// <param name="right">Where the header ends, for pages with something else beside it.</param>
    private void DrawFleetReturn(float right = float.MaxValue)
    {
        if (this.currentPage is PlannerPage.Operations or PlannerPage.Leveling or PlannerPage.Settings)
            this.fleetReturn = null;
        if (this.fleetReturn is not { } target) return;
        ImGui.SameLine(0, 14f * Kit.S);
        var label = $"Back to {PageLabel(target)}";
        var fits = ImGui.GetCursorScreenPos().X + Kit.W(label) <= right;
        if (Kit.Link("fleet-return", fits ? label : "Back", height: ImGui.GetFrameHeight()))
        {
            this.currentPage = target;
            this.fleetReturn = null;
        }
        if (!fits) PlannerUi.Tooltip(label);
    }

    private void RequestFcNavigation(string fcId, PlannerPage page, bool fuel = false)
    {
        var request = new FcNavigationRequest<PlannerPage>(fcId, page, fuel);
        if (this.fcNavigation.Request(request, this.selectedSetupFcId, this.setupDraftDirty, page == PlannerPage.FcSetup))
            this.requestedNavigation = request;
        else
            this.openNavigationDialog = true;
    }

    // Draw at the window level, outside page child windows, so requests from every page share a popup ID.
    private void DrawNavigationDialog()
    {
        if (this.openNavigationDialog)
        {
            ImGui.OpenPopup("###fc-navigation");
            this.openNavigationDialog = false;
        }
        ImGui.SetNextWindowSize(new Vector2(440f * ImGuiHelpers.GlobalScale, 0), ImGuiCond.Appearing);
        var edited = this.snapshot?.FreeCompanies.FirstOrDefault(fc => fc.FcIdKey == this.selectedSetupFcId)?.FreeCompanyTag ?? "this FC";
        if (ImGui.BeginPopupModal($"Unsaved changes to {edited}###fc-navigation", ImGuiWindowFlags.AlwaysAutoResize))
        {
            ImGui.TextUnformatted($"Save your changes to {edited} before opening another FC?");
            ImGui.Spacing();
            foreach (var (choice, label) in new[]
            {
                (DraftNavigationChoice.Save, "Save"),
                (DraftNavigationChoice.Discard, "Discard"),
                (DraftNavigationChoice.Cancel, "Keep editing"),
            })
            {
                if (choice != DraftNavigationChoice.Save) PlannerUi.SameLineIfFits(label);
                var clicked = choice == DraftNavigationChoice.Save ? PlannerUi.PrimaryButton(label) : ImGui.Button(label);
                if (!clicked) continue;
                this.requestedNavigation = this.fcNavigation.Resolve(choice, SaveSetupDraft);
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }
        if (this.requestedNavigation is not { } request) return;
        this.requestedNavigation = null;
        if (this.snapshot?.FreeCompanies.Any(fc => fc.FcIdKey == request.FcId) != true) return;
        if (this.currentPage is PlannerPage.Operations or PlannerPage.Leveling)
            this.fleetReturn = this.currentPage;
        switch (request.Destination)
        {
            case PlannerPage.FcSetup:
                if (this.selectedSetupFcId != request.FcId) SelectSetupFc(request.FcId);
                this.focusSetupFuel = request.FocusFuel;
                break;
            case PlannerPage.Unlocks:
                if (this.selectedUnlockFcId != request.FcId) SelectUnlockFc(request.FcId);
                break;
            case PlannerPage.Income:
                this.incomeSearch = string.Empty;
                this.revealFc = request.FcId;
                break;
        }
        this.currentPage = request.Destination;
    }
}
