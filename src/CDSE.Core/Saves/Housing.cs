using System.Buffers.Binary;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    private const string HouseBlock = "CustomHouseSaveData";
    private const string HouseRows = "_customHouseElementSaveDataList";
    private const string HouseOwner = "_ownerGamePlayTriggerInfoKey";
    // system_boundingbox_cube256 (28 x 20 x 24 m), in half meters about the plot origin.
    internal const int BoxHalfX = 28, BoxHalfZ = 24;
    internal const int BoxMargin = 1;

    private static SaveField? HouseRow(byte[] raw, ParcLayout layout, uint plot)
    {
        if (!layout.Has(HouseBlock)) return null;
        var rows = SaveRecords.Read(raw, layout, HouseBlock).Fields.Named(HouseRows);
        var found = rows.Present ? rows.ListElements.Where(e => e.ChildFields.Named(HouseOwner).Scalar(raw, "GamePlayTriggerInfoKey", 4) == plot).ToArray() : [];
        return found.Length switch { 0 => null, 1 => found[0], _ => throw new InvalidDataException("A plot has two house rows.") };
    }

    public HousingPlot[] ReadHousing(SharedReads? shared = null)
    {
        var owned = new Dictionary<uint, ushort>();
        var houses = HouseList(blob, Layout);
        if (houses is not null)
            foreach (var h in houses.ListElements)
            {
                var c = h.ChildFields;
                owned[(uint)c.Named("_gamePlayTriggerInfoKey").Scalar(blob, "GamePlayTriggerInfoKey", 4)] =
                    (ushort)c.Named("_houseKey").ScalarOrZero(blob, "HouseKey", 2);
            }
        var built = new Dictionary<uint, HouseCounts>();
        var tabs = new Dictionary<uint, (ushort, int)[]>();
        if (Layout.Has(HouseBlock) && SaveRecords.Read(blob, Layout, HouseBlock).Fields.Named(HouseRows) is { Present: true } rows)
            foreach (var row in rows.ListElements)
            {
                uint plot = (uint)row.ChildFields.Named(HouseOwner).Scalar(blob, "GamePlayTriggerInfoKey", 4);
                (built[plot], tabs[plot]) = CountHouseRow(blob, row);
            }
        var sites = houses is null || DlcContent.Hidden ? [] : HousingPlotInfo.All.Where(p => p.Variable != 0).Select(p => p.Key);
        var keys = owned.Keys.Union(built.Keys).Union(sites).OrderBy(k => Array.FindIndex(HousingPlotInfo.All, p => p.Key == k) is >= 0 and var i ? i : int.MaxValue).ThenBy(k => k);
        var placed = owned.Keys.Any(k => !built.ContainsKey(k)) ? PlacedOnPlots(blob, Layout, FieldObjects(shared) ?? FieldObjects(blob, Layout)) : [];
        return keys.Select(k => new HousingPlot(HousingPlotInfo.Find(k), owned.ContainsKey(k), owned.TryGetValue(k, out var house) ? house : null,
            built.ContainsKey(k), built.GetValueOrDefault(k) ?? new(0, 0, 0, 0, 0, 0, 0, 0), placed.GetValueOrDefault(k).Placed, placed.GetValueOrDefault(k).Held) { Tabs = tabs.GetValueOrDefault(k) ?? [] }).ToArray();
    }

    private static readonly Lazy<(Dictionary<int, ushort> TopByPart, ushort[] Order)> FurnitureTabs = new(() =>
    {
        var catalog = FurnitureCatalog.Shared;
        var top = new Dictionary<int, ushort>(catalog.Furniture.Length);
        foreach (var entry in catalog.Furniture)
        {
            var group = catalog.Group(entry.Group);
            while (group is { Parent: not 0 }) group = catalog.Group(group.Parent);
            top[entry.Key] = group?.Key ?? 0;
        }
        return (top, [.. catalog.Groups.Where(g => g.Parent == 0).Select(g => g.Key), 0]);
    });

    // Counted from the field tree: converting the row to JSON first is slow.
    internal static (HouseCounts Counts, (ushort Tab, int Count)[] Tabs) CountHouseRow(byte[] raw, SaveField row)
    {
        static SaveField? Field(SaveField o, string name) => o.ChildFields.FirstOrDefault(c => c.Name == name);
        static SaveField[] List(SaveField o, string name) => Field(o, name) is { Present: true } f ? f.ListElements : [];
        static int UInt(byte[] data, SaveField o, string name) => Field(o, name) is { Present: true, MetaKind: 0 or 2 } f ? (f.EndOffset - f.StartOffset) switch
        {
            1 => data[f.StartOffset],
            2 => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(f.StartOffset)),
            4 => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(f.StartOffset)),
            _ => 0,
        } : 0;
        static int NonZeroCells(byte[] data, SaveField grid)
        {
            if (Field(grid, "_placedHousingObjectKeyList") is not { Present: true, MetaKind: 3, MetaSize: > 0 } f) return 0;
            var bytes = data.AsSpan(f.StartOffset, f.EndOffset - f.StartOffset);
            if (bytes.Length < 5 || bytes[0] != 0) throw new InvalidDataException("Unsupported array field.");
            int count = BinaryPrimitives.ReadInt32LittleEndian(bytes[1..]);
            if (5L + (long)count * f.MetaSize != bytes.Length) throw new InvalidDataException("Array field size mismatch.");
            int filled = 0;
            for (int i = 0; i < count; i++)
                if (bytes.Slice(5 + i * f.MetaSize, f.MetaSize).ContainsAnyExcept((byte)0)) filled++;
            return filled;
        }

        var parts = List(row, "_housingObjectSaveDataList");
        var fences = List(row, "_fenceHousingObjectSaveDataList");
        var roofs = List(row, "_roofHousingObjectSaveDataList");
        var stairs = List(row, "_stairHousingObjectSaveDataList");
        var curved = List(row, "_curvedWallHousingObjectSaveDataList");
        var holes = List(row, "_customHouseHoleAnchorSaveDataList");
        var rooms = List(row, "_customHouseRoomSaveDataList");
        var grids = List(row, "_housingPlacedPathSubGridSaveDataList");

        int tiles = 0;
        foreach (var grid in grids) tiles += NonZeroCells(raw, grid);
        int moldings = 0;
        foreach (var room in rooms) moldings += List(room, "_moldingHousingObjectSaveDataList").Length;

        var (topByPart, order) = FurnitureTabs.Value;
        var tabCounts = new Dictionary<ushort, int>();
        int decorations = 0, newer = 0;
        foreach (var part in parts)
        {
            int key = UInt(raw, part, "_housingObjectKey");
            if (key > LastHousingObject) newer++;
            if (UInt(raw, part, "_placementType") == 0)
            {
                decorations++;
                ushort tab = topByPart.GetValueOrDefault(key);
                tabCounts[tab] = tabCounts.GetValueOrDefault(tab) + 1;
            }
        }
        foreach (var list in new[] { fences, roofs, stairs })
            foreach (var item in list)
            {
                var part = Field(item, "_housingObjectSaveData") is { Present: true } nested ? nested : item;
                if (UInt(raw, part, "_housingObjectKey") > LastHousingObject) newer++;
            }

        var counts = new HouseCounts(parts.Length, fences.Length, roofs.Length, stairs.Length, curved.Length, holes.Length, rooms.Length, tiles, decorations, newer, moldings);
        var tabs = order.Where(tabCounts.ContainsKey).Select(t => (t, tabCounts[t])).ToArray();
        return (counts, tabs);
    }

    // FieldGimmickSaveData rows name their plot; HousingPlacedPathSaveData holds path tiles outside a house row (2.04).
    private static Dictionary<uint, (int Placed, int Held)> PlacedOnPlots(byte[] raw, ParcLayout layout, SaveObject[] field)
    {
        var placed = new Dictionary<uint, int>();
        void Count(SaveField f, string name, string type)
        {
            if (f.Name == name && f.Present && f.MetaKind == 0 && f.MetaSize == 4 && f.TypeName == type)
                placed[(uint)f.Scalar(raw, type, 4)] = placed.GetValueOrDefault((uint)f.Scalar(raw, type, 4)) + 1;
            foreach (var c in f.ChildFields) Count(c, name, type);
            foreach (var e in f.ListElements) Count(e, name, type);
        }
        foreach (var (block, name) in new[] { (FieldBlock, PlacedTrigger), ("HousingPlacedPathSaveData", "_placedGamePlayTriggerInfoKey") })
            if (layout.Has(block))
                foreach (var o in block == FieldBlock ? field : SaveRecords.ReadObjects(raw, layout, block))
                    foreach (var f in o.Fields) Count(f, name, "GamePlayTriggerInfoKey");
        var fromCatalog = GimmickLists(raw, field).SelectMany(l => l.List.ListElements).Where(r => PlacedItemNumber(raw, r) == ulong.MaxValue)
            .Select(r => RowTrigger(raw, r)).OfType<uint>().CountBy(t => t).ToDictionary();
        return placed.ToDictionary(p => p.Key, p => (p.Value, p.Value - fromCatalog.GetValueOrDefault(p.Key)));
    }

    // Decorations, fences and path tiles may reach the yard.
    internal static int CountBeyondBox(JsonObject house)
    {
        int count = 0;
        static bool Outside(JsonObject part)
        {
            int[] min = Ints(part, "_minLocalIndex", 3), max = Ints(part, "_maxLocalIndex", 3);
            const int x = BoxHalfX + BoxMargin, z = BoxHalfZ + BoxMargin;
            return min[0] < -x || max[0] > x || min[2] < -z || max[2] > z;
        }
        foreach (var (list, nested) in new[] { ("_housingObjectSaveDataList", false), ("_roofHousingObjectSaveDataList", true), ("_stairHousingObjectSaveDataList", true), ("_curvedWallHousingObjectSaveDataList", true) })
            if (house[list] is JsonArray rows)
                foreach (var r in rows.OfType<JsonObject>())
                {
                    var part = nested ? r["_housingObjectSaveData"] as JsonObject : r;
                    if (part is null) continue;
                    if (!nested && IsDecoration(part)) continue;
                    if (Outside(part)) count++;
                }
        return count;
    }

    private static bool IsDecoration(JsonObject objectRow) => OptionalInt(objectRow, "_placementType") == 0;

    internal static HouseCounts CountHouse(JsonObject house)
    {
        int N(string name) => house[name] is JsonArray a ? a.Count : 0;
        int tiles = house["_housingPlacedPathSubGridSaveDataList"] is JsonArray grids
            ? grids.OfType<JsonObject>().Sum(g => g["_placedHousingObjectKeyList"] is JsonArray k ? k.Count(v => v?.ToJsonString() != "0") : 0) : 0;
        int decorations = house["_housingObjectSaveDataList"] is JsonArray parts
            ? parts.OfType<JsonObject>().Count(IsDecoration) : 0;
        int moldings = house["_customHouseRoomSaveDataList"] is JsonArray rooms
            ? rooms.OfType<JsonObject>().Sum(r => r["_moldingHousingObjectSaveDataList"] is JsonArray m ? m.Count : 0) : 0;
        int newer = new[] { "_housingObjectSaveDataList", "_fenceHousingObjectSaveDataList", "_roofHousingObjectSaveDataList", "_stairHousingObjectSaveDataList" }
            .SelectMany(list => (house[list] as JsonArray ?? []).OfType<JsonObject>()).Count(r => OptionalInt(r["_housingObjectSaveData"] as JsonObject ?? r, "_housingObjectKey") > LastHousingObject);
        return new(N("_housingObjectSaveDataList"), N("_fenceHousingObjectSaveDataList"), N("_roofHousingObjectSaveDataList"), N("_stairHousingObjectSaveDataList"),
            N("_curvedWallHousingObjectSaveDataList"), N("_customHouseHoleAnchorSaveDataList"), N("_customHouseRoomSaveDataList"), tiles, decorations, newer, moldings);
    }
}
