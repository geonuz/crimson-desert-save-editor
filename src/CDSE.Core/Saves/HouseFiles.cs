using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

/// <summary>
/// House files. CDSE writes its own .cdse house file (<see cref="CdseFiles"/>): UTF-8 JSON holding the plot row's lists under the game's field names, in
/// the plot frame every plot shares. It also reads the SHPACK01 layout format.
/// </summary>
public static class HouseFiles
{
    private const string Format = CdseFiles.House;
    private const int Version = 1;
    private const int MaxBytes = 64 << 20;

    public static void Write(string path, HouseLayout layout)
    {
        var counts = layout.Counts;
        var root = new JsonObject
        {
            ["format"] = Format, ["version"] = Version, ["gameVersion"] = layout.GameVersion, ["sourcePlot"] = layout.SourcePlot,
            ["counts"] = new JsonObject
            {
                ["parts"] = counts.Parts, ["fences"] = counts.Fences, ["roofs"] = counts.Roofs, ["stairs"] = counts.Stairs,
                ["curvedWalls"] = counts.CurvedWalls, ["holes"] = counts.Holes, ["rooms"] = counts.Rooms, ["pathTiles"] = counts.PathTiles, ["moldings"] = counts.Moldings,
            },
            ["types"] = layout.Types is { } types ? CdseFiles.TypesJson(types) : null,
            ["house"] = layout.House.DeepClone(),
        };
        CdseFiles.Write(path, root.ToJsonString());
    }

