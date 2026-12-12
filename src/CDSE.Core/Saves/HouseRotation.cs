using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    internal const int LastHousingObject = 18378;
    internal static readonly HashSet<int> Walls = [16960, 16961, 16967, 16968, 16969, 16970, 16971, 16972, 16973, 16974, 16975, 16976, 17957, 18118, 18119, 18120, 18121, 18322];
    internal static readonly HashSet<int> Pillars = [17898, 17899, 17900, 17901, 17902, 17903, 18091, 18092];
    internal static bool Hangs(int key) => key is >= 17084 and <= 17086 or 17093 or 17094 or >= 17096 and <= 17101 or >= 17105 and <= 17107 or 17171
        or >= 17227 and <= 17304 or >= 17910 and <= 17912 or 18201 or 18224 or 18225 or 18345;
    private const int LandingDepth = 2;

    public static string? RotationBlock(HousingPlot plot) => plot.Counts.CurvedWalls > 0 ? "curved" : plot.Counts.Holes > 0 ? "holes" : plot.Counts.Newer > 0 ? "newer" : null;

    public HousingPlot[] RotateHouse(uint plot, bool allowOverLimit = false)
    {
        var layout = ExportHouse(plot);
        if (ReadHousing().Single(p => p.Key == plot) is var target && RotationBlock(target) is not null) throw new InvalidOperationException("This house holds parts that cannot be turned.");
        var turned = (JsonObject)layout.House.DeepClone();
        TurnAround(turned);
        return ImportHouse(plot, layout with { House = (JsonObject)JsonNode.Parse(turned.ToJsonString())! }, allowOverLimit);
    }

    internal static void TurnAround(JsonObject house)
    {
        IEnumerable<JsonObject> Rows(string list) => house[list] is JsonArray rows ? rows.OfType<JsonObject>() : [];
        foreach (var part in Rows("_housingObjectSaveDataList")) TurnPart(part, 8);
        foreach (string list in new[] { "_fenceHousingObjectSaveDataList", "_roofHousingObjectSaveDataList" })
            foreach (var row in Rows(list)) TurnPart(Nested(row), 8);
        foreach (var row in Rows("_stairHousingObjectSaveDataList"))
        {
            int[] lower = Ints(row, "_stairLocalLowerLandingIndex", 3), upper = Ints(row, "_stairLocalUpperLandingIndex", 3);
            var part = Nested(row);
            int[] min = Ints(part, "_minLocalIndex", 3), max = Ints(part, "_maxLocalIndex", 3);
            bool alongZ = lower[0] == upper[0];
            int wide = alongZ ? Width(min[0], max[0]) : LandingDepth, deep = alongZ ? LandingDepth : Width(min[2], max[2]);
            SetInts(row, "_stairLocalLowerLandingIndex", [Mirror(lower[0], wide), lower[1], Mirror(lower[2], deep)]);
            SetInts(row, "_stairLocalUpperLandingIndex", [Mirror(upper[0], wide), upper[1], Mirror(upper[2], deep)]);
            TurnPart(part, 4);
        }
        foreach (var room in Rows("_customHouseRoomSaveDataList"))
        {
            int[] anchor = Ints(room, "_localAnchorIndex", 2);
            SetInts(room, "_localAnchorIndex", [Mirror(anchor[0], 1), Mirror(anchor[1], 1)]);
        }
        foreach (var grid in Rows("_housingPlacedPathSubGridSaveDataList"))
        {
            int[] index = Ints(grid, "_subGridIndex", 2);
            SetInts(grid, "_subGridIndex", [Mirror(index[0], 1), Mirror(index[1], 1)]);
            if (grid["_placedHousingObjectKeyList"] is JsonArray cells)
                grid["_placedHousingObjectKeyList"] = new JsonArray(cells.Reverse().Select(c => c?.DeepClone()).ToArray());
        }
    }

    private static JsonObject Nested(JsonObject row) => row["_housingObjectSaveData"] as JsonObject ?? throw new InvalidDataException("A house part has no object.");
    // House JSON comes from files as well as saves: every number a turn or a count reads is checked here, so a damaged file reads as
    // InvalidDataException rather than failing inside the arithmetic. A field the game left out is 0.
    internal static int JsonInt(JsonNode? node, string name) => node is JsonValue v && v.TryGetValue<int>(out int value) ? value
        : throw new InvalidDataException($"A house part's {name} is not a whole number.");
    internal static int OptionalInt(JsonObject o, string name) => o[name] is { } node ? JsonInt(node, name) : 0;
    internal static int[] Ints(JsonObject o, string name, int count)
    {
        if (o[name] is null) return new int[count];
        if (o[name] is not JsonArray { } a || a.Count != count) throw new InvalidDataException($"A house part's {name} does not hold {count} numbers.");
        return a.Select(v => JsonInt(v, name)).ToArray();
    }
    private static float JsonFloat(JsonNode? node) => node is JsonValue v && v.TryGetValue<float>(out float value) && float.IsFinite(value) ? value
        : throw new InvalidDataException("A house part's transform is not a finite number.");
    // -value - width, the index of a cell mirrored through the plot's centre; one that leaves the int range is damage.
    private static int Mirror(int value, int width) => InGrid(-(long)value - width);
    private static int Width(int min, int max) => InGrid((long)max - min);
    private static int InGrid(long value) => value is >= int.MinValue and <= int.MaxValue ? (int)value : throw new InvalidDataException("A house part lies outside the grid.");

    private static void SetInts(JsonObject o, string name, int[] values)
    {
        if (values.All(v => v == 0)) o.Remove(name);
        else o[name] = new JsonArray(values.Select(v => (JsonNode)v).ToArray());
    }

    private static void TurnPart(JsonObject part, int steps)
    {
        int[] min = Ints(part, "_minLocalIndex", 3), max = Ints(part, "_maxLocalIndex", 3);
        SetInts(part, "_minLocalIndex", [Mirror(max[0], 0), min[1], Mirror(max[2], 0)]);
        SetInts(part, "_maxLocalIndex", [Mirror(min[0], 0), max[1], Mirror(min[2], 0)]);
        int key = OptionalInt(part, "_housingObjectKey");
        if (part["_localTransform"] is not JsonArray { Count: 10 } t) throw new InvalidDataException("A house part has no transform.");
        float[] v = t.Select(JsonFloat).ToArray();
        (v[7], v[9]) = (-v[7], -v[9]);
        if (Walls.Contains(key))
        {
            if (part["_textureHousingObjectKeyList"] is JsonArray { Count: 2 } sides)
                part["_textureHousingObjectKeyList"] = new JsonArray(sides[1]?.DeepClone(), sides[0]?.DeepClone());
        }
        else if (!Pillars.Contains(key))
        {
            if (OptionalInt(part, "_placementType") == 0 && !Hangs(key))
            {
                int step = (int)(((OptionalInt(part, "_rotationStep") + (long)steps / 2) % steps + steps) % steps);
                if (step == 0) part.Remove("_rotationStep"); else part["_rotationStep"] = step;
            }
            (v[3], v[4], v[5], v[6]) = (v[5], v[6], -v[3], -v[4]);
        }
        part["_localTransform"] = new JsonArray(v.Select(n => (JsonNode)(n == 0 ? 0f : n)).ToArray());
    }
}
