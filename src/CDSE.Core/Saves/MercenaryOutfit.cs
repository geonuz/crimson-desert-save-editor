using System.Buffers.Binary;
using CDSE.Core.Catalogs;

namespace CDSE.Core.Saves;

/// <summary>As the game's own look change: _useEquipmentOverride is 1 and _equipItemList holds an unnumbered (FF) copy of each item.</summary>
public sealed partial class SaveDocument
{
    private const string OutfitFlag = "_useEquipmentOverride", OutfitList = "_equipItemList";
    private const ulong Unnumbered = ulong.MaxValue;

    public static bool Dresses(Companion companion) => GearCatalog.Shared.Outfits.Characters.ContainsKey(companion.Key);

    public GearSlot[] OutfitOf(Companion companion)
    {
        if (!Dresses(companion)) return [];
        var worn = Items.Where(i => Worn(i, companion.Number)).ToLookup(i => (int)i.Slot);
        return GearCatalog.Shared.Outfits.Slots.Select(s => new GearSlot(s, GearCatalog.Shared.OutfitTypes(s), worn[s].FirstOrDefault())).ToArray();
    }

    public static uint[] OutfitChoices(Companion companion, int slot) => !Dresses(companion) ? [] : GearCatalog.Shared.Wearables.Keys
        .Where(k => GearCatalog.Shared.CanDress(companion.Key, slot, k) && !(DlcContent.Hidden && DlcContent.Shared.Items.Contains(k))).Order().ToArray();

    public ILookup<uint, InventoryItem> OutfitSources() => Items
        .Where(i => i.Source is ItemSource.Equipment or ItemSource.Inventory && i.Number != Unnumbered)
        .OrderBy(i => i.Source != ItemSource.Equipment).ToLookup(i => i.Key);
    public InventoryItem[] OutfitSources(uint key) => OutfitSources()[key].ToArray();

    public Companion[] SetOutfit(Companion companion, int slot, uint key, InventoryItem? source = null) => ChangeOutfit(companion, [(slot, key, source)]);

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
        if (flag.MetaKind != 0 || flag.MetaSize != 1 || list.MetaKind != 6 || list.FieldIndex != flag.FieldIndex + 1 || flag.EndOffset != list.StartOffset ||
            BinaryPrimitives.ReadUInt16LittleEndian(blob.AsSpan(row.StartOffset)) != row.ChildMaskByteCount ||
            !list.Present && (list.EndOffset != list.StartOffset + 1 || blob[list.StartOffset] != 1))
            throw new InvalidDataException("Unsupported mercenary record.");
        ulong NumberOf(SaveField r) => r.ChildFields.Named("_itemNo").Scalar(blob, "ItemNo", 8);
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
            byte[] header = RecordLists.ListHeader(ordered.Length);
            return [.. head, .. header, .. RowsBytes(ordered.Select(r => r.Row).ToArray(), start + head.Length + header.Length)];
        }));

        var expected = ordered.Where(r => r.Look).Select(r => ((int)r.Slot, Key: BitConverter.ToUInt32((byte[])r.Row.Values["_itemKey"]))).ToArray();
        var others = Outside(Items, companion.Number);
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        Companion[] after = [];
        Transact(candidate, ["MercenaryClanSaveData"], (layout, items) =>
        {
            after = CompanionRecords(candidate, layout).Select(r => r.Value).ToArray();
            var looks = items.Where(i => Worn(i, companion.Number)).Select(i => ((int)i.Slot, i.Key)).Order().ToArray();
            var flagged = SaveRecords.Read(candidate, layout, "MercenaryClanSaveData").Fields.Named("_mercenaryDataList").Elements("MercenarySaveData")
                .Single(r => r.ChildFields.Named("_mercenaryNo").Scalar(candidate, "MercenaryNo", 8) == companion.Number).ChildFields.Named(OutfitFlag);
            if (!after.SequenceEqual(before) || !looks.SequenceEqual(expected.Order()) || !Outside(items, companion.Number).SequenceEqual(others) ||
                (flagged.Present && flagged.Scalar(candidate, "bool", 1) == 1) != dressed || !dressed && flagged.Present)
                throw new InvalidDataException("Outfit verification failed.");
        });
        return after;
    }

    private static bool Worn(InventoryItem item, ulong mercenary) =>
        item.Source == ItemSource.Mercenary && item.OwnerNumber == mercenary && item.OwnerSlot == "equipped" && item.Number == Unnumbered;

    private static (ItemSource, ulong, uint, ulong, ushort)[] Outside(IEnumerable<InventoryItem> items, ulong mercenary) => items
        .Where(i => !Worn(i, mercenary))
        .Select(i => (i.Source, i.Number, i.Key, i.Quantity, i.Slot)).Order().ToArray();
}
