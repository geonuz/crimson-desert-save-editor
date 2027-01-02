using System.Buffers.Binary;
using System.IO;
using System.Text;
using CDSE.Core.Saves;

namespace CDSE.Tests;

// Writes a PARC stream with real addresses, so a test can state a layout byte by byte.
internal sealed class BlobWriter
{
    private readonly MemoryStream stream = new();
    private readonly BinaryWriter writer;
    private readonly int tableStart;
    private readonly int[] blockTypes;
    private readonly List<int> starts = [];

    public BlobWriter(int blockType, params (string Name, (string Name, string Type, ushort Kind, ushort Size)[] Fields)[] types) : this([blockType], types) { }

    public BlobWriter(int[] blockTypes, params (string Name, (string Name, string Type, ushort Kind, ushort Size)[] Fields)[] types)
    {
        this.blockTypes = blockTypes;
        writer = new(stream);
        writer.Write(new byte[14]);
        writer.Write((ushort)0); writer.Write((ushort)0); writer.Write((ushort)types.Length);
        for (int i = 0; i < types.Length; i++)
        {
            Text(types[i].Name);
            writer.Write((ushort)types[i].Fields.Length);
            foreach (var (name, type, kind, size) in types[i].Fields)
            {
                Text(name); Text(type);
                writer.Write(kind); writer.Write(size); writer.Write(0u);
            }
        }
        SchemaEnd = (int)stream.Position;
        writer.Write(0u); writer.Write((uint)blockTypes.Length);
        tableStart = (int)stream.Position;
        writer.Write(new byte[4 + 20 * blockTypes.Length]);
    }

    public int SchemaEnd { get; }
    public int Position => (int)stream.Position;
    private void Text(string value) { writer.Write(value.Length); writer.Write(Encoding.ASCII.GetBytes(value)); }
    public BlobWriter Bytes(params byte[] value) { writer.Write(value); return this; }
    public BlobWriter U16(ushort value) { writer.Write(value); return this; }
    public BlobWriter U32(uint value) { writer.Write(value); return this; }
    public BlobWriter U64(ulong value) { writer.Write(value); return this; }

    public BlobWriter Block(byte[] mask, Action fields)
    {
        starts.Add(Position);
        writer.Write((ushort)mask.Length); writer.Write(mask); writer.Write(0u);
        fields();
        return this;
    }

    public BlobWriter Object(ushort type, byte[] mask, Action fields, ulong id = ulong.MaxValue)
    {
        writer.Write((ushort)mask.Length); writer.Write(mask); writer.Write(type); writer.Write((byte)0); writer.Write(id);
        uint payload = (uint)stream.Position + 4;
        writer.Write(payload); writer.Write(0u);
        fields();
        writer.Write((uint)stream.Position - payload);
        return this;
    }

    public BlobWriter List(int count, uint nextId = 0)
    {
        writer.Write((byte)0); writer.Write(count); writer.Write((byte)0); writer.Write(nextId); writer.Write(0ul);
        return this;
    }

    public byte[] Finish()
    {
        byte[] blob = stream.ToArray();
        int end = blob.Length, first = tableStart + 4 + 20 * blockTypes.Length;
        // A one-block stream may state its block's bytes without Block; it starts right after the table.
        int[] begin = blockTypes.Length == 1 ? [first] : starts.Count == blockTypes.Length ? starts.ToArray()
            : throw new InvalidOperationException($"Wrote {starts.Count} of {blockTypes.Length} blocks.");
        BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(tableStart), end);
        for (int i = 0; i < begin.Length; i++)
        {
            int entry = tableStart + 4 + 20 * i;
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(entry), blockTypes[i]);
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(entry + 12), begin[i]);
            BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(entry + 16), (i + 1 < begin.Length ? begin[i + 1] : end) - begin[i]);
        }
        return blob;
    }
}

// The smallest save SaveDocument opens and edits items in. Every page beyond the items fails to read on it.
internal static class SyntheticSave
{
    internal const uint Stone = 1002785, Sword = 1004316; // Stacks to 50 / one per stack.
    internal const ushort InventoryBag = 2;
    internal const ulong FirstNumber = 5000;

