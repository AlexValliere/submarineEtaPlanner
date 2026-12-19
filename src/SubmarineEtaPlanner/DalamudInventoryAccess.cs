using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using SubmarineEtaPlanner.Balances;

namespace SubmarineEtaPlanner;

internal static unsafe class DalamudInventoryAccess
{
    // Both wallet and parts observations must belong to the same local player and home FC.
    public static BalanceAssociationDiagnostics? ReadAssociation(IPlayerState playerState)
    {
        var homeWorld = playerState.HomeWorld;
        var currentWorld = playerState.CurrentWorld;
        var localPlayer = Control.GetLocalPlayer();
        if (!homeWorld.IsValid || localPlayer is null || localPlayer->EntityId != playerState.EntityId)
            return null;

        var proxy = InfoProxyFreeCompany.Instance();
        var members = InfoProxyFreeCompanyMember.Instance();
        return new BalanceAssociationDiagnostics(
            homeWorld.RowId,
            currentWorld.IsValid ? currentWorld.RowId : null,
            localPlayer->HomeWorld,
            localPlayer->CurrentWorld,
            !string.IsNullOrEmpty(localPlayer->FreeCompanyTagString),
            proxy is null ? null : proxy->Id,
            proxy is null ? null : proxy->HomeWorldId,
            proxy is not null && !string.IsNullOrEmpty(proxy->NameString),
            members is null ? null : members->FreeCompanyId);
    }

    // The corresponding personal inventory already supplies the home world. Keep this
    // display label separate from the numeric ID used to associate stock with the FC.
    public static string? ReadCurrentFcLabel(IPlayerState playerState, ulong expectedFcId)
    {
        if (expectedFcId == 0 || !Plugin.Framework.IsInFrameworkUpdateThread ||
            !playerState.IsLoaded || playerState.ContentId == 0 ||
            ReadAssociation(playerState)?.Resolve().FreeCompanyId != expectedFcId)
            return null;

        var localPlayer = Control.GetLocalPlayer();
        if (localPlayer is null || localPlayer->ContentId != playerState.ContentId) return null;
        var tag = localPlayer->FreeCompanyTagString.Trim();
        return tag.Length > 0 ? tag : null;
    }

    public static AtkUnitBase* ReadyAddon(IGameGui gameGui, string name)
    {
        var addon = gameGui.GetAddonByName<AtkUnitBase>(name);
        return addon is not null && addon->IsVisible && addon->UldManager.LoadedState == AtkLoadState.Loaded &&
               addon->IsFullyLoaded() ? addon : null;
    }
}
