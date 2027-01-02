using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

/// <summary>The shop's field gimmick rows and those of their parts. Positions are the world's, so a layout fits only its own shop.</summary>
public sealed record ShopLayout(ushort Shop, uint Trigger, uint Field, string? GameVersion, JsonArray Rows, IReadOnlyList<ParcType> Types)
{
    public int Decorations => Rows.OfType<JsonObject>().Count(r => r.ContainsKey(SaveDocument.PlacedTrigger));
    public int Items => SaveDocument.ItemNumbers(Rows).Count(n => n.TryGetValue<ulong>(out ulong v) && v != ulong.MaxValue);
}

public sealed partial class SaveDocument
{
    private const string FieldBlock = "FieldSaveData", GimmickList = "_fieldGimmickSaveDataList", GimmickKey = "_fieldGimmickSaveDataKey";
    internal const string PlacedTrigger = "_housingPlacedGamePlayTriggerInfoKey";
    private const string GimmickKeyType = "FieldGimmickSaveDataKey", LastGimmickKey = "_lastFieldGimmickSaveDataKey";

    private static uint RowKey(byte[] raw, SaveField row) => (uint)row.ChildFields.Named(GimmickKey).Scalar(raw, GimmickKeyType, 4);
    private static uint? RowTrigger(byte[] raw, SaveField row) =>
        row.ChildFields.FirstOrDefault(c => c.Name == PlacedTrigger) is { Present: true, MetaKind: 0, MetaSize: 4 } t ? (uint)t.Scalar(raw, t.TypeName, 4) : null;

    private static IEnumerable<uint> KeyReferences(byte[] raw, SaveField field)
    {
        if (!field.Present) yield break;
        if (field.TypeName == GimmickKeyType && field.MetaKind == 0) yield return (uint)field.Scalar(raw, GimmickKeyType, 4);
        if (field.TypeName == GimmickKeyType && field.MetaKind == 3)
            foreach (uint key in MemoryMarshal.Cast<byte, uint>(RecordLists.Elements(raw, field, GimmickKeyType, 4)).ToArray()) yield return key;
        foreach (var child in field.ChildFields) foreach (uint key in KeyReferences(raw, child)) yield return key;
        foreach (var element in field.ListElements) foreach (uint key in KeyReferences(raw, element)) yield return key;
    }

    private static (uint Field, SaveField List)[] GimmickLists(byte[] raw, ParcLayout layout) => GimmickLists(raw, FieldObjects(raw, layout));
    private static (uint Field, SaveField List)[] GimmickLists(byte[] raw, SaveObject[] field) => field
        .Select(o => (Field: (uint)o.Fields.Named("_fieldInfoKey").ScalarOrZero(raw, "FieldInfoKey", 4), List: o.Fields.Named(GimmickList)))
        .Where(p => p.List.Present).ToArray();
    private static SaveObject[] FieldObjects(byte[] raw, ParcLayout layout) =>
        layout.Has(FieldBlock) ? SaveRecords.ReadObjects(raw, layout, FieldBlock) : [];
    private SaveObject[]? FieldObjects(SharedReads? shared) => shared?.Objects(this, FieldBlock, FieldObjects);

    public sealed class SharedReads
    {
        private readonly Dictionary<string, SaveObject[]> blocks = [];
        private SaveDocument? document;
        private Guid snapshot;
        internal SaveObject[] Objects(SaveDocument from, string name, Func<byte[], ParcLayout, SaveObject[]> read)
        {
            if (!ReferenceEquals(document, from) || snapshot != from.snapshot) { blocks.Clear(); (document, snapshot) = (from, from.snapshot); }
            return blocks.TryGetValue(name, out var found) ? found : blocks[name] = read(from.blob, from.Layout);
        }
    }

    private static IEnumerable<ulong> PlacedItemNumbers(byte[] raw, ParcLayout layout) => GimmickLists(raw, layout)
        .SelectMany(l => l.List.ListElements).Where(r => RowTrigger(raw, r) is not null)
        .Select(r => PlacedItemNumber(raw, r) ?? ulong.MaxValue);
    private static ulong? PlacedItemNumber(byte[] raw, SaveField row) =>
        row.ChildFields.FirstOrDefault(c => c.Name == "_item") is { Present: true } item && item.ChildFields.FirstOrDefault(c => c.Name == "_itemNo") is { Present: true, MetaSize: 8 } n
            ? n.Scalar(raw, n.TypeName, 8) : null;

    private static Dictionary<uint, int> Decorations(byte[] raw, ParcLayout layout, SaveObject[]? field = null)
    {
        var counts = new Dictionary<uint, int>();
        foreach (var (_, list) in GimmickLists(raw, field ?? FieldObjects(raw, layout)))
            foreach (var row in list.ListElements)
                if (RowTrigger(raw, row) is uint trigger) counts[trigger] = counts.GetValueOrDefault(trigger) + 1;
        return counts;
    }