    public static HouseLayout Read(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxBytes) throw new InvalidDataException("The house file is too large.");
        return Read(File.ReadAllBytes(path));
    }

    /// <summary>
    /// A house file is data from someone else. It is only parsed as JSON: nothing in it is run, opened or named as a path, and
    /// no .NET type is chosen from it. What reaches the save is held to house rows: every object must be a house part type,
    /// the row count is bounded and every number fits its field (finite floats), so a crafted file cannot put other game
    /// records into the save. Any damage reads as InvalidDataException rather than stopping the editor.
    /// </summary>
    public static HouseLayout Read(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("The house file is too large.");
        try
        {
            var layout = bytes.AsSpan().StartsWith("SHPACK01"u8) ? LayoutFile.Read(bytes) : ReadOwn(bytes);
            CheckContent(layout);
            // What the import dialog shows of a file reads from here on without failing.
            _ = layout.Counts;
            _ = layout.BeyondBox;
            return layout;
        }
        catch (Exception e) when (e is not InvalidDataException and not OutOfMemoryException) { throw new InvalidDataException("The house file is damaged.", e); }
    }

    // The most rows a house may hold. The largest house seen holds about 3,500; far above that is no house anyone built.
    internal const int MaxRows = 50_000;
    // The part types a house row may hold, besides those a file defines for parts the save has not seen (named like the game's own).
    private static readonly HashSet<string> PartTypes = SaveDocument.KnownHouseTypes.Select(t => t.Name).Where(n => n is not "CustomHouseSaveData" and not "CustomHouseElementSaveData").ToHashSet(StringComparer.Ordinal);
    // The game names part types "…HousingObjectSaveData" (CurvedWallHousingObjectSaveData) or "CustomHouse…SaveData"
    // (CustomHouseHoleAnchorSaveData); the house block and row types are excluded where this is used.
    private static bool HouseTypeName(string name) => PartTypes.Contains(name) || name.EndsWith("SaveData", StringComparison.Ordinal) &&
        (name.EndsWith("HousingObjectSaveData", StringComparison.Ordinal) || name.StartsWith("CustomHouse", StringComparison.Ordinal));

    private static void CheckContent(HouseLayout layout)
    {
        var lists = SaveDocument.KnownHouseTypes.Single(t => t.Name == "CustomHouseElementSaveData").Fields.Where(f => f.Kind == 6).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        var defined = layout.Types?.Select(t => t.Name).Where(n => n is not "CustomHouseSaveData" and not "CustomHouseElementSaveData").ToHashSet(StringComparer.Ordinal) ?? [];
        int rows = 0;
        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject o:
                    if (++rows > MaxRows) throw new InvalidDataException("The house file holds too many parts.");
                    if (o["$type"] is not JsonValue v || !v.TryGetValue<string>(out var type) || !(PartTypes.Contains(type) || defined.Contains(type)))
                        throw new InvalidDataException("The house file holds something that is not a house part.");
                    foreach (var (_, value) in o) Walk(value);
                    break;
                case JsonArray a: foreach (var item in a) Walk(item); break;
                case JsonValue value when value.TryGetValue<double>(out double number) && !double.IsFinite(number):
                    throw new InvalidDataException("The house file holds a value out of range.");
            }
        }
        foreach (var (name, value) in layout.House)
        {
            if (!lists.Contains(name) || value is not JsonArray list) throw new InvalidDataException("The house file is damaged.");
            Walk(list);
        }
    }

    private static HouseLayout ReadOwn(byte[] bytes)
    {
        JsonObject root;
        try { root = JsonNode.Parse(bytes) as JsonObject ?? throw new InvalidDataException("Not a house file."); }
        catch (JsonException) { throw new InvalidDataException("Not a house file."); }
        CdseFiles.Expect(root, Format, Version, "Not a house file.", "This house file needs a newer CDSE.");
        var house = root["house"] as JsonObject ?? throw new InvalidDataException("The house file has no house.");
        return new((JsonObject)house.DeepClone(), root["sourcePlot"]?.GetValue<uint>(), root["gameVersion"]?.GetValue<string>(), "cdse", Types(root["types"]));
    }

    // The schema of the types the house uses, as the exporting save defined them. Only shapes an import can write are accepted.
    private static ParcType[]? Types(JsonNode? node)
    {
        if (node is null) return null;
        var types = node as JsonObject ?? throw new InvalidDataException("The house file is damaged.");
        if (types.Count > 64) throw new InvalidDataException("The house file is damaged.");
        static bool Name(string? s) => s is { Length: > 0 and <= 128 } && (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        var result = new List<ParcType>();
        foreach (var (name, value) in types)
        {
            var fields = value as JsonArray;
            // Only house types: a file must not define other game records. An export also defines the house block and row types,
            // which CheckContent keeps out of the rows.
            if (!Name(name) || !HouseTypeName(name) || fields is null || fields.Count is 0 or > 64)
                throw new InvalidDataException("The house file is damaged.");
            var list = new List<ParcField>();
            foreach (var f in fields)
            {
                if (f is not JsonArray { Count: 5 } a) throw new InvalidDataException("The house file is damaged.");
                string field = a[0]!.GetValue<string>(), type = a[1]!.GetValue<string>();
                ushort kind = a[2]!.GetValue<ushort>(), size = a[3]!.GetValue<ushort>();
                bool shape = kind switch { 0 or 2 or 3 => size is > 0 and <= 64, 4 => size == 8, 6 => size == 0, _ => false };
                if (!Name(field) || !Name(type) || !shape || list.Any(x => x.Name == field)) throw new InvalidDataException("The house file is damaged.");
                list.Add(new(field, type, kind, size, a[4]!.GetValue<uint>(), list.Count));
            }
            result.Add(new(name, list));
        }
        return result.ToArray();
    }
}

