using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using CDSE.Core;
using CDSE.Core.Archives;
using CDSE.Core.Binary;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tests;

// Damaged or crafted input reads as InvalidDataException, never as a crash, a huge allocation or a file-system error.
[TestClass]
public sealed class BoundaryTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void TruncatedOrInvalidBinaryReadsAsDamage()
    {
        // A zlib stream shorter than its declared length.
        byte[] data = Enumerable.Range(0, 100).Select(i => (byte)i).ToArray();
        using var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true)) zlib.Write(data);
        CollectionAssert.AreEqual(data, Compression.Decode(packed.ToArray(), 3, data.Length));
        var error = Assert.ThrowsExactly<InvalidDataException>(() => Compression.Decode(packed.ToArray(), 3, data.Length + 10));
        Assert.IsFalse(error.IsFileError(), "Damaged data is not a file the user can unlock.");

        Assert.AreEqual(5, ByteReader.ToInt(5));
        Assert.ThrowsExactly<InvalidDataException>(() => ByteReader.ToInt(uint.MaxValue));
        Assert.ThrowsExactly<InvalidDataException>(() => ByteReader.Utf8([0xFF, 0xFE]));

        // A partial texture whose sizes do not fit an int, or that expands to less than its header.
        byte[] dds = new byte[128];
        "DDS "u8.CopyTo(dds);
        BinaryPrimitives.WriteUInt32LittleEndian(dds.AsSpan(32), uint.MaxValue);
        Assert.ThrowsExactly<InvalidDataException>(() => GameArchive.RestorePartialDds(dds, 256));
        Assert.ThrowsExactly<InvalidDataException>(() => GameArchive.RestorePartialDds(dds, 10));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ClientTableOffsetsDoNotWrapAndShortRecordsReadAsDamage()
    {
        // Two records whose offset + size wraps a uint back to the body's length: 0 + 0xFFFFFFF0, then 0xFFFFFFF0 + 0x20 = 0x10.
        static byte[] Entry(uint key, uint offset, uint size) => [.. BitConverter.GetBytes(key), .. BitConverter.GetBytes(1), (byte)'a', .. BitConverter.GetBytes(offset), .. BitConverter.GetBytes(size)];
        byte[] header = [.. BitConverter.GetBytes((ushort)2), .. Entry(1, 0, 0xFFFFFFF0), .. Entry(2, 0xFFFFFFF0, 0x20)];
        Assert.ThrowsExactly<InvalidDataException>(() => ClientTables.Records(header, new byte[0x10]));
        Assert.ThrowsExactly<InvalidDataException>(() => ClientTables.Records16(header, new byte[0x10]));
        Assert.ThrowsExactly<InvalidDataException>(() => ClientTables.Records([.. BitConverter.GetBytes((ushort)1), .. Entry(1, 0, 40)], new byte[20]));

        // The pickup bag is counted from a record's end, which a record under 24 bytes does not have.
        Assert.ThrowsExactly<InvalidDataException>(() => ClientTables.PickupBag(new ClientRecord("short", new byte[10], 0)));
        // A localization key that is not UTF-8.
        byte[] strings = [.. new byte[8], .. BitConverter.GetBytes(2), 0xFF, 0xFE, .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(1)];
        Assert.ThrowsExactly<InvalidDataException>(() => ClientTables.Strings(strings));
    }

    private static byte[] HouseFile(string house) => Encoding.UTF8.GetBytes("""{"format":"CDSE.House","version":1,"house":""" + house + "}");
    private static JsonObject Part(string extra = "") => JsonNode.Parse("""{"$type":"HousingObjectSaveData","_housingObjectKey":17183,"_placementType":1,"_localTransform":[1,1,1,0,0,0,1,0,0,0]""" + extra + "}")!.AsObject();

    [TestMethod]
    [TestCategory("Unit")]
    public void MalformedHousePartsReadAsDamage()
    {
        Assert.AreEqual(1, HouseFiles.Read(HouseFile("""{"_housingObjectSaveDataList":[""" + Part().ToJsonString() + "]}")).Counts.Parts);
        // Each would have thrown something else from Counts, BeyondBox or a turn: a short grid, a null, text for a number, a float, a huge number.
        foreach (string extra in new[] { ",\"_minLocalIndex\":[1,2]", ",\"_maxLocalIndex\":[null,0,0]", ",\"_minLocalIndex\":\"x\"", ",\"_minLocalIndex\":[1.5,0,0]",
            ",\"_minLocalIndex\":[4294967296,0,0]" })
            Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(HouseFile("""{"_housingObjectSaveDataList":[""" + Part(extra).ToJsonString() + "]}")), extra);
        var text = Part();
        text["_placementType"] = "wall";
        Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(HouseFile("""{"_housingObjectSaveDataList":[""" + text.ToJsonString() + "]}")));
        var key = Part();
        key["_housingObjectKey"] = "17183";
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.CountHouse(new JsonObject { ["_housingObjectSaveDataList"] = new JsonArray(key) }));

        // A turn negates grid indexes: int.MinValue has no negative, and the transform must be ten finite numbers.
        static JsonObject House(JsonObject part) => new() { ["_housingObjectSaveDataList"] = new JsonArray(part) };
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.TurnAround(House(Part(",\"_maxLocalIndex\":[-2147483648,0,0]"))));
        var transform = Part();
        transform["_localTransform"]![3] = "x";
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.TurnAround(House(transform)));
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.TurnAround(new JsonObject { ["_customHouseRoomSaveDataList"] = new JsonArray(new JsonObject { ["_localAnchorIndex"] = new JsonArray(1, 2, 3) }) }),
            "An anchor is two numbers.");
        // A negative step turns to its place in 0..7.
        var decoration = Part(",\"_rotationStep\":-6");
        decoration["_placementType"] = 0;
        SaveDocument.TurnAround(House(decoration));
        Assert.AreEqual(6, decoration["_rotationStep"]!.GetValue<int>());
    }

    private static byte[] Layout(string part, int turns = 0)
    {
        byte[] json = Encoding.UTF8.GetBytes("""{"format":"sharehouse-live-layout-v5","editorToSavedQuarterTurns":""" + turns + ""","rooms":[],"pathTiles":[],"parts":[""" + part + "]}");
        return [.. "SHPACK01"u8, .. BitConverter.GetBytes(json.Length), .. new byte[16], .. json];
    }
    private static string Stair(int step = 0, string rotation = "[0,0,0,1]", string min = "[-10,0,-25]") => """
        {"partKey":18109,"editorKind":0,"nativeCategory":10,"rotationStep":
        """ + step + """
        ,"placementType":0,"floorIndex":0,"minGrid":
        """ + min + """
        ,"maxGrid":[0,8,-23],"halfMeterSize":[2,2],"plotRelativeTransform":{"scaleXYZ":[1,1,1],"rotationXYZW":
        """ + rotation + """
        ,"translationXYZ":[0,0,0]},"materialKeys":[],"stair":{"lowerSavedGrid":[-10,0,-24],"upperSavedGrid":[0,8,-24],"lowerFloor":0,"upperFloor":1,
        "instanceCount":8,"width":1,"railingKey":null,"leftRailing":false,"rightRailing":false}}
        """;

    [TestMethod]
    [TestCategory("Unit")]
    public void LayoutFilesCheckTheirArraysStepsAndRowCount()
    {
        static int Step(byte[] file) => ((JsonObject)HouseFiles.Read(file).House["_stairHousingObjectSaveDataList"]![0]!["_housingObjectSaveData"]!)["_rotationStep"]?.GetValue<int>() ?? 0;
        Assert.AreEqual(3, Step(Layout(Stair(step: -1))), "A stair's step stays in 0..3.");
        Assert.AreEqual(1, Step(Layout(Stair(step: -1), turns: 2)));
        foreach (string damaged in new[] { Stair(rotation: "[0,0,1]"), Stair(rotation: "[0,0,0,1,0]"), Stair(min: "[0,0]") })
            Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(Layout(damaged)), damaged);
        string many = string.Join(",", Enumerable.Repeat(Stair(), HouseFiles.MaxRows / 2 + 1));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(Layout(many))).Message, "too many");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ShopFilesCheckTheirSchemaAndRows()
    {
        const string valid = """{"format":"CDSE.Shop","version":1,"shop":1,"trigger":7,"field":3,"types":{"T":[["_a","int32",0,4,0]]},"rows":[]}""";
        Assert.AreEqual(1, ShopFiles.Read(Encoding.UTF8.GetBytes(valid)).Types.Count);
        // A field named twice, no fields, an unknown kind, a fixed field without a size, a number for a name, too many types.
        string manyTypes = "{" + string.Join(",", Enumerable.Range(0, 257).Select(i => $"\"T{i}\":[[\"_a\",\"int32\",0,4,0]]")) + "}";
        foreach (string types in new[] { """{"T":[["_a","int32",0,4,0],["_a","int32",0,4,0]]}""", """{"T":[]}""", """{"T":[["_a","int32",9,4,0]]}""",
            """{"T":[["_a","int32",0,0,0]]}""", """{"T":[[5,"int32",0,4,0]]}""", manyTypes })
            Assert.ThrowsExactly<InvalidDataException>(() => ShopFiles.Read(Encoding.UTF8.GetBytes(valid.Replace("""{"T":[["_a","int32",0,4,0]]}""", types))), types[..Math.Min(40, types.Length)]);

        // A decoration names its trigger as a number; an object, a list or null there is no decoration of this place.
        static ShopLayout Shop(params string[] rows) => new(1, 7, 3, null, JsonNode.Parse("[" + string.Join(",", rows) + "]")!.AsArray(), []);
        var keys = new HashSet<(string, string)> { ("FieldGimmickSaveData", "_parentKey") };
        SaveDocument.CheckShopRows(Shop("""{"$type":"FieldGimmickSaveData","_fieldGimmickSaveDataKey":1,"_housingPlacedGamePlayTriggerInfoKey":7}"""), keys);
        foreach (string trigger in new[] { """{"$type":"X"}""", "[7]", "null", "8" })
            Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.CheckShopRows(Shop("""{"$type":"FieldGimmickSaveData","_fieldGimmickSaveDataKey":1,"_housingPlacedGamePlayTriggerInfoKey":""" + trigger + "}"), keys), trigger);
        // A key field belongs to its type: the same name in another type is a plain number, the key's own type names a missing row.
        const string root = """{"$type":"FieldGimmickSaveData","_fieldGimmickSaveDataKey":1,"_housingPlacedGamePlayTriggerInfoKey":7,""";
        SaveDocument.CheckShopRows(Shop(root + """ "_inner":{"$type":"Other","_parentKey":99}}"""), keys);
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.CheckShopRows(Shop(root + """ "_parentKey":99}"""), keys)).Message, "missing part");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ImportsRejectOversizedFilesBeforeParsing()
    {
        using var temp = new TempFolder();
        string path = temp.Named("oversized.cdse");
        void Check(int limit, Action<string> readFile, Action<byte[]> readBytes, byte[] bytes)
        {
            using (var file = File.Create(path)) file.SetLength(limit + 1L);
            var error = Assert.ThrowsExactly<InvalidDataException>(() => readFile(path));
            StringAssert.Contains(error.Message, "too large");
            Assert.AreEqual(error.Message, Assert.ThrowsExactly<InvalidDataException>(() => readBytes(bytes)).Message);
        }
        byte[] layout = new byte[(64 << 20) + 1];
        Check(64 << 20, p => HouseFiles.Read(p), b => HouseFiles.Read(b), layout);
        Check(64 << 20, p => ShopFiles.Read(p), b => ShopFiles.Read(b), layout);
        Check(4 << 20, p => DyeFiles.Read(p), b => DyeFiles.Read(b), new byte[(4 << 20) + 1]);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void DyeFilesAndCodesAreBoundedAndTyped()
    {
        uint item = GearCatalog.Shared.Dye.First().Key;
        string Dye(string part) => """{"format":"CDSE.Dye","version":1,"items":[{"item":""" + item + ""","parts":[""" + part + "]}]}";
        Assert.AreEqual((byte)127, DyeFiles.Read(Encoding.UTF8.GetBytes(Dye("""{"part":0,"grime":127}""")))[0].Parts[0].Grime);
        // Grime past the save's int8, a part that is not an object, a key or flag of another kind, a missing part number.
        foreach (string damaged in new[] { Dye("""{"part":0,"grime":128}"""), Dye("1"), Dye("""{"part":"0"}"""), Dye("""{"part":0,"hideEmblem":1}"""), Dye("{}"),
            Dye("null"), """{"format":"CDSE.Dye","version":1,"items":[null]}""", """{"format":"CDSE.Dye","version":1,"items":[{"item":null,"parts":[]}]}""",
            """{"format":"CDSE.Dye","version":1,"items":[{"item":1,"parts":{}}]}""" })
            Assert.ThrowsExactly<InvalidDataException>(() => DyeFiles.Read(Encoding.UTF8.GetBytes(damaged)), damaged);
        Assert.ThrowsExactly<InvalidDataException>(() => DyeFiles.FromCode(new string(' ', (8 << 20) + 1)), "A paste far beyond any code is refused before it is copied.");
        using var temp = new TempFolder();
        Assert.ThrowsExactly<ArgumentException>(() => DyeFiles.Write(temp.Named("empty" + CdseFiles.Extension), []));
        Assert.ThrowsExactly<ArgumentException>(() => DyeFiles.ToCode([]));
        Assert.ThrowsExactly<ArgumentException>(() => DyeFiles.ToCode([new(item, "", [new(0, false, 0, 0, 0, 0, 0, 200, false)])]));
        DyeFiles.Write(temp.Named("one" + CdseFiles.Extension), [new(item, "", [])]);
        CollectionAssert.AreEqual(new[] { "one" + CdseFiles.Extension }, Directory.GetFiles(temp.Root).Select(Path.GetFileName).ToArray(), "The temporary file is gone.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RepeatedBlocksAndObjectsWithoutATypeNameReadAsDamage()
    {
        var twice = new BlobWriter([0, 0], ("QuestSaveData", [("_a", "uint32", 0, 4)]));
        twice.Block([1], () => twice.U32(1)).Block([1], () => twice.U32(2));
        byte[] raw = twice.Finish();
        Assert.ThrowsExactly<InvalidDataException>(() => SaveRecords.Read(raw, ParcLayout.Parse(raw), "QuestSaveData"));
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectBytes(ParcLayout.Parse(raw), new JsonObject { ["$type"] = 5 }, 0, "test", texts: false));
    }
}
