using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace SubmarineEtaPlanner.Parts;

internal sealed unsafe class DalamudPartInventoryReader(
    IClientState clientState,
    IPlayerState playerState,
    IFramework framework,
    IGameGui gameGui,
    IDataManager dataManager) : IPartInventoryReader
{
    private const int CharacterPageSlots = 35;
    private const int ChestTabSlots = 50;
    private const int RetainerSlots = 175;
    private readonly Dictionary<uint, int> partIds = [];
    private ExcelSheet<Item>? items;
    private PartObservation? previousCharacter;
    private PartObservation? previousStorage;

    public IReadOnlyList<PartObservation> Read(DateTimeOffset now, ICollection<string> warnings)
    {
        if (!framework.IsInFrameworkUpdateThread)
            throw new InvalidOperationException("Submarine parts must be read on the framework thread.");

        // A failed read or closed window interrupts confirmation for that source.
        var characterCandidate = this.previousCharacter;
        var storageCandidate = this.previousStorage;
        this.previousCharacter = this.previousStorage = null;
        if (!clientState.IsLoggedIn || !playerState.IsLoaded || playerState.ContentId == 0) return [];
        var association = DalamudInventoryAccess.ReadAssociation(playerState);
        if (association?.Resolve().FreeCompanyId is not ulong fcId) return [];
        var inventory = InventoryManager.Instance();
        if (inventory is null) return [];

        // Read both sides of transfers on the same framework update. Confirm each source and
        // its quantities across two polls before saving, including when switching retainers.
        var character = ReadCharacter(inventory, fcId, now);
        var storage = fcId == 0 ? null : ReadOpenStorage(inventory, fcId, now);
        this.previousCharacter = character;
        this.previousStorage = storage;
        if (storageCandidate is null || storage?.Matches(storageCandidate) != true) storage = null;
        if (character is not null && characterCandidate is not null && character.Matches(characterCandidate))
            return storage is null ? [character] : [character, storage];
        return storage is null ? [] : [storage];
    }

    private PartObservation? ReadCharacter(InventoryManager* inventory, ulong fcId, DateTimeOffset now)
    {
        var counts = new Dictionary<int, int>();
        for (var page = InventoryType.Inventory1; page <= InventoryType.Inventory4; page++)
            if (ReadPage(inventory, page, counts) != CharacterPageSlots) return null;

        return new(fcId, 0, playerState.ContentId, playerState.CharacterName,
            playerState.HomeWorld.Value.Name.ExtractText(), 0, "", counts, now);
    }

    private PartObservation? ReadOpenStorage(InventoryManager* inventory, ulong fcId, DateTimeOffset now)
    {
        var chest = DalamudInventoryAccess.ReadyAddon(gameGui, "FreeCompanyChest");
        if (chest is not null) return ReadChestTab(inventory, chest, fcId, now);
        if (DalamudInventoryAccess.ReadyAddon(gameGui, "InventoryRetainer") is null &&
            DalamudInventoryAccess.ReadyAddon(gameGui, "InventoryRetainerLarge") is null)
            return null;
        return ReadRetainer(inventory, fcId, now);
    }

    private PartObservation? ReadChestTab(InventoryManager* inventory, AtkUnitBase* chest, ulong fcId, DateTimeOffset now)
    {
        // FreeCompanyChest.uld uses radio buttons 10–14 for Items 1–5 and node 22 for
        // the item grid. Hidden pages can retain old data, even when marked loaded.
        var grid = chest->GetNodeById(22);
        if (grid is null || !grid->IsVisible()) return null;
        for (var index = 0; index < 5; index++)
        {
            var node = chest->GetNodeById((uint)(10 + index));
            if (node is null || !node->IsVisible()) continue;
            var button = node->GetAsAtkComponentRadioButton();
            if (button is null || !button->IsChecked) continue;

            var counts = new Dictionary<int, int>();
            if (ReadPage(inventory, InventoryType.FreeCompanyPage1 + (uint)index, counts) != ChestTabSlots) return null;
            return new(fcId, index + 1, 0, "", "", 0, "", counts, now);
        }
        return null;
    }

    private PartObservation? ReadRetainer(InventoryManager* inventory, ulong fcId, DateTimeOffset now)
    {
        var retainers = RetainerManager.Instance();
        // GetActiveRetainer follows the last selection, which can differ from the open bags.
        var order = ItemOrderModule.Instance();
        if (retainers is null || !retainers->IsReady || order is null || order->ActiveRetainerId == 0 ||
            (order->CharacterContentId != 0 && order->CharacterContentId != playerState.ContentId)) return null;
        var retainer = retainers->GetActiveRetainer();
        if (retainer is null || !retainer->Available || retainer->RetainerId != order->ActiveRetainerId)
            return null;

        // Native page boundaries can differ from the displayed tabs. Require every bag slot.
        var counts = new Dictionary<int, int>();
        var slots = 0;
        for (var page = InventoryType.RetainerPage1; page <= InventoryType.RetainerPage7 && slots < RetainerSlots; page++)
        {
            if (ReadPage(inventory, page, counts) is not int size) return null;
            slots += size;
        }
        if (slots != RetainerSlots) return null;

        return new(fcId, 0, playerState.ContentId, playerState.CharacterName, playerState.HomeWorld.Value.Name.ExtractText(),
            retainer->RetainerId, retainer->NameString, counts, now);
    }

    private int? ReadPage(InventoryManager* inventory, InventoryType type, Dictionary<int, int> counts)
    {
        var container = inventory->GetInventoryContainer(type);
        if (container is null || !container->IsLoaded || container->Type != type ||
            container->Items is null || container->Size is <= 0 or > 64)
            return null;

        for (var slot = 0; slot < container->Size; slot++)
        {
            var item = container->GetInventorySlot(slot);
            if (item is null || item->IsSymbolic) return null;
            if (item->ItemId == 0) continue;
            if (item->Quantity <= 0) return null;
            // Resolve each encountered item once, including non-parts. Other sheets reuse
            // the same row IDs, so only a typed SubmarinePart reference counts.
            if (!this.partIds.TryGetValue(item->ItemId, out var id))
            {
                this.items ??= dataManager.GetExcelSheet<Item>();
                if (!this.items.TryGetRow(item->ItemId, out var row)) return null;
                id = row.AdditionalData.TryGetValue<SubmarinePart>(out var part) ? checked((int)part.RowId) : 0;
                this.partIds[item->ItemId] = id;
            }
            if (id > 0) counts[id] = checked(counts.GetValueOrDefault(id) + item->Quantity);
        }
        return container->Size;
    }
}