    // The rows naming the trigger and every row they name. Nothing outside names them, which the edit checks.
    private static (uint Field, SaveField List, SaveField[] Rows)? PlacedRows(byte[] raw, (uint Field, SaveField List)[] lists, uint trigger)
    {
        var holding = lists.Where(l => l.List.ListElements.Any(r => RowTrigger(raw, r) == trigger)).ToArray();
        if (holding.Length == 0) return null;
        if (holding.Length > 1) throw new InvalidDataException("A shop's decorations are kept in two fields.");
        var (field, list) = holding[0];
        var rows = list.ListElements.ToDictionary(r => RowKey(raw, r));
        var references = rows.ToDictionary(p => p.Key, p => p.Value.ChildFields.Where(c => c.Name != GimmickKey).SelectMany(c => KeyReferences(raw, c)).ToArray());
        var set = rows.Where(p => RowTrigger(raw, p.Value) == trigger).Select(p => p.Key).ToHashSet();
        var queue = new Queue<uint>(set);
        while (queue.Count > 0)
            foreach (uint key in references[queue.Dequeue()])
                if (!rows.ContainsKey(key)) throw new InvalidDataException("A shop decoration names a missing part.");
                else if (set.Add(key)) queue.Enqueue(key);
        if (references.Any(p => !set.Contains(p.Key) && p.Value.Any(set.Contains))) throw new InvalidDataException("Another record names a shop decoration.");
        return (field, list, list.ListElements.Where(r => set.Contains(RowKey(raw, r))).ToArray());
    }

    private static ShopInfo DecoratedShop(ushort shop) =>
        ShopCatalog.Shared.Shops.FirstOrDefault(s => s.Key == shop && s.Trigger != 0) ?? throw new InvalidOperationException("This shop cannot be decorated.");

    public ShopLayout ExportShop(ushort shop)
    {
        var info = DecoratedShop(shop);
        var (field, _, rows) = PlacedRows(blob, GimmickLists(blob, Layout), info.Trigger) ?? throw new InvalidOperationException("Nothing is placed in this shop.");
        var json = new JsonArray(rows.Select(r => (JsonNode)GimmickJson(blob, r)).ToArray());
        json = (JsonArray)JsonNode.Parse(json.ToJsonString())!;
        // What is written back must give the same bytes, or the writer misunderstands a row.
        if (!rows.Zip(json).All(p => GimmickBytes(Layout, (JsonObject)p.Second!, p.First.StartOffset).AsSpan().SequenceEqual(blob.AsSpan(p.First.StartOffset, p.First.EndOffset - p.First.StartOffset))))
            throw new InvalidDataException("A shop decoration does not round-trip.");
        var types = UsedTypes(json).Select(t => Layout.Types[Layout.TypeIndex(t)]).ToArray();
        return new(shop, info.Trigger, field, GameVersionText(SavedGameVersion(blob, Layout)), json, types);
    }

