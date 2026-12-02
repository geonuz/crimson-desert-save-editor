using System.Buffers.Binary;

namespace CDSE.Core.Saves;

/// <summary>A tab of the housing book. Top tabs (furniture, decorations, lighting, outdoor, special) have no parent.</summary>
public sealed record FurnitureGroup(ushort Key, ushort Parent, Dictionary<string, string> Names);
/// <summary>A life stat furniture brings (hospitality, logging, smithing ...), named as the game names its skill.</summary>
public sealed record FurnitureStat(uint Key, Dictionary<string, string> Names);
/// <summary>
/// A part the housing book lists (FurnitureCatalogBuilder): the item it is picked up as, its tab, what placing one costs in
/// camp currencies (item key, amount) and the life stats it brings (stat key, value). Base parts exist without the DLC.
/// </summary>
public sealed record FurnitureEntry(ushort Key, uint Item, ushort Group, bool Base, ulong[][] Cost, uint[][]? Stats)
{
    public uint Stat(uint key) => Stats?.FirstOrDefault(s => s[0] == key)?[1] ?? 0;
}
public sealed record FurnitureCatalog(FurnitureGroup[] Groups, FurnitureStat[] Stats, FurnitureEntry[] Furniture)
{
    public static FurnitureCatalog Shared { get; } = Embedded.Load<FurnitureCatalog>("Furniture.json");
    public static string Name(Dictionary<string, string> names, string language) => names.GetValueOrDefault(language) ?? names.GetValueOrDefault("en") ?? "";
    public FurnitureGroup? Group(ushort key) => Groups.FirstOrDefault(g => g.Key == key);
}

/// <summary>Registered: in the housing book, so the game places it for camp currencies as often as wanted.</summary>
public sealed record FurnitureState(FurnitureEntry Entry, bool Registered);

public sealed partial class SaveDocument
{
    // 2.06 added the housing book: the parts registered for placing by cost, in the order they were registered.
    private const string FurnitureList = "_registeredHousingObjectCostPlacementKeyList";

    /// <summary>False for saves written before 2.06, which have no housing book.</summary>
    // The schema answers it, so the housing tab asks on every click without reading the block.
    public bool HasFurnitureBook => HasFurnitureList(Layout);

    private static bool HasFurnitureList(ParcLayout layout)
        => layout.Blocks.Any(b => b.Name == MiscBlock) && layout.Types.Any(t => t.Name == MiscBlock && t.Fields.Any(f => f.Name == FurnitureList));
    private static SaveField? FurnitureField(byte[] raw, ParcLayout layout)
        => HasFurnitureList(layout) ? SaveRecords.Read(raw, layout, MiscBlock).Fields.Named(FurnitureList) : null;

    private static ushort[] FurnitureKeys(byte[] raw, SaveField field)
    {
        if (field.MetaKind != 3 || field.MetaSize != 2 || field.TypeName != "HousingObjectKey") throw new InvalidDataException("Unsupported housing book list.");
        if (!field.Present) return [];
        int count = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(field.StartOffset + 1));
        if (count < 0 || field.EndOffset - field.StartOffset != 5 + 2L * count) throw new InvalidDataException("Invalid housing book list.");
        return Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(field.StartOffset + 5 + 2 * i))).ToArray();
    }

    /// <summary>Every part the housing book lists (base parts only while the DLC is hidden), in the game's tab order.</summary>
    public FurnitureState[] ReadFurniture()
    {
        var registered = FurnitureField(blob, Layout) is { } field ? FurnitureKeys(blob, field).ToHashSet() : [];
        return FurnitureCatalog.Shared.Furniture.Where(e => e.Base || !DlcContent.Hidden).Select(e => new FurnitureState(e, registered.Contains(e.Key))).ToArray();
    }

    /// <summary>
    /// Registers the unregistered ones of <paramref name="keys"/> in the housing book, after the ones already there, the way the
    /// game appends a part the player registers. The items are not needed and stay where they are.
    /// </summary>
    public FurnitureState[] RegisterFurniture(IEnumerable<ushort> keys)
    {
        var field = FurnitureField(blob, Layout) ?? throw new InvalidOperationException("This save has no housing book; save it in game version 2.06 or later first.");
        var known = FurnitureCatalog.Shared.Furniture.ToDictionary(e => e.Key);
        var chosen = keys.Distinct().Select(k => known.TryGetValue(k, out var e) ? e : throw new InvalidOperationException($"Housing part {k} is not in the housing book.")).ToArray();
        DlcContent.Refuse(chosen.Any(e => !e.Base));
        ushort[] before = FurnitureKeys(blob, field);
        ushort[] after = [.. before, .. chosen.Select(e => e.Key).Where(k => !before.Contains(k))];
        if (after.Length == before.Length) return ReadFurniture();

        byte[] list = new byte[5 + 2 * after.Length];
        BinaryPrimitives.WriteInt32LittleEndian(list.AsSpan(1), after.Length);
        for (int i = 0; i < after.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(list.AsSpan(5 + 2 * i), after[i]);
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)> { (field.StartOffset, field.EndOffset, _ => list) };
        // An absent list (a save that has never registered anything) also needs its presence bit.
        if (!field.Present)
        {
            int bit = Layout.Blocks.Single(b => b.Name == MiscBlock).Offset + 2 + field.FieldIndex / 8;
            regions.Add((bit, bit + 1, _ => [(byte)(blob[bit] | (1 << (field.FieldIndex % 8)))]));
        }
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        Transact(candidate, [MiscBlock], (written, _) =>
        {
            if (FurnitureField(candidate, written) is not { } back || !FurnitureKeys(candidate, back).SequenceEqual(after))
                throw new InvalidDataException("Housing book verification failed.");
        });
        return ReadFurniture();
    }
}