/// <summary>
/// An SHPACK01 layout: "SHPACK01", u32 JSON length, u32 copy length (four times), the JSON at 0x1C, then four binary copies.
/// The JSON is the main source. Parts are in the editor's plot frame, which editorToSavedQuarterTurns turns into
/// the saved frame: each quarter turn maps (x, z) to (z, -x), swaps the x- and z-running placements (1 and 2, 3 and 4), and
/// adds a 90 degree yaw; a stair's rotation step turns with it. Rooms, stairs and path tiles carry their saved grid already.
/// Pieces the rooms generate (editorKind other than 0) have no save rows and are left out; path parts are the path tiles again.
/// Curved walls and floor openings are left out too (HouseLeftOut): no save that holds them has been seen, so their rows are
/// unknown. Only the material slots come from the first binary copy (NativeMaterials). A room with no ceiling pieces gets the
/// game's false ceiling flag; other rooms and the fence boundary flag are left out, as the game leaves them.
/// </summary>
internal static class LayoutFile
{
    internal static HouseLayout Read(byte[] file)
    {
        if (file.Length < 0x1C) throw new InvalidDataException("The house file is damaged.");
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8));
        if (length == 0 || length > file.Length - 0x1C) throw new InvalidDataException("The house file is damaged.");
        using var document = JsonDocument.Parse(file.AsMemory(0x1C, (int)length));
        var root = document.RootElement;
        if (root.TryGetProperty("format", out var format) is false || format.GetString()?.StartsWith("sharehouse-live-layout", StringComparison.Ordinal) != true)
            throw new InvalidDataException("Unsupported house file format.");
        int turns = root.GetProperty("editorToSavedQuarterTurns").GetInt32();
        if (turns is < 0 or > 3) throw new InvalidDataException("Unsupported house file rotation.");
        uint? plot = root.TryGetProperty("plotCandidate", out var candidate) && candidate.ValueKind == JsonValueKind.Number ? candidate.GetUInt32() : null;
        var native = NativeMaterials(file, (int)length, plot);
        // Floor openings and curved walls come only in the binary section, whose save rows are not known yet: the rest goes in
        // without them, and the import says so.
        bool holes = root.TryGetProperty("hasNativeHoleData", out var openings) && openings.ValueKind == JsonValueKind.True;
        int curved = 0;

        // Rows are counted as they are made, so a file far beyond any house stops here rather than after all of it is built.
        int made = 0;
        void Made(int rows = 1) { if ((made += rows) > HouseFiles.MaxRows) throw new InvalidDataException("The house file holds too many parts."); }
        var objects = new JsonArray(); var fences = new JsonArray(); var roofs = new JsonArray(); var stairs = new JsonArray();
        foreach (var p in root.GetProperty("parts").EnumerateArray())
        {
            if (p.GetProperty("editorKind").GetInt32() != 0) continue;
            Made(2);
            if (p.TryGetProperty("nativeCurveSize", out var curve) && curve.GetInt32() != 0) { curved++; continue; }
            int category = p.GetProperty("nativeCategory").GetInt32();
            if (category == 14) continue;
            if (category is 1 or 12) throw new InvalidDataException("The house file is damaged.");
            if (p.TryGetProperty("nativeFenceBoundary", out _))
            {
                var fence = Typed("FenceHousingObjectSaveData"); fence["_housingObjectSaveData"] = Part(p, turns, native);
                fences.Add(fence);
            }
            else if (category == 8)
            {
                var roof = Typed("RoofHousingObjectSaveData"); roof["_housingObjectSaveData"] = Part(p, turns, native);
                float deform = BitConverter.Int32BitsToSingle(unchecked((int)p.GetProperty("roofDeformBits").GetUInt32()));
                if (deform != 0) roof["_roofDeformCurveKeyR"] = deform;
                roofs.Add(roof);
            }
            else if (category == 10)
            {
                var s = p.GetProperty("stair");
                var stair = Typed("StairHousingObjectSaveData"); stair["_housingObjectSaveData"] = Part(p, turns, native, stair: true);
                PutInts(stair, "_stairLocalLowerLandingIndex", s.GetProperty("lowerSavedGrid"));
                PutInts(stair, "_stairLocalUpperLandingIndex", s.GetProperty("upperSavedGrid"));
                Put(stair, "_stairLowerFloor", s.GetProperty("lowerFloor").GetInt32());
                Put(stair, "_stairUpperFloor", s.GetProperty("upperFloor").GetInt32());
                Put(stair, "_stairInstanceCount", s.GetProperty("instanceCount").GetInt32());
                Put(stair, "_stairWidth", s.GetProperty("width").GetInt32());
                Put(stair, "_stairRailingHousingObjectKey", Slot(s, "railingKey"));
                if (s.GetProperty("leftRailing").ValueKind == JsonValueKind.True) stair["_hasLeftStairRailing"] = true;
                if (s.GetProperty("rightRailing").ValueKind == JsonValueKind.True) stair["_hasRightStairRailing"] = true;
                stairs.Add(stair);
            }
            else objects.Add(Part(p, turns, native));
        }

        var rooms = new JsonArray();
        foreach (var r in root.GetProperty("rooms").EnumerateArray())
        {
            Made();
            var room = Typed("CustomHouseRoomSaveData");
            Put(room, "_floor", r.GetProperty("floorIndex").GetInt32());
            PutInts(room, "_localAnchorIndex", r.GetProperty("anchorSavedGrid"));
            Put(room, "_wallScaleY", r.GetProperty("wallScaleY").GetInt32());
            Put(room, "_floorOffsetIndexY", r.GetProperty("nativeFloorOffset").GetInt32());
            // A room the game writes without this flag gets a ceiling; it writes false for an open one, such as a terrace,
            // which the file shows as a room with no ceiling pieces.
            if (r.TryGetProperty("ceilingPartIndices", out var ceiling) && ceiling.ValueKind == JsonValueKind.Array && ceiling.GetArrayLength() == 0)
                room["_hasCeiling"] = false;
            Put(room, "_floorTextureHousingObjectKey", Slot(r, "floorMaterialKey"));
            Put(room, "_ceilingTextureHousingObjectKey", Slot(r, "ceilingMaterialKey"));
            var moldings = new JsonArray();
            if (r.TryGetProperty("moldings", out var list))
                foreach (var m in list.EnumerateArray())
                {
                    Made();
                    var molding = Typed("MoldingHousingObjectSaveData");
                    Put(molding, "_moldingHousingObjectKey", m.GetProperty("partKey").GetInt32());
                    if (m.GetProperty("height").GetSingle() is var height && height != 0) molding["_localPositionY"] = height;
                    Put(molding, "_minIndexY", m.GetProperty("lowerGridY").GetInt32());
                    Put(molding, "_maxIndexY", m.GetProperty("upperGridY").GetInt32());
                    moldings.Add(molding);
                }
            if (moldings.Count > 0) room["_moldingHousingObjectSaveDataList"] = moldings;
            rooms.Add(room);
        }

        // One 8 x 8 sub-grid per 8 cells: grid (x, z) is cell (z mod 8) * 8 + (x mod 8) of sub-grid (x div 8, z div 8).
        var grids = new Dictionary<(int X, int Z), int[]>();
        foreach (var t in root.GetProperty("pathTiles").EnumerateArray())
        {
            var g = t.GetProperty("savedGrid");
            if (g.GetArrayLength() != 2) throw new InvalidDataException("The house file is damaged.");
            int x = g[0].GetInt32(), z = g[1].GetInt32();
            var at = (X: (int)Math.Floor(x / 8.0), Z: (int)Math.Floor(z / 8.0));
            if (!grids.TryGetValue(at, out var cells)) { Made(); grids[at] = cells = new int[64]; }
            int cell = (z - at.Z * 8) * 8 + (x - at.X * 8);
            if (cells[cell] != 0) throw new InvalidDataException("The house file is damaged.");
            cells[cell] = t.GetProperty("partKey").GetInt32();
        }
        var paths = new JsonArray();
        foreach (var (at, cells) in grids)
        {
            var grid = Typed("HousingPlacedPathSubGridSaveData");
            if (at.X != 0 || at.Z != 0) grid["_subGridIndex"] = new JsonArray(at.X, at.Z);
            grid["_placedHousingObjectKeyList"] = new JsonArray(cells.Select(c => (JsonNode)c).ToArray());
            paths.Add(grid);
        }

        var house = new JsonObject();
        void List(string name, JsonArray rows) { if (rows.Count > 0) house[name] = rows; }
        List("_housingObjectSaveDataList", objects);
        List("_fenceHousingObjectSaveDataList", fences);
        List("_roofHousingObjectSaveDataList", roofs);
        List("_stairHousingObjectSaveDataList", stairs);
        List("_customHouseRoomSaveDataList", rooms);
        List("_housingPlacedPathSubGridSaveDataList", paths);
        // Through text, so values read back the way a parsed house file reads.
        return new((JsonObject)JsonNode.Parse(house.ToJsonString())!, plot, null, "layout", null, new(curved, holes));
    }

    private static JsonObject Typed(string type) => new() { ["$type"] = type };
    // The game leaves zero fields out of a row, so a converted row does too.
    private static void Put(JsonObject o, string name, int value) { if (value != 0) o[name] = value; }
    private static void PutInts(JsonObject o, string name, JsonElement values)
    {
        var a = values.EnumerateArray().Select(v => v.GetInt32()).ToArray();
        if (a.Any(v => v != 0)) o[name] = new JsonArray(a.Select(v => (JsonNode)v).ToArray());
    }
    // A slot naming another part (a material, a stair's railing) may be empty. The file writes null or leaves it out, the binary
    // section FFFF, and the game's save 0, which as a field it leaves out.
    private static int Slot(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.GetInt32(),
        JsonValueKind.Null => 0,
        _ => throw new InvalidDataException("The house file is damaged."),
    };
    private static int Slot(JsonElement r, string name) => r.TryGetProperty(name, out var v) ? Slot(v) : 0;

    private static (int X, int Z) Turn(int x, int z, int turns) { for (int i = 0; i < turns; i++) (x, z) = (z, -x); return (x, z); }

    // A part as the save holds it: key, floor and grid box. The binary records and the JSON parts are matched by it.
    private readonly record struct PartAt(int Key, int Floor, int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ);

    private const int CopyHeader = 0x24, RecordSize = 172;

    /// <summary>
    /// The material slots of each part, from the first binary copy, which holds the parts as the save does: after the
    /// copy's header ("SHINT002", u32 plot, u32, u32 record count, ...) come 172-byte records with the grid box at +4 and +16,
    /// the floor at +37, the part key at +38 and the two slots at +84 (FFFF empty). On a turned plot the JSON lists some walls'
    /// two faces the other way round, with nothing in the JSON to tell which. Anything that does not fit gives null, and the
    /// JSON slots are used.
    /// </summary>
    private static Dictionary<PartAt, Queue<int[]>>? NativeMaterials(byte[] file, int json, uint? plot)
    {
        var all = file.AsSpan();
        int start = 0x1C + json;
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(all[0x0C..]);
        if (plot is null || size < CopyHeader || size > file.Length - start) return null;
        var copy = all.Slice(start, (int)size);
        if (!copy.StartsWith("SHINT002"u8) || BinaryPrimitives.ReadUInt32LittleEndian(copy[8..]) != plot) return null;
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(copy[16..]);
        if (count > HouseFiles.MaxRows || CopyHeader + (long)count * RecordSize > size) return null;
        var parts = new Dictionary<PartAt, Queue<int[]>>();
        for (int i = 0; i < count; i++)
        {
            var r = copy.Slice(CopyHeader + i * RecordSize, RecordSize);
            var at = new PartAt(BinaryPrimitives.ReadUInt16LittleEndian(r[38..]), r[37], Int(r, 4), Int(r, 8), Int(r, 12), Int(r, 16), Int(r, 20), Int(r, 24));
            if (!parts.TryGetValue(at, out var slots)) parts[at] = slots = new();
            slots.Enqueue([Slot(r, 84), Slot(r, 86)]);
        }
        return parts;

        static int Int(ReadOnlySpan<byte> r, int at) => BinaryPrimitives.ReadInt32LittleEndian(r[at..]);
        static int Slot(ReadOnlySpan<byte> r, int at) { int v = BinaryPrimitives.ReadUInt16LittleEndian(r[at..]); return v == 0xFFFF ? 0 : v; }
    }

    private static JsonObject Part(JsonElement p, int turns, Dictionary<PartAt, Queue<int[]>>? native, bool stair = false)
    {
        var part = Typed("HousingObjectSaveData");
        int key = p.GetProperty("partKey").GetInt32(), floor = p.GetProperty("floorIndex").GetInt32();
        Put(part, "_housingObjectKey", key);
        Put(part, "_floor", floor);
        // A stair turns in quarter steps, so its step turns with the plot. Other parts keep the file's step, as the game did
        // when the same layout was set up in it; their Transform places them.
        int step = p.GetProperty("rotationStep").GetInt32();
        Put(part, "_rotationStep", stair ? (int)(((long)step + turns) % 4 + 4) % 4 : step);
        int placement = p.GetProperty("placementType").GetInt32();
        if (turns % 2 == 1) placement = placement switch { 1 => 2, 2 => 1, 3 => 4, 4 => 3, _ => placement };
        Put(part, "_placementType", placement);
        int[] min = Ints(p.GetProperty("minGrid"), 3), max = Ints(p.GetProperty("maxGrid"), 3);
        var (ax, az) = Turn(min[0], min[2], turns); var (bx, bz) = Turn(max[0], max[2], turns);
        int[] low = [Math.Min(ax, bx), min[1], Math.Min(az, bz)], high = [Math.Max(ax, bx), max[1], Math.Max(az, bz)];
        PutGrid(part, "_minLocalIndex", low);
        PutGrid(part, "_maxLocalIndex", high);
        PutGrid(part, "_overridedHalfMeterSize", p.GetProperty("halfMeterSize").EnumerateArray().Select(v => v.GetInt32()).ToArray());
        var t = p.GetProperty("plotRelativeTransform");
        float[] scale = Floats(t.GetProperty("scaleXYZ"), 3), rotation = Floats(t.GetProperty("rotationXYZW"), 4), position = Floats(t.GetProperty("translationXYZ"), 3);
        if (turns != 0)
        {
            double x = position[0], z = position[2];
            for (int i = 0; i < turns; i++) (x, z) = (z, -x);
            (position[0], position[2]) = ((float)x, (float)z);
            // (0, s, 0, c) * rotation: a yaw of turns * 90 degrees before the part's own rotation.
            double s = Math.Sin(turns * Math.PI / 4), c = Math.Cos(turns * Math.PI / 4);
            double rx = rotation[0], ry = rotation[1], rz = rotation[2], rw = rotation[3];
            rotation = [(float)(c * rx + s * rz), (float)(c * ry + s * rw), (float)(c * rz - s * rx), (float)(c * rw - s * ry)];
        }
        part["_localTransform"] = new JsonArray(scale.Concat(rotation).Concat(position).Select(v => (JsonNode)v).ToArray());
        // A saved row always holds two material slots; the JSON drops trailing empty ones.
        var materials = p.GetProperty("materialKeys").EnumerateArray().Select(Slot).ToList();
        if (materials.Count > 2) throw new InvalidDataException("The house file is damaged.");
        while (materials.Count < 2) materials.Add(0);
        if (native != null && native.TryGetValue(new(key, floor, low[0], low[1], low[2], high[0], high[1], high[2]), out var slots) && slots.TryDequeue(out var saved))
            materials = [.. saved];
        part["_textureHousingObjectKeyList"] = new JsonArray(materials.Select(v => (JsonNode)v).ToArray());
        return part;
    }

    private static void PutGrid(JsonObject o, string name, int[] values) { if (values.Any(v => v != 0)) o[name] = new JsonArray(values.Select(v => (JsonNode)v).ToArray()); }
    private static float[] Floats(JsonElement values, int count) => values.GetArrayLength() == count
        ? values.EnumerateArray().Select(v => v.GetSingle()).ToArray() : throw new InvalidDataException("The house file is damaged.");
    private static int[] Ints(JsonElement values, int count) => values.GetArrayLength() == count
        ? values.EnumerateArray().Select(v => v.GetInt32()).ToArray() : throw new InvalidDataException("The house file is damaged.");
}