    // Types by index; MissionStateData rows can be written without the marker of their absent array (damaged).
    private static readonly (string, (string, string, ushort, ushort)[])[] Types =
    [
        ("InventorySaveData", [("_inventorylist", "InventoryElementSaveData", 6, 0)]),
        ("InventoryElementSaveData", [("_inventoryKey", "InventoryKey", 0, 2), ("_varyExpandSlotCount", "TInventorySlotNo", 0, 2), ("_itemList", "ItemSaveData", 6, 0)]),
        ("ItemSaveData",
        [
            ("_saveVersion", "uint32", 0, 4), ("_itemNo", "ItemNo", 0, 8), ("_itemKey", "ItemKey", 0, 4), ("_slotNo", "TItemSlotNo", 0, 2),
            ("_stackCount", "TStackCount", 0, 8), ("_endurance", "TEndurance", 0, 2), ("_maxSocketCount", "TSocketSlotNo", 0, 1),
            ("_socketSaveDataList", "ReflectObject", 6, 0), ("_transferredItemKey", "ItemKey", 0, 4), ("_maxChargeUseableCount", "uint32", 0, 4),
            ("_chargedUseableCount", "TickCount64", 0, 8), ("_timeWhenPushItem", "Ctc64", 0, 8), ("_enchantLevel", "TEnchantLevel", 0, 2),
            ("_validSocketCount", "TSocketSlotNo", 0, 1), ("_sharpness", "TEndurance", 0, 2), ("_itemDyeDataList", "ItemDyeData", 6, 0),
            ("_averagePrice", "uint64", 0, 8), ("_characterConversionData", "CharacterConversionData", 4, 0),
            ("_dropResultSubSaveItemList", "ItemSaveData", 6, 0), ("_isLocked", "bool", 0, 1)
        ]),
        ("ItemSocketSaveData", [("_itemKey", "ItemKey", 0, 4), ("_currentEndurance", "TEndurance", 0, 2)]),
        ("EquipmentSaveData", [("_list", "EquipSlotElementSaveData", 6, 0)]),
        ("StoreSaveData", [("_storeDataList", "StoreDataSaveData", 6, 0)]),
        ("MercenaryClanSaveData", [("_mercenaryDataList", "MercenarySaveData", 6, 0)]),
        ("MissionSaveData", [("_list", "MissionStateData", 6, 0)]),
        ("MissionStateData", [("_key", "MissionKey", 0, 4), ("_state", "QuestStateType", 2, 1), ("_tags", "StringInfoKey", 3, 4), ("_alarm", "bool", 0, 1)]),
    ];

    internal static BlobWriter InventoryWriter(bool withMovedItems = false)
    {
        int[] blocks = [0, 4, 5, 6, 7];
        if (!withMovedItems) return new BlobWriter(blocks, Types);
        return new BlobWriter(blocks, [
            ("InventorySaveData", [("_inventorylist", "InventoryElementSaveData", 6, 0), ("_inventoryChangedItemDataList", "InventorySaveData_InventoryChangedItemData", 6, 0)]),
            .. Types[1..],
            ("InventorySaveData_InventoryChangedItemData", [("_itemKey", "ItemKey", 0, 4), ("_changedInventoryKey", "InventoryKey", 0, 2)])
        ]);
    }

    // The clan and what the barbershop did: to the first character in a block of its own, to the others with their row. Someone in the clan never went.
    internal static byte[] Faces(byte[] own, uint other, byte[] others)
    {
        const ushort clanRow = 9, face = 10;
        var blob = new BlobWriter([0, 4, 5, 6, 7, face], [.. Types,
            ("MercenarySaveData", [("_mercenaryNo", "MercenaryNo", 0, 8), ("_equipItemList", "ItemSaveData", 6, 0), ("_inventoryItemList", "ItemSaveData", 6, 0), ("_mercenaryName", "string", 1, 1),
                ("_characterKey", "CharacterKey", 0, 4), ("_customizationSaveData", "CustomizationSaveData", 5, 0)]),
            ("CustomizationSaveData", [("_meshData", "uint8", 3, 1), ("_decorationData", "uint8", 3, 1)])]);
        void Values(byte[] values) => blob.Bytes(0).U32((uint)values.Length).Bytes(values);
        foreach (int _ in new[] { 0, 4, 5 }) blob.Block([1], () => blob.List(0));
        blob.Block([1], () =>
        {
            blob.List(2);
            blob.Object(clanRow, [0b11_0001], () => { blob.U64(1).Bytes(1, 1).U32(other).Bytes(1); blob.Object(face, [0b11], () => { Values(others); Values(own); }); });
            blob.Object(clanRow, [0b01_0001], () => blob.U64(2).Bytes(1, 1).U32(other + 1));
        });
        blob.Block([1], () => blob.List(0));
        // Without models: the marker of an absent array.
        blob.Block([0b10], () => { blob.Bytes(1); Values(own); });
        return blob.Finish();
    }