    /// <summary>Rows take keys after _lastFieldGimmickSaveDataKey and become housing book placements, whose items have no number.</summary>
    public ShopState[] ImportShop(ushort shop, ShopLayout layout)
    {
        var info = DecoratedShop(shop);
        if (layout.Trigger != info.Trigger || layout.Shop != shop) throw new InvalidOperationException("This file holds another shop's decorations.");
        var lists = GimmickLists(blob, Layout);
        var existing = PlacedRows(blob, lists, info.Trigger);
        var target = existing is { } e ? (e.Field, e.List) : lists.FirstOrDefault(l => l.Field == layout.Field);
        if (target.List is null || target.Field != layout.Field) throw new InvalidOperationException("This save keeps the shop elsewhere.");
        foreach (string name in UsedTypes(layout.Rows))
        {
            var mine = Layout.Types.FirstOrDefault(t => t.Name == name);
            var theirs = layout.Types.FirstOrDefault(t => t.Name == name);
            if (mine is null || theirs is not null && !SameType(mine, theirs)) throw new InvalidDataException($"This save does not hold {name} as the file does.");
        }
        var keyFields = KeyFields(Layout);
        CheckShopRows(layout, keyFields);
        var misc = SaveRecords.Read(blob, Layout, MiscBlock).Fields.Named(LastGimmickKey);
        if (misc is not { Present: true, MetaKind: 0, MetaSize: 4 }) throw new InvalidDataException("This save has no gimmick counter.");
        uint last = (uint)misc.Scalar(blob, misc.TypeName, 4);
        uint used = lists.SelectMany(l => l.List.ListElements).Select(r => RowKey(blob, r)).DefaultIfEmpty(0u).Max();
        last = Math.Max(last, used);
        var rows = layout.Rows.Select(r => (JsonObject)r!.DeepClone()).ToArray();
        var map = rows.Select((r, i) => (Old: r[GimmickKey]!.GetValue<uint>(), New: checked(last + 1 + (uint)i))).ToDictionary(p => p.Old, p => p.New);
        foreach (var row in rows) Renumber(row, map, keyFields);
        foreach (var row in rows) BookPlacement(row);

        var list = target.List;
        var regions = RecordLists.ReplaceRows(blob, list, existing?.Rows ?? [], rows.Length, start =>
        {
            using var output = new MemoryStream();
            foreach (var row in rows) output.Write(GimmickBytes(Layout, row, checked(start + (int)output.Length)));
            return output.ToArray();
        });
        regions.Add((misc.StartOffset, misc.EndOffset, _ => BitConverter.GetBytes(last + (uint)rows.Length)));
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        var wanted = JsonNode.Parse(new JsonArray(rows.Select(r => r.DeepClone()).ToArray()).ToJsonString())!;
        ShopState[] after = [];
        Transact(candidate, [FieldBlock, MiscBlock], (layout2, _) =>
        {
            var field = FieldObjects(candidate, layout2);
            var placed = PlacedRows(candidate, GimmickLists(candidate, field), info.Trigger) ?? throw new InvalidDataException("Shop decoration verification failed.");
            var got = JsonNode.Parse(new JsonArray(placed.Rows.Select(r => (JsonNode)GimmickJson(candidate, r)).ToArray()).ToJsonString())!;
            if (!JsonNode.DeepEquals(got, wanted)) throw new InvalidDataException("Shop decoration verification failed.");
            after = ShopStates(candidate, layout2, field);
        });
        return after;
    }

    private static void BookPlacement(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject o:
                if (o["$type"] is JsonValue t && t.TryGetValue<string>(out var type) && type == "ItemSaveData" && o["_itemNo"] is JsonValue n && n.GetValue<ulong>() != ulong.MaxValue)
                {
                    o["_itemNo"] = ulong.MaxValue;
                    o.Remove("_timeWhenPushItem");
                    o["_isNewMark"] = true;
                }
                foreach (var (_, value) in o.ToArray()) BookPlacement(value);
                break;
            case JsonArray a: foreach (var item in a) BookPlacement(item); break;
        }
    }

    internal static IEnumerable<JsonValue> ItemNumbers(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(p => p.Key == "_itemNo" && p.Value is JsonValue v ? [v] : ItemNumbers(p.Value)),
        JsonArray a => a.SelectMany(ItemNumbers),
        _ => [],
    };

    internal static void CheckShopRows(ShopLayout layout, HashSet<(string Type, string Field)> keyFields)
    {
        var rows = layout.Rows.Select(r => r as JsonObject ?? throw new InvalidDataException("The shop file is damaged.")).ToArray();
        if (rows.Length == 0) throw new InvalidDataException("The shop file holds no decorations.");
        var keys = new Dictionary<uint, JsonObject>();
        foreach (var row in rows)
        {
            if (row["$type"] is not JsonValue type || !type.TryGetValue<string>(out var name) || name != "FieldGimmickSaveData" ||
                row[GimmickKey] is not JsonValue key || !key.TryGetValue<uint>(out uint k) || !keys.TryAdd(k, row))
                throw new InvalidDataException("The shop file is damaged.");
            if (row.ContainsKey(PlacedTrigger) && (row[PlacedTrigger] is not JsonValue t || !t.TryGetValue<uint>(out uint trigger) || trigger != layout.Trigger))
                throw new InvalidDataException("The shop file holds another place's decorations.");
            if (ItemNumbers(row).Any(n => !n.TryGetValue<ulong>(out _))) throw new InvalidDataException("The shop file is damaged.");
        }
        var references = keys.ToDictionary(p => p.Key, p => KeyNodes(p.Value, keyFields, top: true).Select(n => n.TryGetValue<uint>(out uint k) ? k : throw new InvalidDataException("The shop file is damaged.")).ToArray());
        if (references.Values.SelectMany(r => r).Any(k => !keys.ContainsKey(k))) throw new InvalidDataException("The shop file names a missing part.");
        var set = rows.Where(r => r.ContainsKey(PlacedTrigger)).Select(r => r[GimmickKey]!.GetValue<uint>()).ToHashSet();
        var queue = new Queue<uint>(set);
        while (queue.Count > 0) foreach (uint k in references[queue.Dequeue()]) if (set.Add(k)) queue.Enqueue(k);
        if (set.Count != keys.Count) throw new InvalidDataException("The shop file holds rows that belong to no decoration.");
    }

    // By type: a field of the same name in another type is not a key.
    internal static HashSet<(string Type, string Field)> KeyFields(ParcLayout layout) =>
        layout.Types.SelectMany(t => t.Fields.Where(f => f.TypeName == GimmickKeyType).Select(f => (t.Name, f.Name))).ToHashSet();
    private static bool IsKeyField(JsonObject o, string name, HashSet<(string Type, string Field)> keyFields) =>
        o["$type"] is JsonValue t && t.TryGetValue<string>(out var type) && keyFields.Contains((type, name));
    private static IEnumerable<JsonValue> KeyNodes(JsonNode? node, HashSet<(string Type, string Field)> keyFields, bool top = false)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (name, value) in o)
                {
                    if (top && name == GimmickKey) continue;
                    bool key = IsKeyField(o, name, keyFields);
                    if (key && value is JsonValue v) yield return v;
                    else if (key && value is JsonArray a) foreach (var e in a) yield return e as JsonValue ?? throw new InvalidDataException("The shop file is damaged.");
                    else foreach (var inner in KeyNodes(value, keyFields)) yield return inner;
                }
                break;
            case JsonArray array:
                foreach (var item in array) foreach (var inner in KeyNodes(item, keyFields)) yield return inner;
                break;
        }
    }
    private static void Renumber(JsonObject row, Dictionary<uint, uint> map, HashSet<(string Type, string Field)> keyFields)
    {
        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var name in o.Select(p => p.Key).ToArray())
                    {
                        bool key = IsKeyField(o, name, keyFields);
                        if (key && o[name] is JsonValue v) o[name] = map[v.GetValue<uint>()];
                        else if (key && o[name] is JsonArray a) o[name] = new JsonArray(a.Select(e => (JsonNode)map[e!.GetValue<uint>()]).ToArray());
                        else Walk(o[name]);
                    }
                    break;
                case JsonArray array: foreach (var item in array) Walk(item); break;
            }
        }
        Walk(row);
    }

    private static JsonObject GimmickJson(byte[] raw, SaveField row) => ObjectJson(raw, row, "shop", texts: true);
    private static byte[] GimmickBytes(ParcLayout layout, JsonObject row, int start) => ObjectBytes(layout, row, start, "shop", texts: true);
}

