using System.Buffers.Binary;
using CDSE.Core.Catalogs;

namespace CDSE.Core.Saves;

public enum QuantityEffect { Set, Split, Refused }

// A bag keeps one row per stacking item, whatever the number. One that never stacks has a row each, except in the bank.
public sealed partial class SaveDocument
{
    public const ulong MaxQuantity = 999_999_999;
    private const ushort StorageBag = 8, BankBag = 10, WardrobeBag = 15;
    // Slots a bag starts with and can grow to in the Inventory table (2.05.01).
    private const int InventorySlots = 50;
    private static readonly Dictionary<ushort, int> MostSlots = new() { [InventoryBag] = 240, [StorageBag] = 1000, [WardrobeBag] = 1000 };

    public static QuantityEffect EffectOf(InventoryItem item, ulong value)
    {
        if (value is 0 or > MaxQuantity || !item.CanEditQuantity) return QuantityEffect.Refused;
        if (value == 1 || ItemRules.Stack(item.Key) != 1 || item.Source == ItemSource.Inventory && item.Bag == BankBag) return QuantityEffect.Set;
        return item.Source == ItemSource.Equipment || item.Source == ItemSource.Inventory && MostSlots.ContainsKey(item.Bag) && !item.HoldsContents
            ? QuantityEffect.Split : QuantityEffect.Refused;
    }
    public static ulong SlotsFor(uint key, ulong quantity) => ItemRules.Stack(key) is var stack && stack is 0 or 1 ? quantity
        : quantity / stack + (quantity % stack == 0 ? 0UL : 1UL);
    public static ushort CopyBag(InventoryItem item) => item.Source == ItemSource.Inventory ? item.Bag : InventoryBag;

    public void SetQuantity(InventoryItem item, ulong value, bool allowOverLimit = false) => SetQuantity([item], value, allowOverLimit);

    public void SetQuantity(IEnumerable<InventoryItem> selected, ulong value, bool allowOverLimit = false)
    {
        if (value is 0 or > MaxQuantity) throw new ArgumentOutOfRangeException(nameof(value), "Quantity must be 1–999,999,999.");
        var items = ValidateSelection(selected);
        if (items.Any(i => EffectOf(i, value) == QuantityEffect.Refused))
            throw new InvalidOperationException("This item cannot be more than one here.");
        var split = items.Where(i => EffectOf(i, value) == QuantityEffect.Split).ToArray();
        if (split.Length == 0)
        {
            byte[] bytes = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
            Edit(items.Select(item => CreatePatch(item.QuantityOffset, bytes)));
            return;
        }
        var records = OwnedRecords();
        var rows = new List<(ushort Bag, RecordLists.Nested Row)>();
        foreach (var bag in split.GroupBy(CopyBag))
        {
            decimal copies = (decimal)bag.Count() * (value - 1);
            if (copies > ushort.MaxValue) throw new InvalidOperationException("The bag does not have enough empty slots.");
            if (!allowOverLimit) Room(bag.Key, copies);
        }
        foreach (var item in split)
        {
            var row = Copyable(records[item.RecordOffset]);
            for (ulong i = 1; i < value; i++) rows.Add((CopyBag(item), row));
        }
        var patches = items.Select(i => (i.QuantityOffset, i.QuantityOffset + 8, BitConverter.GetBytes(EffectOf(i, value) == QuantityEffect.Split ? 1UL : value)));
        AddRows(rows, patches);
    }

