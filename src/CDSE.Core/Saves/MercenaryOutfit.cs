using System.Buffers.Binary;
using CDSE.Core.Catalogs;

namespace CDSE.Core.Saves;

/// <summary>
/// A mercenary's outfit, as the game's own look change writes it (2.06 slot, three mercenaries dressed in the game): the mercenary's
/// _useEquipmentOverride is 1 and its _equipItemList holds a copy of each chosen item of the player's, unnumbered (item number FF)
/// and in the outfit slot, with everything else of the item as it is (enchantment, sockets, dye). The player keeps the item. Other
/// rows of the list, such as a lantern some mercenaries carry, stay. Only melee and ranged mercenaries take one
/// (<see cref="GearCatalog.Outfits"/>); the festival's guest workers do not.
/// The game copies only what the player owns. The editor also puts on any other item the slot takes, as the plain row of a new
/// item (default colors); the game's copy of a fresh, never-dyed item is that same row.
/// </summary>
public sealed partial class SaveDocument
{
    private const string OutfitFlag = "_useEquipmentOverride", OutfitList = "_equipItemList";
    private const ulong Unnumbered = ulong.MaxValue;

    /// <summary>Whether the mercenary can wear the look of the player's armor.</summary>
    public static bool Dresses(Companion companion) => GearCatalog.Shared.Outfits.Characters.ContainsKey(companion.Key);

    /// <summary>A mercenary's outfit slots and the look worn in each; none for one that takes no outfit.</summary>
    public GearSlot[] OutfitOf(Companion companion)
    {
        if (!Dresses(companion)) return [];
        var worn = Items.Where(i => i.Source == ItemSource.Mercenary && i.OwnerNumber == companion.Number && i.OwnerSlot == "equipped" && i.Number == Unnumbered).ToLookup(i => (int)i.Slot);
        return GearCatalog.Shared.Outfits.Slots.Select(s => new GearSlot(s, GearCatalog.Shared.OutfitTypes(s), worn[s].FirstOrDefault())).ToArray();
    }

    /// <summary>Every item whose look a slot can take, owned or not (DLC items only while the DLC is shown).</summary>
    public static uint[] OutfitChoices(Companion companion, int slot) => !Dresses(companion) ? [] : GearCatalog.Shared.Wearables.Keys
        .Where(k => GearCatalog.Shared.CanDress(companion.Key, slot, k) && !(DlcContent.Hidden && DlcContent.Shared.Items.Contains(k))).Order().ToArray();

    /// <summary>The player's items by kind, whose look with its dye a mercenary can copy: worn first, then the bags.</summary>
    public ILookup<uint, InventoryItem> OutfitSources() => Items
        .Where(i => i.Source is ItemSource.Equipment or ItemSource.Inventory && i.Number != Unnumbered)
        .OrderBy(i => i.Source != ItemSource.Equipment).ToLookup(i => i.Key);
    public InventoryItem[] OutfitSources(uint key) => OutfitSources()[key].ToArray();

    /// <summary>
    /// Puts an item's look in a mercenary's outfit slot, or takes the look there off (key 0). With a source, the look is a copy of
    /// that item of the player's, dye and all, which stays the player's; without one, it is a new item's in its default colors.
    /// A mercenary left with no look loses _useEquipmentOverride, as it was before the game first dressed it.
    /// </summary>
    public Companion[] SetOutfit(Companion companion, int slot, uint key, InventoryItem? source = null) => ChangeOutfit(companion, [(slot, key, source)]);

    /// <summary>Takes every look off, as the game's Reset Appearance does.</summary>
    public Companion[] ResetOutfit(Companion companion) =>
        ChangeOutfit(companion, OutfitOf(companion).Where(s => s.Item is not null).Select(s => (s.Number, 0u, (InventoryItem?)null)).ToArray());