public static class ShopFiles
{
    private const string Format = CdseFiles.Shop;
    private const int Version = 1;
    private const int MaxBytes = 64 << 20;
    internal const int MaxRows = 20_000;

    public static void Write(string path, ShopLayout layout)
    {
        var root = new JsonObject
        {
            ["format"] = Format, ["version"] = Version, ["gameVersion"] = layout.GameVersion, ["shop"] = layout.Shop, ["trigger"] = layout.Trigger, ["field"] = layout.Field,
            ["decorations"] = layout.Decorations,
            ["types"] = CdseFiles.TypesJson(layout.Types),
            ["rows"] = layout.Rows.DeepClone(),
        };
        CdseFiles.Write(path, root.ToJsonString());
    }

    private const string TooLarge = "The shop file is too large.";
    public static ShopLayout Read(string path) => Read(CdseFiles.ReadFile(path, MaxBytes, TooLarge));

    /// <summary>A file is someone else's data: every type must already be in the save with the same fields, rows and numbers bounded.</summary>
    public static ShopLayout Read(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException(TooLarge);
        try
        {
            var root = JsonNode.Parse(bytes) as JsonObject ?? throw new InvalidDataException("Not a shop file.");
            CdseFiles.Expect(root, Format, Version, "Not a shop file.", "This shop file needs a newer CDSE.");
            var rows = root["rows"] as JsonArray ?? throw new InvalidDataException("The shop file is damaged.");
            const string tooMuch = "The shop file holds too much.", damaged = "The shop file is damaged.";
            if (rows.Count > MaxRows) throw new InvalidDataException(tooMuch);
            CdseFiles.CheckRows(rows, MaxRows * 8, CdseFiles.GameName, tooMuch, damaged, "The shop file holds a value out of range.");
            var types = CdseFiles.ReadTypes(root["types"], 256, CdseFiles.GameName, (kind, size) => kind <= 7 && (kind is not (0 or 2 or 3) || size > 0), damaged);
            return new(root["shop"]!.GetValue<ushort>(), root["trigger"]!.GetValue<uint>(), root["field"]!.GetValue<uint>(), root["gameVersion"]?.GetValue<string>(),
                (JsonArray)rows.DeepClone(), types);
        }
        catch (Exception e) when (e is not InvalidDataException and not OutOfMemoryException) { throw new InvalidDataException("The shop file is damaged.", e); }
    }
}