    public void AddItems(IEnumerable<uint> keys, ulong quantity, bool allowOverLimit = false)
    {
        uint[] chosen = keys.Distinct().ToArray();
        if (chosen.Length == 0) return;
        if (quantity is 0 or > MaxQuantity) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be 1–999,999,999.");
        if (chosen.Any(k => !ItemRules.CanAdd(k))) throw new InvalidOperationException("This item cannot be added.");
        var held = Items.Where(i => i.Source == ItemSource.Inventory && i.Bag == InventoryBag).ToLookup(i => i.Key);
        var rows = new List<(ushort, RecordLists.Nested)>();
        var patches = new List<(int, int, byte[])>();
        if (!allowOverLimit) Room(InventoryBag, SlotsToAdd(chosen, quantity));
        decimal newRows = chosen.Sum(k => ItemRules.Stack(k) == 1 ? (decimal)quantity : held[k].Any() ? 0 : 1);
        if (newRows > ushort.MaxValue) throw new InvalidOperationException("The bag does not have enough empty slots.");
        foreach (uint key in chosen)
        {
            bool stacks = ItemRules.Stack(key) != 1;
            if (stacks && held[key].FirstOrDefault() is { } row)
            {
                if (row.Quantity > MaxQuantity || quantity > MaxQuantity - row.Quantity) throw new InvalidOperationException("Quantity must be 1–999,999,999.");
                patches.Add((row.QuantityOffset, row.QuantityOffset + 8, BitConverter.GetBytes(row.Quantity + quantity)));
            }
            else for (ulong i = 0; i < (stacks ? 1 : quantity); i++) rows.Add((InventoryBag, PlainRow(key, stacks ? quantity : 1)));
        }
        AddRows(rows, patches);
    }
    public decimal SlotsToAdd(IEnumerable<uint> keys, ulong quantity)
    {
        var held = Items.Where(i => i.Source == ItemSource.Inventory && i.Bag == InventoryBag).ToLookup(i => i.Key, i => i.Quantity);
        return keys.Distinct().Sum(key =>
        {
            if (ItemRules.Stack(key) == 1 || !held.Contains(key)) return SlotsFor(key, quantity);
            ulong now = held[key].First(), after = quantity > ulong.MaxValue - now ? ulong.MaxValue : now + quantity;
            return (decimal)SlotsFor(key, after) - SlotsFor(key, now);
        });
    }

    public (decimal Used, int Total) BagSpace(ushort bag = InventoryBag) => (UsedSlots(bag), SlotLimit(bag));
    private decimal UsedSlots(ushort bag) => Items.Where(i => i.Source == ItemSource.Inventory && i.Bag == bag).Sum(RowSlots);
    public static decimal RowSlots(InventoryItem item) => ItemRules.Stack(item.Key) is 0 or 1 ? 1 : SlotsFor(item.Key, item.Quantity);
    private int SlotLimit(ushort bag)
    {
        if (!MostSlots.TryGetValue(bag, out int most)) throw new ArgumentOutOfRangeException(nameof(bag), "New items do not go to that bag.");
        if (bag != InventoryBag) return most;
        // The quantity box asks on every key; every edit and undo gives a new snapshot.
        if (inventoryLimit is not { } known || known.Snapshot != snapshot)
        {
            var grown = Bag(bag)?.ChildFields.Named("_varyExpandSlotCount");
            inventoryLimit = known = new(snapshot, Math.Min(most, InventorySlots + (grown is { Present: true } ? (int)grown.Scalar(blob, "TInventorySlotNo", 2) : 0)));
        }
        return known.Slots;
    }
    private sealed record KnownLimit(Guid Snapshot, int Slots);
    private KnownLimit? inventoryLimit;
    private bool HasRoom(ushort bag, decimal slots) => slots <= 0 || UsedSlots(bag) + slots <= SlotLimit(bag);
    private void Room(ushort bag, decimal slots)
    {
        if (!HasRoom(bag, slots)) throw new InvalidOperationException("The bag does not have enough empty slots.");
    }

    // The game leaves out a field that is 0, so a row without one is in slot 0.
    private ulong SlotOf(SaveField item) => item.ChildFields.Named("_slotNo") is { Present: true } f ? f.Scalar(blob, "TItemSlotNo", 2) : 0;

