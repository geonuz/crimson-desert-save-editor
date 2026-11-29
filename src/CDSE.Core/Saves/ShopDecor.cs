using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

/// <summary>
/// The decorations placed in a shop: the field gimmick rows the game files under the shop's gameplay trigger, each with the rows
/// of its parts (a table's chairs, a shelf's goods), as the save holds them under the game's field names; every object names its
/// type in "$type". Positions are the world's, so a layout fits only the shop it came from. Types holds the schema of the types
/// the rows use as the source save had them.
/// </summary>
public sealed record ShopLayout(ushort Shop, uint Trigger, uint Field, string? GameVersion, JsonArray Rows, IReadOnlyList<ParcType> Types)
{
    /// <summary>The decorations themselves; the other rows are their parts.</summary>
    public int Decorations => Rows.OfType<JsonObject>().Count(r => r.ContainsKey(SaveDocument.PlacedTrigger));
    /// <summary>The items the rows hold: decorations placed from the inventory before 2.06, which give their item back when taken in.
    /// An import makes them housing book placements.</summary>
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

    // Every gimmick key a row names besides its own: its parts, the root a part belongs to, the targets of its joints.
    private static IEnumerable<uint> KeyReferences(byte[] raw, SaveField field)
    {
        if (!field.Present) yield break;
        if (field.TypeName == GimmickKeyType && field.MetaKind == 0) yield return (uint)field.Scalar(raw, GimmickKeyType, 4);
        if (field.TypeName == GimmickKeyType && field.MetaKind == 3)
        {
            int count = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(field.StartOffset + 1));
            for (int i = 0; i < count; i++) yield return BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(field.StartOffset + 5 + 4 * i));
        }
        foreach (var child in field.ChildFields) foreach (uint key in KeyReferences(raw, child)) yield return key;
        foreach (var element in field.ListElements) foreach (uint key in KeyReferences(raw, element)) yield return key;
    }

    // The field gimmick lists, one per field the save keeps (FieldSaveData blocks: the world, and a few others).
    private static (uint Field, SaveField List)[] GimmickLists(byte[] raw, ParcLayout layout) =>
        !layout.Blocks.Any(b => b.Name == FieldBlock) ? [] : SaveRecords.ReadObjects(raw, layout, FieldBlock)
            .Select(o => (Field: o.Fields.Named("_fieldInfoKey") is { Present: true } f ? (uint)f.Scalar(raw, "FieldInfoKey", 4) : 0u, List: o.Fields.Named(GimmickList)))
            .Where(p => p.List.Present).ToArray();

    // The items of the decorations placed in any place: numbered from the item counter, unlike the field's drops.
    private static IEnumerable<ulong> PlacedItemNumbers(byte[] raw, ParcLayout layout) => GimmickLists(raw, layout)
        .SelectMany(l => l.List.ListElements).Where(r => RowTrigger(raw, r) is not null)
        .Select(r => r.ChildFields.FirstOrDefault(c => c.Name == "_item") is { Present: true } item && item.ChildFields.FirstOrDefault(c => c.Name == "_itemNo") is { Present: true, MetaSize: 8 } n
            ? n.Scalar(raw, n.TypeName, 8) : ulong.MaxValue);

    /// <summary>The decorations placed in each place (root rows per trigger).</summary>
    private static Dictionary<uint, int> Decorations(byte[] raw, ParcLayout layout)
    {
        var counts = new Dictionary<uint, int>();
        foreach (var (_, list) in GimmickLists(raw, layout))
            foreach (var row in list.ListElements)
                if (RowTrigger(raw, row) is uint trigger) counts[trigger] = counts.GetValueOrDefault(trigger) + 1;
        return counts;
    }

    // A place's decorations with their parts, in list order: the rows naming the trigger and every row they name, all in one list.
    // Nothing outside them names them (2.06 slot: three shops, 8 to 75 rows), which the edit relies on and checks.
    private static (uint Field, SaveField List, SaveField[] Rows)? PlacedRows(byte[] raw, ParcLayout layout, uint trigger)
    {
        var lists = GimmickLists(raw, layout);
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

    private static ManagementShop DecoratedShop(ushort shop) =>
        ManagementCatalog.Shared.Shops.FirstOrDefault(s => s.Key == shop && s.Trigger != 0) ?? throw new InvalidOperationException("This shop cannot be decorated.");

    /// <summary>The shop's decorations with their parts. The save is not changed.</summary>
    public ShopLayout ExportShop(ushort shop)
    {
        var info = DecoratedShop(shop);
        var (field, _, rows) = PlacedRows(blob, Layout, info.Trigger) ?? throw new InvalidOperationException("Nothing is placed in this shop.");
        var json = new JsonArray(rows.Select(r => (JsonNode)GimmickJson(blob, r)).ToArray());
        json = (JsonArray)JsonNode.Parse(json.ToJsonString())!;
        // What is written back from this has to give the same bytes, or the writer misunderstands a row.
        if (!rows.Zip(json).All(p => GimmickBytes(Layout, (JsonObject)p.Second!, p.First.StartOffset).AsSpan().SequenceEqual(blob.AsSpan(p.First.StartOffset, p.First.EndOffset - p.First.StartOffset))))
            throw new InvalidDataException("A shop decoration does not round-trip.");
        var types = UsedTypes(json).Select(t => Layout.Types[Layout.TypeIndex(t)]).ToArray();
        return new(shop, info.Trigger, field, GameVersionText(SavedGameVersion(blob, Layout)), json, types);
    }

    private static IEnumerable<string> UsedTypes(JsonNode? node) => node switch
    {
        JsonObject o => (o["$type"] is JsonValue v && v.TryGetValue<string>(out var t) ? [t] : Array.Empty<string>()).Concat(o.SelectMany(p => UsedTypes(p.Value))).Distinct(),
        JsonArray a => a.SelectMany(UsedTypes).Distinct(),
        _ => [],
    };

    /// <summary>
    /// Replaces the shop's decorations with the layout's, which must come from the same shop: positions are the world's. The rows
    /// take new keys after the save's last one (ContentsMiscSaveData._lastFieldGimmickSaveDataKey, which moves on with them), and
    /// go where the game keeps the place's rows. A decoration placed from the inventory before 2.06 holds its numbered item (the
    /// slot's shops hold ten such among 30); since 2.06 the game places furniture from the housing book, whose item has no number,
    /// and an imported decoration becomes such a one, so taking it in makes no item. The decorations it replaces go with their
    /// items. Shops the player no longer runs keep their decorations (the slot: two of three), so any shop takes one.
    /// </summary>
    public ManagementState[] ImportShop(ushort shop, ShopLayout layout)
    {
        var info = DecoratedShop(shop);
        if (layout.Trigger != info.Trigger || layout.Shop != shop) throw new InvalidOperationException("This file holds another shop's decorations.");
        var existing = PlacedRows(blob, Layout, info.Trigger);
        var target = existing is { } e ? (e.Field, e.List) : GimmickLists(blob, Layout).FirstOrDefault(l => l.Field == layout.Field);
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
        uint used = GimmickLists(blob, Layout).SelectMany(l => l.List.ListElements).Select(r => RowKey(blob, r)).DefaultIfEmpty(0u).Max();
        last = Math.Max(last, used);
        var rows = layout.Rows.Select(r => (JsonObject)r!.DeepClone()).ToArray();
        var map = rows.Select((r, i) => (Old: r[GimmickKey]!.GetValue<uint>(), New: checked(last + 1 + (uint)i))).ToDictionary(p => p.Old, p => p.New);
        foreach (var row in rows) Renumber(row, map, keyFields);
        foreach (var row in rows) BookPlacement(row);

        var list = target.List;
        var old = existing?.Rows ?? [];
        byte[] count = BitConverter.GetBytes(list.ListElements.Length - old.Length + rows.Length);
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>
        {
            (list.StartOffset + 1, list.StartOffset + 5, _ => count),
            (misc.StartOffset, misc.EndOffset, _ => BitConverter.GetBytes(last + (uint)rows.Length)),
        };
        regions.AddRange(old.Select(r => (r.StartOffset, r.EndOffset, (Func<int, byte[]>)(_ => []))));
        regions.Add((list.EndOffset, list.EndOffset, start =>
        {
            using var output = new MemoryStream();
            foreach (var row in rows) output.Write(GimmickBytes(Layout, row, checked(start + (int)output.Length)));
            return output.ToArray();
        }));
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        string wanted = new JsonArray(rows.Select(r => (JsonNode)r.DeepClone()).ToArray()).ToJsonString();
        ManagementState[] after = [];
        Transact(candidate, [FieldBlock, MiscBlock], (layout2, _) =>
        {
            var placed = PlacedRows(candidate, layout2, info.Trigger) ?? throw new InvalidDataException("Shop decoration verification failed.");
            string got = new JsonArray(placed.Rows.Select(r => (JsonNode)GimmickJson(candidate, r)).ToArray()).ToJsonString();
            if (JsonNode.Parse(got)!.ToJsonString() != wanted) throw new InvalidDataException("Shop decoration verification failed.");
            after = ManagementStates(candidate, layout2);
        });
        return after;
    }

    // A housing book placement's item, as the game writes one (2.06 slot: paintings taken in and placed again from the book): no
    // number, no time it left the inventory, marked new.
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

    // The item numbers of the items the rows hold: what a decoration placed from the inventory gives back when taken in.
    internal static IEnumerable<JsonValue> ItemNumbers(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(p => p.Key == "_itemNo" && p.Value is JsonValue v ? [v] : ItemNumbers(p.Value)),
        JsonArray a => a.SelectMany(ItemNumbers),
        _ => [],
    };

    // A file's rows must be one shop's decorations and their parts, keyed once each and naming no row outside them.
    private static void CheckShopRows(ShopLayout layout, HashSet<string> keyFields)
    {
        var rows = layout.Rows.Select(r => r as JsonObject ?? throw new InvalidDataException("The shop file is damaged.")).ToArray();
        if (rows.Length == 0) throw new InvalidDataException("The shop file holds no decorations.");
        var keys = new Dictionary<uint, JsonObject>();
        foreach (var row in rows)
        {
            if (row["$type"]?.GetValue<string>() != "FieldGimmickSaveData" || row[GimmickKey] is not JsonValue key || !key.TryGetValue<uint>(out uint k) || !keys.TryAdd(k, row))
                throw new InvalidDataException("The shop file is damaged.");
            if (row[PlacedTrigger] is JsonValue t && (!t.TryGetValue<uint>(out uint trigger) || trigger != layout.Trigger)) throw new InvalidDataException("The shop file holds another place's decorations.");
            if (ItemNumbers(row).Any(n => !n.TryGetValue<ulong>(out _))) throw new InvalidDataException("The shop file is damaged.");
        }
        var references = keys.ToDictionary(p => p.Key, p => KeyNodes(p.Value, keyFields, top: true).Select(n => n.TryGetValue<uint>(out uint k) ? k : throw new InvalidDataException("The shop file is damaged.")).ToArray());
        if (references.Values.SelectMany(r => r).Any(k => !keys.ContainsKey(k))) throw new InvalidDataException("The shop file names a missing part.");
        var set = rows.Where(r => r.ContainsKey(PlacedTrigger)).Select(r => r[GimmickKey]!.GetValue<uint>()).ToHashSet();
        var queue = new Queue<uint>(set);
        while (queue.Count > 0) foreach (uint k in references[queue.Dequeue()]) if (set.Add(k)) queue.Enqueue(k);
        if (set.Count != keys.Count) throw new InvalidDataException("The shop file holds rows that belong to no decoration.");
    }

    // The fields that hold a gimmick key (FieldGimmickSaveDataKey in the save's schema): own and part keys, the root of a part, joint
    // ends, trigger lists. Names are the game's and one name is one type throughout.
    private static HashSet<string> KeyFields(ParcLayout layout) =>
        layout.Types.SelectMany(t => t.Fields).Where(f => f.TypeName == GimmickKeyType).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
    // The gimmick keys a row names in JSON, below its own key unless top is false.
    private static IEnumerable<JsonValue> KeyNodes(JsonNode? node, HashSet<string> keyFields, bool top = false)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (name, value) in o)
                {
                    if (top && name == GimmickKey) continue;
                    if (keyFields.Contains(name) && value is JsonValue v) yield return v;
                    else if (keyFields.Contains(name) && value is JsonArray a) foreach (var e in a) yield return e as JsonValue ?? throw new InvalidDataException("The shop file is damaged.");
                    else foreach (var inner in KeyNodes(value, keyFields)) yield return inner;
                }
                break;
            case JsonArray array:
                foreach (var item in array) foreach (var inner in KeyNodes(item, keyFields)) yield return inner;
                break;
        }
    }
    private static void Renumber(JsonObject row, Dictionary<uint, uint> map, HashSet<string> keyFields)
    {
        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var name in o.Select(p => p.Key).ToArray())
                    {
                        if (keyFields.Contains(name) && o[name] is JsonValue v) o[name] = map[v.GetValue<uint>()];
                        else if (keyFields.Contains(name) && o[name] is JsonArray a) o[name] = new JsonArray(a.Select(e => (JsonNode)map[e!.GetValue<uint>()]).ToArray());
                        else Walk(o[name]);
                    }
                    break;
                case JsonArray array: foreach (var item in array) Walk(item); break;
            }
        }
        Walk(row);
    }

    // ---- a gimmick row as JSON and back: the house writer's rules, with text (kind 1) and pointed objects (kind 5) as well.

    private static JsonObject GimmickJson(byte[] raw, SaveField o)
    {
        var json = new JsonObject { ["$type"] = o.ChildTypeName };
        foreach (var c in o.ChildFields.Where(c => c.Present))
            json[c.Name] = c.MetaKind switch
            {
                0 or 2 => ScalarJson(raw.AsSpan(c.StartOffset, c.EndOffset - c.StartOffset), c.TypeName),
                1 => TextJson(raw.AsSpan(c.StartOffset + 4, c.EndOffset - c.StartOffset - 4)),
                3 => ArrayJson(raw.AsSpan(c.StartOffset, c.EndOffset - c.StartOffset), c.TypeName, c.MetaSize),
                4 or 5 => GimmickJson(raw, c),
                6 => new JsonArray(c.ListElements.Select(e => (JsonNode)GimmickJson(raw, e)).ToArray()),
                _ => throw new InvalidDataException($"Unsupported gimmick field {o.ChildTypeName}.{c.Name}."),
            };
        return json;
    }

    // Names and socket names are ASCII in the game; anything else is kept as hex, which a name never starts with.
    private static JsonNode TextJson(ReadOnlySpan<byte> bytes) =>
        bytes.IndexOfAnyExceptInRange((byte)0x20, (byte)0x7E) < 0 && !bytes.StartsWith("hex:"u8) ? Encoding.ASCII.GetString(bytes) : "hex:" + Convert.ToHexString(bytes);

    private static byte[] GimmickBytes(ParcLayout layout, JsonObject row, int start)
    {
        using var output = new MemoryStream();
        WriteGimmick(output, start, layout, row);
        return output.ToArray();
    }

    private static void WriteGimmick(MemoryStream s, int start, ParcLayout layout, JsonObject value)
    {
        string typeName = value["$type"]?.GetValue<string>() ?? throw new InvalidDataException("A shop object has no type.");
        int typeIndex = layout.TypeIndex(typeName);
        var type = layout.Types[typeIndex];
        foreach (var (name, _) in value)
            if (name != "$type" && !type.Fields.Any(f => f.Name == name)) throw new InvalidDataException($"{typeName} has no field {name}.");
        byte[] mask = new byte[type.MaskSize];
        foreach (var f in type.Fields) if (value.ContainsKey(f.Name)) mask[f.Index / 8] |= (byte)(1 << (f.Index % 8));
        void U16(int x) => s.Write(BitConverter.GetBytes(checked((ushort)x)));
        void U32(long x) => s.Write(BitConverter.GetBytes(checked((uint)x)));
        U16(mask.Length); s.Write(mask); U16(typeIndex); s.WriteByte(0);
        s.Write(BitConverter.GetBytes(ulong.MaxValue));
        long payload = s.Position + 4;
        U32(start + payload); U32(0);
        foreach (var f in type.Fields)
        {
            if (!value.TryGetPropertyValue(f.Name, out var node)) { if (f.Kind is 3 or 6 or 7) s.WriteByte(1); continue; }
            string where = typeName + "." + f.Name;
            switch (f.Kind)
            {
                case 0 or 2 when f.Size > 0: s.Write(ScalarBytes(node, f.TypeName, f.Size, where)); break;
                case 1:
                    string text = node is JsonValue t && t.TryGetValue<string>(out var x) ? x : throw new InvalidDataException($"Shop value {where} is not text.");
                    byte[] bytes;
                    try { bytes = text.StartsWith("hex:", StringComparison.Ordinal) ? Convert.FromHexString(text[4..]) : Encoding.ASCII.GetBytes(text); }
                    catch (FormatException) { throw new InvalidDataException($"Shop value {where} is not text."); }
                    if (f.Size == 0 || bytes.Length % f.Size != 0 || text.Any(c => c > 0x7E)) throw new InvalidDataException($"Shop value {where} is not text.");
                    U32(bytes.Length / f.Size); s.Write(bytes);
                    break;
                case 3:
                    var items = node as JsonArray ?? throw new InvalidDataException($"Shop value {where} is not a list.");
                    s.WriteByte(0); U32(items.Count);
                    foreach (var item in items) s.Write(ScalarBytes(item, f.TypeName, f.Size, where));
                    break;
                case 4: WriteGimmick(s, start, layout, node as JsonObject ?? throw new InvalidDataException($"Shop value {where} is not an object.")); break;
                case 5: s.WriteByte(1); WriteGimmick(s, start, layout, node as JsonObject ?? throw new InvalidDataException($"Shop value {where} is not an object.")); break;
                case 6:
                    var rows = node as JsonArray ?? throw new InvalidDataException($"Shop value {where} is not a list.");
                    s.WriteByte(0); U32(rows.Count); s.Write(new byte[13]);
                    foreach (var r in rows) WriteGimmick(s, start, layout, r as JsonObject ?? throw new InvalidDataException($"Shop value {where} is not an object."));
                    break;
                default: throw new InvalidDataException($"Unsupported shop field {where}.");
            }
        }
        U32(s.Position - payload);
    }
}