    /// <summary>Two workers of one kind, numbers 1 and 2; only the second is assigned to a workplace.</summary>
    internal static byte[] Workers(uint key)
    {
        const ushort row = 9;
        var blob = new BlobWriter([0, 4, 5, 6, 7], [.. Types,
            ("MercenarySaveData", [("_mercenaryNo", "MercenaryNo", 0, 8), ("_equipItemList", "ItemSaveData", 6, 0), ("_inventoryItemList", "ItemSaveData", 6, 0), ("_mercenaryName", "staticstringA", 1, 1),
                ("_characterKey", "CharacterKey", 0, 4), ("_workPlaceFactionNodeKey", "FactionNodeKey", 0, 4)])]);
        foreach (int _ in new[] { 0, 4, 5 }) blob.Block([1], () => blob.List(0));
        blob.Block([1], () =>
        {
            blob.List(2);
            blob.Object(row, [0b01_0001], () => blob.U64(1).Bytes(1, 1).U32(key));
            blob.Object(row, [0b11_0001], () => blob.U64(2).Bytes(1, 1).U32(key).U32(77));
        });
        blob.Block([1], () => blob.List(0));
        return blob.Finish();
    }

    internal static byte[] Header(ushort version = 2)
    {
        byte[] header = new byte[128];
        "SAVE"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), version);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), 0x80);
        return header;
    }

    /// <summary>damagedMissions writes the one mission row the way released versions broke it.</summary>
    internal static byte[] Blob((uint Key, ulong Quantity)[] rows, ushort? expand = null, bool damagedMissions = false)
    {
        var blob = InventoryWriter();
        blob.Block([1], () =>
        {
            blob.List(1);
            blob.Object(1, [(byte)(expand is null ? 0b101 : 0b111)], () =>
            {
                blob.U16(InventoryBag);
                if (expand is { } slots) blob.U16(slots);
                blob.List(rows.Length);
                for (int i = 0; i < rows.Length; i++)
                {
                    var (key, quantity) = rows[i];
                    // Present: version, number, key, slot, stack, endurance and an empty socket list. Absent lists keep their 01 marker.
                    blob.Object(2, [0b1011_1111, 0, 0], () =>
                    {
                        blob.U32(1).U64(FirstNumber + (ulong)i).U32(key).U16((ushort)i).U64(quantity).U16(ushort.MaxValue);
                        blob.List(0);
                        blob.Bytes(1).Bytes(1);
                    });
                }
            });
        });
        foreach (int _ in new[] { 4, 5, 6 }) blob.Block([1], () => blob.List(0));
        blob.Block([1], () =>
        {
            blob.List(1);
            if (damagedMissions) blob.Object(8, [0b0011], () => blob.U32(77).Bytes(5));
            else blob.Object(8, [0b1011], () => blob.U32(77).Bytes(5, 1, 0));
        });
        return blob.Finish();
    }

    internal static byte[] Encoded(params (uint Key, ulong Quantity)[] rows) => SaveContainer.Encode(Header(), Blob(rows));

    internal static string Write(TempFolder temp, params (uint Key, ulong Quantity)[] rows) => Write(temp, "synthetic.save", rows);
    internal static string Write(TempFolder temp, string name, params (uint Key, ulong Quantity)[] rows)
    {
        string path = temp.Named(name);
        File.WriteAllBytes(path, Encoded(rows));
        return path;
    }

    internal static SaveDocument Open(TempFolder temp, params (uint Key, ulong Quantity)[] rows) => SaveDocument.Open(Write(temp, rows));
}