    private SaveField? Bag(ushort key) => SaveRecords.Read(blob, Layout, "InventorySaveData").Fields.Named("_inventorylist").Elements("InventoryElementSaveData")
        .SingleOrDefault(b => b.ChildFields.Named("_inventoryKey").Scalar(blob, "InventoryKey", 2) == key);
    private Dictionary<int, SaveField> OwnedRecords()
    {
        var bags = SaveRecords.Read(blob, Layout, "InventorySaveData").Fields.Named("_inventorylist").Elements("InventoryElementSaveData")
            .SelectMany(b => b.ChildFields.Named("_itemList") is { Present: true } list ? list.Elements("ItemSaveData") : []);
        var worn = SaveRecords.Read(blob, Layout, "EquipmentSaveData").Fields.Named("_list").Elements("EquipSlotElementSaveData").Select(s => s.ChildFields.Named("_item")).Where(i => i.Present);
        return bags.Concat(worn).ToDictionary(r => r.StartOffset);
    }

    // The game's own row for a new item: no enchant level is +0, no socket count is none opened.
    private static readonly (string Name, string Type, int Kind, int Size)[] PlainRowFields =
        [("_saveVersion", "uint32", 0, 4), ("_itemNo", "ItemNo", 0, 8), ("_itemKey", "ItemKey", 0, 4), ("_slotNo", "TItemSlotNo", 0, 2),
         ("_stackCount", "TStackCount", 0, 8), ("_endurance", "TEndurance", 0, 2), ("_maxSocketCount", "TSocketSlotNo", 0, 1),
         ("_socketSaveDataList", "ReflectObject", 6, 0), ("_transferredItemKey", "ItemKey", 0, 4), ("_maxChargeUseableCount", "uint32", 0, 4),
         ("_chargedUseableCount", "TickCount64", 0, 8), ("_timeWhenPushItem", "Ctc64", 0, 8)];
    private static byte[] Bytes(ulong value, int size) { byte[] b = new byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(b, value); return b[..size]; }
    private static RecordLists.Nested With(RecordLists.Nested row, params (string Name, object Value)[] fields)
    {
        var values = new Dictionary<string, object>(row.Values);
        foreach (var (name, value) in fields) values[name] = value;
        return row with { Values = values };
    }
    private RecordLists.Nested PlainRow(uint key, ulong quantity)
    {
        var item = Layout.Types[Layout.TypeIndex("ItemSaveData")];
        if (!PlainRowFields.All(w => item.Fields.Any(f => (f.Name, f.TypeName, f.Kind, f.Size) == w)) || !Layout.Types.Any(t => t.Name == "ItemSocketSaveData"))
            throw new InvalidDataException("Unsupported item record layout.");
        return new("ItemSaveData", new Dictionary<string, object>
        {
            ["_saveVersion"] = Bytes(1, 4), ["_itemKey"] = Bytes(key, 4), ["_stackCount"] = Bytes(quantity, 8), ["_endurance"] = Bytes(ushort.MaxValue, 2),
            ["_maxSocketCount"] = Bytes(5, 1), ["_socketSaveDataList"] = Enumerable.Range(0, 5).Select(_ => new RecordLists.Nested("ItemSocketSaveData", new Dictionary<string, object>())).ToArray(),
            ["_transferredItemKey"] = Bytes(key, 4), ["_maxChargeUseableCount"] = Bytes(1, 4), ["_chargedUseableCount"] = Bytes(1, 8)
        });
    }
    private RecordLists.Nested Copyable(SaveField record)
    {
        var value = Movable(record);
        return With(value with { Values = value.Values.Where(f => f.Key != "_isLocked").ToDictionary(f => f.Key, f => f.Value) }, ("_stackCount", Bytes(1, 8)));
    }