/// <summary>Shop decoration files (.cdse, <see cref="CdseFiles"/>): UTF-8 JSON holding one shop's decoration rows under the game's field names.</summary>
public static class ShopFiles
{
    private const string Format = CdseFiles.Shop;
    private const int Version = 1;
    private const int MaxBytes = 64 << 20;
    // The most rows a file may hold; a shop full of furniture holds a few hundred.
    internal const int MaxRows = 20_000;

    public static void Write(string path, ShopLayout layout)
    {
        var root = new JsonObject
        {
            ["format"] = Format, ["version"] = Version, ["gameVersion"] = layout.GameVersion, ["shop"] = layout.Shop, ["trigger"] = layout.Trigger, ["field"] = layout.Field,
            ["decorations"] = layout.Decorations,
            ["types"] = new JsonObject(layout.Types.Select(t => KeyValuePair.Create(t.Name, (JsonNode?)new JsonArray(t.Fields.Select(f =>
                (JsonNode)new JsonArray(f.Name, f.TypeName, f.Kind, f.Size, f.Auxiliary)).ToArray())))),
            ["rows"] = layout.Rows.DeepClone(),
        };
        string temp = path + ".tmp";
        File.WriteAllText(temp, root.ToJsonString(), new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }

    public static ShopLayout Read(string path)
    {
        if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("The shop file is too large.");
        return Read(File.ReadAllBytes(path));
    }

    /// <summary>
    /// A shop file is data from someone else, read as JSON only: nothing in it is run, opened or named as a path, and no .NET type
    /// is chosen from it. Every object must be a type the save already holds with the same fields (checked on import), rows are
    /// bounded, numbers finite; any damage reads as InvalidDataException.
    /// </summary>
    public static ShopLayout Read(byte[] bytes)
    {
        try
        {
            var root = JsonNode.Parse(bytes) as JsonObject ?? throw new InvalidDataException("Not a shop file.");
            CdseFiles.Expect(root, Format, Version, "Not a shop file.", "This shop file needs a newer CDSE.");
            var rows = root["rows"] as JsonArray ?? throw new InvalidDataException("The shop file is damaged.");
            int objects = 0;
            void Walk(JsonNode? node)
            {
                switch (node)
                {
                    case JsonObject o:
                        if (++objects > MaxRows * 8) throw new InvalidDataException("The shop file holds too much.");
                        if (o["$type"] is not JsonValue v || !v.TryGetValue<string>(out var type) || !GameTypeName(type)) throw new InvalidDataException("The shop file is damaged.");
                        foreach (var (_, value) in o) Walk(value);
                        break;
                    case JsonArray a: foreach (var item in a) Walk(item); break;
                    case JsonValue value when value.TryGetValue<double>(out double number) && !double.IsFinite(number): throw new InvalidDataException("The shop file holds a value out of range.");
                }
            }
            if (rows.Count > MaxRows) throw new InvalidDataException("The shop file holds too much.");
            Walk(rows);
            var types = (root["types"] as JsonObject ?? throw new InvalidDataException("The shop file is damaged.")).Select(p =>
            {
                if (!GameTypeName(p.Key) || p.Value is not JsonArray fields || fields.Count > 256) throw new InvalidDataException("The shop file is damaged.");
                return new ParcType(p.Key, fields.Select((f, i) => f is JsonArray { Count: 5 } d
                    ? new ParcField(d[0]!.GetValue<string>(), d[1]!.GetValue<string>(), d[2]!.GetValue<ushort>(), d[3]!.GetValue<ushort>(), d[4]!.GetValue<uint>(), i)
                    : throw new InvalidDataException("The shop file is damaged.")).ToArray());
            }).ToArray();
            return new(root["shop"]!.GetValue<ushort>(), root["trigger"]!.GetValue<uint>(), root["field"]!.GetValue<uint>(), root["gameVersion"]?.GetValue<string>(),
                (JsonArray)rows.DeepClone(), types);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or OverflowException or NullReferenceException or KeyNotFoundException)
        {
            throw new InvalidDataException("The shop file is damaged.", e);
        }
    }

    // The game's type names: letters, digits and underscores.
    private static bool GameTypeName(string name) => name.Length is > 0 and <= 128 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
}