    private Companion[] ChangeOutfit(Companion companion, (int Slot, uint Key, InventoryItem? Source)[] changes)
    {
        var before = ReadCompanions();
        if (!before.Contains(companion)) throw new InvalidOperationException("The companion selection changed. Load the save again.");
        if (!Dresses(companion) || changes.Length == 0 || changes.Any(c => !GearCatalog.Shared.Outfits.Slots.Contains(c.Slot)) || changes.DistinctBy(c => c.Slot).Count() != changes.Length)
            throw new InvalidOperationException("This mercenary cannot change its look.");
        if (changes.Any(c => c.Key != 0 && !OutfitChoices(companion, c.Slot).Contains(c.Key) || c.Source is { } item &&
            (item.Key != c.Key || !OutfitSources(c.Key).Any(i => i.Number == item.Number && i.RecordOffset == item.RecordOffset))))
            throw new InvalidOperationException("This mercenary cannot wear that item.");
        var row = CompanionRow(companion);
        var flag = row.ChildFields.Named(OutfitFlag);
        var list = row.ChildFields.Named(OutfitList);
        // The flag and the list are neighbors in the schema, so one region writes both.
        if (flag.MetaKind != 0 || flag.MetaSize != 1 || list.MetaKind != 6 || list.FieldIndex != flag.FieldIndex + 1 || flag.EndOffset != list.StartOffset ||
            BinaryPrimitives.ReadUInt16LittleEndian(blob.AsSpan(row.StartOffset)) != row.ChildMaskByteCount ||
            !list.Present && (list.EndOffset != list.StartOffset + 1 || blob[list.StartOffset] != 1))
            throw new InvalidDataException("Unsupported mercenary record.");
        ulong NumberOf(SaveField r) => r.ChildFields.Named("_itemNo").Scalar(blob, "ItemNo", 8);
        ulong SlotOf(SaveField r) => r.ChildFields.Named("_slotNo") is { Present: true } f ? f.Scalar(blob, "TItemSlotNo", 2) : 0;
        var present = list.Present ? list.Elements("ItemSaveData") : [];
        var rows = present.Select(r => (Slot: SlotOf(r), Look: NumberOf(r) == Unnumbered, Row: Movable(r))).ToList();
        var owned = changes.Any(c => c.Source is not null) ? OwnedRecords() : [];
        foreach (var (slot, key, source) in changes)
        {
            int old = rows.Count(r => r.Look && r.Slot == (ulong)slot);
            if (old > 1 || old == 0 && key == 0) throw new InvalidOperationException("That outfit slot is empty or holds two looks.");
            rows.RemoveAll(r => r.Look && r.Slot == (ulong)slot);
            if (key == 0) continue;
            var look = source is null ? PlainRow(key, 1) : Movable(owned[source.RecordOffset]);
            rows.Add(((ulong)slot, true, With(look, ("_itemNo", Bytes(Unnumbered, 8)), ("_slotNo", Bytes((ulong)slot, 2)))));
        }
        // The game keeps worn gear in slot order.
        var ordered = rows.OrderBy(r => r.Slot).ToArray();
        bool dressed = ordered.Any(r => r.Look);

        var mask = new Dictionary<int, byte>();
        void Bit(SaveField field, bool on)
        {
            int at = row.StartOffset + 2 + field.FieldIndex / 8;
            byte value = mask.GetValueOrDefault(at, blob[at]);
            mask[at] = (byte)(on ? value | 1 << (field.FieldIndex % 8) : value & ~(1 << (field.FieldIndex % 8)));
        }
        Bit(flag, dressed);
        Bit(list, ordered.Length > 0);
        var regions = mask.Select(p => (p.Key, p.Key + 1, (Func<int, byte[]>)(_ => [p.Value]))).ToList();
        regions.Add((flag.StartOffset, list.EndOffset, start =>
        {
            byte[] head = dressed ? [1] : [];
            if (ordered.Length == 0) return [.. head, 1];
            byte[] header = new byte[18]; BitConverter.TryWriteBytes(header.AsSpan(1), ordered.Length);
            return [.. head, .. header, .. RowsBytes(ordered.Select(r => r.Row).ToArray(), start + head.Length + header.Length)];
        }));

        var expected = ordered.Where(r => r.Look).Select(r => ((int)r.Slot, Key: BitConverter.ToUInt32((byte[])r.Row.Values["_itemKey"]))).ToArray();
        var others = Outside(Items, companion.Number);
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        Companion[] after = [];
        Transact(candidate, ["MercenaryClanSaveData"], (layout, items) =>
        {
            after = CompanionRecords(candidate, layout).Select(r => r.Value).ToArray();
            var looks = items.Where(i => i.Source == ItemSource.Mercenary && i.OwnerNumber == companion.Number && i.Number == Unnumbered).Select(i => ((int)i.Slot, i.Key)).Order().ToArray();
            var flagged = SaveRecords.Read(candidate, layout, "MercenaryClanSaveData").Fields.Named("_mercenaryDataList").Elements("MercenarySaveData")
                .Single(r => r.ChildFields.Named("_mercenaryNo").Scalar(candidate, "MercenaryNo", 8) == companion.Number).ChildFields.Named(OutfitFlag);
            if (!after.SequenceEqual(before) || !looks.SequenceEqual(expected.Order()) || !Outside(items, companion.Number).SequenceEqual(others) ||
                (flagged.Present && flagged.Scalar(candidate, "bool", 1) == 1) != dressed || !dressed && flagged.Present)
                throw new InvalidDataException("Outfit verification failed.");
        });
        return after;
    }

    // Every item but this mercenary's looks, which an outfit change must leave as it was.
    private static (ItemSource, ulong, uint, ulong, ushort)[] Outside(IEnumerable<InventoryItem> items, ulong mercenary) => items
        .Where(i => !(i.Source == ItemSource.Mercenary && i.OwnerNumber == mercenary && i.Number == Unnumbered))
        .Select(i => (i.Source, i.Number, i.Key, i.Quantity, i.Slot)).Order().ToArray();
}