    private void AddRows(IReadOnlyList<(ushort Bag, RecordLists.Nested Row)> rows, IEnumerable<(int Start, int End, byte[] Value)> patches,
        IEnumerable<(int Start, int End, Func<int, byte[]> Encode)>? others = null, IEnumerable<string>? blocks = null, Action<byte[], ParcLayout, ulong[]>? verify = null)
    {
        var regions = patches.Select(p => (p.Start, p.End, (Func<int, byte[]>)(_ => p.Value))).Concat(others ?? []).ToList();
        ulong[] numbers = rows.Count == 0 ? [] : NewNumbers(rows.Count);
        int next = 0;
        foreach (var bag in rows.GroupBy(r => r.Bag))
            regions.AddRange(AppendRegions(bag.Key, bag.Select(r => With(r.Row, ("_itemNo", Bytes(numbers[next++], 8)))).ToArray()));
        var before = Items.Where(i => i.Source == ItemSource.Inventory).GroupBy(i => (i.Bag, i.Key)).ToDictionary(g => g.Key, g => g.Count());
        var added = rows.GroupBy(r => (r.Bag, Key: BinaryPrimitives.ReadUInt32LittleEndian((byte[])r.Row.Values["_itemKey"]))).ToDictionary(g => g.Key, g => g.Count());
        var patched = regions.Select(r => r.Item1).ToHashSet();
        string[] changed = Items.Where(i => patched.Contains(i.QuantityOffset)).Select(i => Inventory.ClassName(i.Source)).Append("InventorySaveData").Concat(blocks ?? []).Distinct().ToArray();
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        Transact(candidate, changed, (layout, items) =>
        {
            verify?.Invoke(candidate, layout, numbers);
            var inventory = items.Where(i => i.Source == ItemSource.Inventory).ToArray();
            var after = inventory.GroupBy(i => (i.Bag, i.Key)).ToDictionary(g => g.Key, g => g.Count());
            if (after.Keys.Union(before.Keys).Any(k => after.GetValueOrDefault(k) != before.GetValueOrDefault(k) + added.GetValueOrDefault(k)) ||
                numbers.Length > 0 && numbers.Any(n => inventory.Count(i => i.Number == n) != 1) ||
                added.Keys.Select(k => k.Bag).Distinct().Any(b => inventory.Where(i => i.Bag == b).GroupBy(i => i.Slot).Any(g => g.Count() > 1)))
                throw new InvalidDataException("New item verification failed.");
        });
    }

    // A bag that was never used holds no list at all.
    private (int Start, int End, Func<int, byte[]> Encode)[] AppendRegions(ushort bagKey, RecordLists.Nested[] rows)
    {
        var bag = Bag(bagKey) ?? throw new InvalidOperationException("This save does not have that bag yet.");
        var list = bag.ChildFields.Named("_itemList");
        var present = list.Present ? list.Elements("ItemSaveData") : [];
        var used = present.Select(SlotOf).ToHashSet();
        ulong[] slots = Enumerable.Range(0, ushort.MaxValue).Select(i => (ulong)i).Where(s => !used.Contains(s)).Take(rows.Length).ToArray();
        if (slots.Length != rows.Length) throw new InvalidOperationException("The bag does not have enough empty slots.");
        ulong pushed = (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var placed = rows.Select((row, i) => With(row, ("_slotNo", Bytes(slots[i], 2)), ("_timeWhenPushItem", Bytes(pushed, 8)))).ToArray();
        if (!list.Present) return ListRegions(bag, list, placed);
        if ((present.Length > 0 ? present[^1].EndOffset : list.StartOffset + ParcReader.ListHeaderSize) != list.EndOffset) throw new InvalidDataException("Item list does not end with its last row.");
        byte[] count = BitConverter.GetBytes(present.Length + rows.Length);
        return [(list.StartOffset + 1, list.StartOffset + 5, _ => count), (list.EndOffset, list.EndOffset, start => RowsBytes(placed, start))];
    }
    private byte[] RowsBytes(IReadOnlyList<RecordLists.Nested> rows, int start)
    {
        using var output = new MemoryStream();
        foreach (var row in rows) output.Write(RecordLists.ObjectBytes(Layout, row, checked(start + (int)output.Length)));
        return output.ToArray();
    }
}
