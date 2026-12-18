using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.Core;
using CDSE.Core.Archives;
using CDSE.Core.Binary;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tests;

// Damaged or crafted input (a save header, a game table, a .cdse file, a pasted code) reads as InvalidDataException, which the
// editor reports as damage; never as a crash, a huge allocation, or a file-system error the user would be told to fix.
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
        // A record that ends past the body.
        Assert.ThrowsExactly<InvalidDataException>(() => ClientTables.Records([.. BitConverter.GetBytes((ushort)1), .. Entry(1, 0, 40)], new byte[20]));

        // The pickup bag is counted from a record's end, which a record under 24 bytes does not have.
        Assert.ThrowsExactly<InvalidDataException>(() => ClientTables.PickupBag(new ClientRecord("short", new byte[10], 0)));
        // A localization key that is not UTF-8.
        byte[] strings = [.. new byte[8], .. BitConverter.GetBytes(2), 0xFF, 0xFE, .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(1)];
        Assert.ThrowsExactly<InvalidDataException>(() => ClientTables.Strings(strings));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HugeQuantitiesAreRefusedBeforeAnyRowIsMade()
    {
        using var temp = new TempFolder();
        var doc = SaveDocument.Open(SyntheticSave.Write(temp, "sword.save", (SyntheticSave.Sword, 1)));
        string before = doc.BlobSha256;
        var sword = doc.Items.Single(i => i.Key == SyntheticSave.Sword);
        Assert.AreEqual(QuantityEffect.Split, SaveDocument.EffectOf(sword, SaveDocument.MaxQuantity));
        // Past the limit as well, a bag numbers at most 65,535 slots: 999,999,998 copies are refused without building them.
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => doc.SetQuantity(sword, SaveDocument.MaxQuantity, allowOverLimit: true)).Message, "empty slots");
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => doc.AddItems([SyntheticSave.Sword], SaveDocument.MaxQuantity, allowOverLimit: true)).Message, "empty slots");
        Assert.AreEqual(before, doc.BlobSha256);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => doc.BagSpace(99), "A bag new items never go to.");

        // A stack already at the top of a ulong: adding wraps neither the quantity nor the slot count.
        var full = SaveDocument.Open(SyntheticSave.Write(temp, "full.save", (SyntheticSave.Stone, ulong.MaxValue)));
        ulong stack = ItemRules.Stack(SyntheticSave.Stone);
        Assert.AreEqual(ulong.MaxValue / stack + 1, SaveDocument.SlotsFor(SyntheticSave.Stone, ulong.MaxValue));
        Assert.AreEqual(0m, full.SlotsToAdd([SyntheticSave.Stone], SaveDocument.MaxQuantity));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => full.AddItems([SyntheticSave.Stone], 1, allowOverLimit: true)).Message, "Quantity");
        var near = SaveDocument.Open(SyntheticSave.Write(temp, "near.save", (SyntheticSave.Stone, SaveDocument.MaxQuantity)));
        Assert.ThrowsExactly<InvalidOperationException>(() => near.AddItems([SyntheticSave.Stone], 1, allowOverLimit: true));
    }

    // One quest document in the quest bag (5) and an inventory (2) that is empty, or was never used and holds no list.
    private static byte[] QuestBagSave(uint document, bool inventoryList)
    {
        var blob = SyntheticSave.InventoryWriter(withMovedItems: true);
        blob.Block([0b11], () =>
        {
            blob.List(2);
            if (inventoryList) blob.Object(1, [0b101], () => { blob.U16(2); blob.List(0); });
            else blob.Object(1, [0b001], () => { blob.U16(2); blob.Bytes(1); });
            blob.Object(1, [0b101], () =>
            {
                blob.U16(5);
                blob.List(1);
                blob.Object(2, [0b1011_1111, 0, 0], () =>
                {
                    blob.U32(1).U64(SyntheticSave.FirstNumber).U32(document).U16(0).U64(1).U16(ushort.MaxValue);
                    blob.List(0);
                    blob.Bytes(1).Bytes(1);
                });
            });
            blob.List(0);
        });
        foreach (int _ in new[] { 4, 5, 6 }) blob.Block([1], () => blob.List(0));
        blob.Block([1], () => { blob.List(1); blob.Object(8, [0b1011], () => blob.U32(77).Bytes(5, 1, 0)); });
        return blob.Finish();
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void QuestDocumentsReleaseIntoAnEmptyOrUnusedInventory()
    {
        uint document = CollectionCatalog.Shared.Items.First(e => e.Quest && e.Base).Key;
        using var temp = new TempFolder();
        foreach (bool inventoryList in new[] { true, false })
        {
            string path = temp.Named($"release-{inventoryList}.save");
            File.WriteAllBytes(path, SaveContainer.Encode(SyntheticSave.Header(), QuestBagSave(document, inventoryList)));
            var doc = SaveDocument.Open(path);
            var held = doc.Items.Single(i => i.Key == document);
            Assert.IsTrue(SaveDocument.InQuestBag(held));
            Assert.IsTrue(doc.ReleasableKeys().Contains(document));
            doc.ReleaseQuestItems([held]);
            var moved = doc.Items.Single(i => i.Number == SyntheticSave.FirstNumber);
            Assert.AreEqual((SyntheticSave.InventoryBag, document, 1UL, 0UL), (moved.Bag, moved.Key, moved.Quantity, (ulong)moved.Slot), inventoryList ? "empty list" : "no list");
            Assert.IsFalse(doc.ReleasableKeys().Contains(document), "The key is listed as moved.");
            doc.Undo();
            Assert.IsTrue(SaveDocument.InQuestBag(doc.Items.Single(i => i.Key == document)));
        }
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
        // Rows are counted while the layout is converted, not after.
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
        // Only what reads back is written.
        using var temp = new TempFolder();
        Assert.ThrowsExactly<ArgumentException>(() => DyeFiles.Write(temp.Named("empty" + CdseFiles.Extension), []));
        Assert.ThrowsExactly<ArgumentException>(() => DyeFiles.ToCode([]));
        Assert.ThrowsExactly<ArgumentException>(() => DyeFiles.ToCode([new(item, "", [new(0, false, 0, 0, 0, 0, 0, 200, false)])]));
        DyeFiles.Write(temp.Named("one" + CdseFiles.Extension), [new(item, "", [])]);
        CollectionAssert.AreEqual(new[] { "one" + CdseFiles.Extension }, Directory.GetFiles(temp.Root).Select(Path.GetFileName).ToArray(), "The temporary file is gone.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void StagesAppendOnTheReplacementThatEndsTheList()
    {
        (string, (string, string, ushort, ushort)[])[] types =
        [
            ("QuestSaveData", [("_stageStateData", "StageStateData", 6, 0), ("_after", "uint32", 0, 4)]),
            ("StageStateData", [("_key", "StageKey", 0, 4), ("_state", "QuestStateType", 2, 1), ("_branchedTime", "uint64", 0, 8)]),
        ];
        var plan = new CheckpointPlan(CheckpointAction.Restart, 1, 2, [], [], [], [], [100u, 101u], [], [], [], [], false);
        foreach (var (existing, restartLast) in new[] { (0, false), (2, false), (2, true) })
        {
            var writer = new BlobWriter(0, types);
            writer.Block([0b11], () =>
            {
                writer.List(existing);
                for (int i = 0; i < existing; i++) writer.Object(1, [0b111], () => writer.U32(10 + (uint)i).Bytes(5).U64(1000));
                writer.U32(7);
            });
            byte[] raw = writer.Finish();
            var layout = ParcLayout.Parse(raw);
            var list = SaveRecords.Read(raw, layout, "QuestSaveData").Fields.Named("_stageStateData");
            var edit = restartLast ? plan with { StartedStages = [11] } : plan;
            var regions = QuestRecovery.StageRegions(raw, layout, list, edit, 5000);
            // Only an edited last row needs to be written in full.
            int last = restartLast ? list.ListElements[^1].StartOffset : list.EndOffset - sizeof(uint);
            CollectionAssert.AreEquivalent((existing == 0 ? new[] { (list.StartOffset + 1, list.EndOffset) } : [(list.StartOffset + 1, list.StartOffset + 5), (last, list.EndOffset)]),
                regions.Select(r => (r.Start, r.End)).ToArray(), existing.ToString());
            // The next field may be rewritten in the same edit; its replacement starts where the list ends.
            var after = SaveRecords.Read(raw, layout, "QuestSaveData").Fields.Named("_after");
            Assert.AreEqual(list.EndOffset, after.StartOffset);
            regions.Add((after.StartOffset, after.EndOffset, _ => [8, 0, 0, 0]));
            byte[] candidate = RecordLists.RewriteRegions(raw, n => new byte[n], regions);
            var edited = ParcLayout.Parse(candidate);
            ParcReader.Validate(candidate, edited);
            var fields = SaveRecords.Read(candidate, edited, "QuestSaveData").Fields;
            if (existing > 0)
                Assert.AreEqual(restartLast ? 2UL : 5UL, fields.Named("_stageStateData").ListElements[1].ChildFields.Named("_state").Scalar(candidate, "QuestStateType", 1));
            CollectionAssert.AreEqual(Enumerable.Range(10, existing).Select(i => (ulong)i).Concat(new[] { 100UL, 101UL }).ToArray(),
                fields.Named("_stageStateData").ListElements.Select(r => r.ChildFields.Named("_key").Scalar(candidate, "StageKey", 4)).ToArray());
            Assert.AreEqual(8UL, fields.Named("_after").Scalar(candidate, "uint32", 4));
        }
        // An action outside the enum is refused before anything is read.
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => QuestRecovery.Plan(null!, (CheckpointAction)99, 1, 1));
    }

    private static byte[] Lobby(ulong counter, ulong marker = 0)
    {
        var lobby = new BlobWriter(0, ("LobbySaveData", [("_generateNo", "int64", 0, 8), ("_marker", "int64", 0, 8)]));
        lobby.Block([3], () => lobby.U64(counter).U64(marker));
        return SaveContainer.Encode(SyntheticSave.Header(), lobby.Finish());
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SavingRequiresAReadableDestinationLobby()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Stone, 120)), lobby = temp.Named("lobby.save");
        File.WriteAllBytes(lobby, Lobby(6000));
        var doc = SaveDocument.Open(save);
        doc.SetQuantity(doc.Items.Single(), 7);
        var original = File.ReadAllBytes(save);
        string edited = doc.BlobSha256;
        void Unchanged(byte[] expected)
        {
            CollectionAssert.AreEqual(original, File.ReadAllBytes(save));
            CollectionAssert.AreEqual(expected, File.ReadAllBytes(lobby));
            Assert.AreEqual((save, edited, true, 1, 0, 1), (doc.SourcePath, doc.BlobSha256, doc.IsDirty, doc.Position, doc.SavedPosition, doc.History.Count));
            Assert.AreEqual(2, Directory.GetFiles(temp.Root).Length);
        }

        byte[] newer = Lobby(7000);
        File.WriteAllBytes(lobby, newer);
        foreach (var share in new[] { FileShare.Delete, FileShare.None })
            foreach (bool backup in new[] { false, true })
            {
                // Delete sharing permits replacement even though the newer counter cannot be read.
                using (new FileStream(lobby, FileMode.Open, FileAccess.Read, share))
                    Assert.Throws<IOException>(() => doc.SaveTo(save, backup));
                Unchanged(newer);
            }
        byte[] damaged = [1, 2, 3];
        File.WriteAllBytes(lobby, damaged);
        Assert.ThrowsExactly<InvalidDataException>(() => doc.SaveTo(save, backup: false));
        Unchanged(damaged);

        File.WriteAllBytes(lobby, newer);
        doc.SaveTo(save);
        Assert.AreEqual(7000UL, SaveDocument.Open(save).GeneratedNumber());
        CollectionAssert.AreEqual(newer, File.ReadAllBytes(lobby));
        Assert.IsNull(doc.LobbyBackup);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void LobbyCreationAndReplacementRefuseDestinationChanges()
    {
        using var temp = new TempFolder();
        string lobby = temp.Named("lobby.save"), prepared = temp.Named("prepared");
        File.WriteAllBytes(prepared, Lobby(6000));
        File.WriteAllBytes(lobby, Lobby(6500));
        var expected = SaveBackups.Hash(lobby);
        byte[] newer = Lobby(7000);
        File.WriteAllBytes(lobby, newer);
        Assert.Throws<IOException>(() => SaveBackups.ReplacePrepared(prepared, lobby, expected, false));
        Assert.Throws<IOException>(() => SaveBackups.ReplacePrepared(prepared, lobby, null, false));
        CollectionAssert.AreEqual(newer, File.ReadAllBytes(lobby));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ConflictingDestinationCannotCreateALobby()
    {
        using var from = new TempFolder();
        using var to = new TempFolder();
        string source = SyntheticSave.Write(from, "save.save"), target = SyntheticSave.Write(to, "save.save");
        File.WriteAllBytes(from.Named("lobby.save"), Lobby(6000));
        var doc = SaveDocument.Open(source);
        var original = File.ReadAllBytes(target);
        Assert.Throws<IOException>(() => doc.SaveTo(target, backup: false, expectedDestinationHash: new byte[32]));
        Assert.IsFalse(File.Exists(to.Named("lobby.save")));
        Assert.Throws<IOException>(() => doc.SaveTo(target));
        CollectionAssert.AreEqual(original, File.ReadAllBytes(target));
        Assert.AreEqual(source, doc.SourcePath);
        Assert.IsFalse(File.Exists(to.Named("lobby.save")));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void LockedDestinationCannotReceiveAnotherSlotsLobby()
    {
        using var from = new TempFolder();
        using var to = new TempFolder();
        string source = SyntheticSave.Write(from, "save.save"), target = SyntheticSave.Write(to, "save.save");
        string lobby = to.Named("lobby.save");
        File.WriteAllBytes(from.Named("lobby.save"), Lobby(6000, 11));
        byte[] original = Lobby(7000, 22);
        File.WriteAllBytes(lobby, original);
        var doc = SaveDocument.Open(source);
        byte[] expected = SaveBackups.Hash(target);
        using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Assert.Throws<IOException>(() => doc.SaveTo(target, false, expected));
            Assert.AreEqual(32, error.HResult & 0xffff, error.ToString());
        }
        CollectionAssert.AreEqual(original, File.ReadAllBytes(lobby));
        CollectionAssert.AreEqual(expected, SaveBackups.Hash(target));
        Assert.AreEqual(source, doc.SourcePath);
        doc.SaveTo(target, expectedDestinationHash: expected);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(doc.LobbyBackup!.Value.Backup));
        CollectionAssert.AreEqual(SaveContainer.Decode(Lobby(7000, 11)).Blob, SaveContainer.Check(lobby).Blob);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SavingPreservesLobbyTrailerEvenWhenTheCounterMustAdvance()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Stone, 30)), lobby = temp.Named("lobby.save");
        File.WriteAllBytes(lobby, Lobby(100));
        var doc = SaveDocument.Open(save);
        byte[] disk = [.. Lobby(100), 10, 20, 30];
        File.WriteAllBytes(lobby, disk);
        doc.SaveTo(save);
        CollectionAssert.AreEqual(disk, File.ReadAllBytes(doc.LobbyBackup!.Value.Backup));
        CollectionAssert.AreEqual(disk[^3..], File.ReadAllBytes(lobby)[^3..]);
        CollectionAssert.AreEqual(SaveContainer.Decode(Lobby(SyntheticSave.FirstNumber)).Blob, SaveContainer.Check(lobby).Blob);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ExternalChangesPreserveBothFilesAndPendingEdits()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Stone, 30)), lobby = temp.Named("lobby.save");
        File.WriteAllBytes(lobby, Lobby(6000, 11));
        var doc = SaveDocument.Open(save);
        doc.SetQuantity(doc.Items.Single(), 20);
        string edited = doc.BlobSha256;
        doc.SetQuantity(doc.Items.Single(), 10);
        doc.Undo();
        byte[] original = File.ReadAllBytes(save), newer = Lobby(6000, 22);
        File.WriteAllBytes(lobby, newer);
        byte[] external = SyntheticSave.Encoded((SyntheticSave.Stone, 40));
        File.WriteAllBytes(save, external);
        StringAssert.Contains(Assert.Throws<IOException>(() => doc.SaveTo(save)).Message, "destination");
        CollectionAssert.AreEqual(external, File.ReadAllBytes(save));
        CollectionAssert.AreEqual(newer, File.ReadAllBytes(lobby));

        File.WriteAllBytes(save, original);
        StringAssert.Contains(Assert.Throws<IOException>(() => doc.SaveTo(save)).Message, "lobby");
        CollectionAssert.AreEqual(newer, File.ReadAllBytes(lobby));
        File.Move(lobby, temp.Named("removed"));
        Assert.Throws<IOException>(() => doc.SaveTo(save));
        Assert.IsFalse(File.Exists(lobby));
        Assert.IsNull(doc.LobbyBackup);
        Assert.AreEqual(2, Directory.GetFileSystemEntries(temp.Root).Length);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(save));
        Assert.AreEqual((save, edited, true, 1, 0, true, true),
            (doc.SourcePath, doc.BlobSha256, doc.IsDirty, doc.Position, doc.SavedPosition, doc.CanUndo, doc.CanRedo));

        byte[] reencoded = [.. Lobby(6000, 11), 10, 20, 30];
        File.WriteAllBytes(lobby, reencoded);
        doc.SaveTo(save);
        CollectionAssert.AreEqual(reencoded, File.ReadAllBytes(lobby));
        Assert.IsNull(doc.LobbyBackup);
        Assert.AreEqual(edited, SaveDocument.Open(save).BlobSha256);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RetryAfterLobbyAdvanceAndLockedSaveReplacement()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Stone, 30)), lobby = temp.Named("lobby.save");
        byte[] original = File.ReadAllBytes(save), before = Lobby(100);
        File.WriteAllBytes(lobby, before);
        var doc = SaveDocument.Open(save);
        doc.SetQuantity(doc.Items.Single(), 20);
        string edited = doc.BlobSha256;
        // Allow the checks and both backups, but deny replacement of the main file.
        using (File.Open(save, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Assert.Throws<IOException>(() => doc.SaveTo(save));
            Assert.AreEqual(32, error.HResult & 0xffff, error.ToString());
        }
        CollectionAssert.AreEqual(original, File.ReadAllBytes(save));
        CollectionAssert.AreEqual(original, File.ReadAllBytes(SaveBackups.List(save).Single()));
        CollectionAssert.AreEqual(before, File.ReadAllBytes(doc.LobbyBackup!.Value.Backup));
        byte[] advanced = File.ReadAllBytes(lobby);
        CollectionAssert.AreEqual(SaveContainer.Decode(Lobby(SyntheticSave.FirstNumber)).Blob, SaveContainer.Decode(advanced).Blob);
        Assert.AreEqual((edited, true, 0, 1), (doc.BlobSha256, doc.IsDirty, doc.SavedPosition, doc.Position));
        doc.SaveTo(save, backup: false);
        Assert.IsNull(doc.LobbyBackup);
        Assert.IsFalse(doc.IsDirty);
        Assert.AreEqual(doc.Position, doc.SavedPosition);
        Assert.AreEqual(edited, SaveDocument.Open(save).BlobSha256);
        Assert.IsEmpty(Directory.GetFiles(temp.Root, ".prepared-*"));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void NewNumbersNeverIssueTheReservedMaximumOrWrapToZero()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Sword, 1)), lobby = temp.Named("lobby.save");
        File.WriteAllBytes(lobby, Lobby(ulong.MaxValue - 2));
        var doc = SaveDocument.Open(save);
        CollectionAssert.AreEqual(new[] { ulong.MaxValue - 1 }, doc.NewNumbers(1));
        string original = doc.BlobSha256;
        Assert.ThrowsExactly<InvalidOperationException>(() => doc.SetQuantity(doc.Items.Single(), 3));
        Assert.AreEqual((original, false, 0, 0), (doc.BlobSha256, doc.IsDirty, doc.History.Count, doc.Position));

        foreach (ulong counter in new[] { ulong.MaxValue - 1, ulong.MaxValue })
        {
            File.WriteAllBytes(lobby, Lobby(counter));
            doc = SaveDocument.Open(save);
            Assert.IsEmpty(doc.NewNumbers(0));
            Assert.ThrowsExactly<InvalidOperationException>(() => doc.NewNumbers(1));
            Assert.ThrowsExactly<InvalidOperationException>(() => doc.NewNumbers(2));
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void StageAppendPreservesUntouchedIndexedDataAndHandlesLastRowEdits()
    {
        var writer = new BlobWriter(0,
            ("QuestSaveData", [("_stageStateData", "StageStateData", 6, 0), ("_after", "uint32", 0, 4)]),
            ("StageStateData", [("_key", "StageKey", 0, 4), ("_state", "QuestStateType", 2, 1), ("_branchedTime", "uint64", 0, 8),
                ("_completedTime", "uint64", 0, 8), ("_completedCount", "uint16", 0, 2), ("_indexed", "Extra", 7, 0)]),
            ("Extra", [("_value", "uint32", 0, 4)]));
        writer.Block([3], () =>
        {
            writer.List(2);
            writer.Object(1, [0b011111], () => writer.U32(10).Bytes(5).U64(1).U64(2).U16(1).Bytes(1));
            writer.Object(1, [0b100111], () =>
            {
                writer.U32(11).Bytes(2).U64(1).List(1, 9);
                writer.Object(2, [1], () => writer.U32(42), 8);
            });
            writer.U32(7);
        });
        byte[] raw = writer.Finish(), original = raw.ToArray();
        var layout = ParcLayout.Parse(raw);
        ParcReader.Validate(raw, layout);
        var fields = SaveRecords.Read(raw, layout, "QuestSaveData").Fields;
        var list = fields.Named("_stageStateData");
        var after = fields.Named("_after");
        var plan = new CheckpointPlan(CheckpointAction.Restart, 1, 2, [], [], [], [10], [100], [], [], [], [], false);

        // A kind-7 list cannot round-trip through ObjectJson. Editing that row must still fail.
        Assert.ThrowsExactly<InvalidDataException>(() => QuestRecovery.StageRegions(raw, layout, list, plan with { StartedStages = [11] }, 5000));
        foreach (bool deleteLast in new[] { false, true })
        {
            var edit = deleteLast ? plan with { DeletedStages = [11] } : plan;
            var regions = QuestRecovery.StageRegions(raw, layout, list, edit, 5000);
            regions.Add((after.StartOffset, after.EndOffset, _ => [8, 0, 0, 0]));
            byte[] candidate = RecordLists.RewriteRegions(raw, n => new byte[n], regions);
            var updated = ParcLayout.Parse(candidate);
            ParcReader.Validate(candidate, updated);
            var result = SaveRecords.Read(candidate, updated, "QuestSaveData").Fields;
            var rows = result.Named("_stageStateData").ListElements;
            CollectionAssert.AreEqual(deleteLast ? new ulong[] { 10, 100 } : [10, 11, 100],
                rows.Select(r => r.ChildFields.Named("_key").Scalar(candidate, "StageKey", 4)).ToArray());
            Assert.IsFalse(rows[0].ChildFields.Named("_completedTime").Present);
            Assert.AreEqual(5000UL, rows[^1].ChildFields.Named("_branchedTime").Scalar(candidate, "uint64", 8));
            Assert.AreEqual(8UL, result.Named("_after").Scalar(candidate, "uint32", 4));
            if (!deleteLast)
            {
                Assert.IsLessThan(list.ListElements[1].StartOffset, rows[1].StartOffset);
                var extra = rows[1].ChildFields.Named("_indexed").ListElements.Single();
                Assert.AreEqual(8UL, BinaryPrimitives.ReadUInt64LittleEndian(candidate.AsSpan(extra.ChildPayloadOffset - 12)));
                Assert.AreEqual(42UL, extra.ChildFields.Named("_value").Scalar(candidate, "uint32", 4));
            }
        }
        CollectionAssert.AreEqual(original, raw);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void EmptyInventoriesAndUnreadableLobbiesOpen()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save"), lobby = temp.Named("lobby.save");
        // No item holds a number, so the lobby's counter is the last one handed out.
        File.WriteAllBytes(lobby, Lobby(1234));
        var doc = SaveDocument.Open(save);
        Assert.AreEqual(1234UL, doc.GeneratedNumber());
        CollectionAssert.AreEqual(new[] { 1235UL, 1236UL }, doc.NewNumbers(2));
        // A lobby the game holds open, or a damaged one, leaves the save without one.
        using (new FileStream(lobby, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.IsNull(SaveDocument.Open(save).GeneratedNumber());
        File.WriteAllBytes(lobby, [1, 2, 3]);
        Assert.IsNull(SaveDocument.Open(save).GeneratedNumber());
        // Without a lobby an empty inventory has no number to count down from.
        File.Delete(lobby);
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => SaveDocument.Open(save).NewNumbers(1)).Message, "free number");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SmallGuardsRefuseOutOfRangeInput()
    {
        uint dyed = GearCatalog.Shared.Dye.First().Key;
        Assert.AreEqual('-', GearCatalog.Shared.MaterialOf(dyed, -1));
        Assert.AreEqual('-', GearCatalog.Shared.MaterialOf(dyed, GearCatalog.DyeParts));
        uint mercenary = GearCatalog.Shared.Outfits.Characters.Keys.FirstOrDefault();
        Assert.IsFalse(GearCatalog.Shared.CanDress(mercenary, -1, GearCatalog.Shared.Wearables.Keys.First()));
        Assert.AreEqual(0, GearCatalog.Shared.OutfitTypes(-1).Length);

        Assert.AreEqual(2u << 16 | 6u << 8 | 1u, SaveDocument.ParseGameVersion("2.06.01"));
        foreach (string version in new[] { "2.06", "2.06.01.1", "2.256.0", "2.x.0", "-1.0.0", "" })
            Assert.ThrowsExactly<FormatException>(() => SaveDocument.ParseGameVersion(version), version);

        var clock = new FieldClock(11226395028);
        Assert.AreEqual(new TimeSpan(23, 59, 35), clock.At(clock.Days, 23, 59).TimeOfDay);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => clock.At(0, 24, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => clock.At(0, 0, 60));

        // Two blocks of one name, and an object whose type is not text.
        var twice = new BlobWriter([0, 0], ("QuestSaveData", [("_a", "uint32", 0, 4)]));
        twice.Block([1], () => twice.U32(1)).Block([1], () => twice.U32(2));
        byte[] raw = twice.Finish();
        Assert.ThrowsExactly<InvalidDataException>(() => SaveRecords.Read(raw, ParcLayout.Parse(raw), "QuestSaveData"));
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.ObjectBytes(ParcLayout.Parse(raw), new JsonObject { ["$type"] = 5 }, 0, "test", texts: false));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void PruningLeavesALockedOldBackup()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "prune.save");
        string folder = SaveBackups.DirectoryFor(save);
        Directory.CreateDirectory(folder);
        string old = Path.Combine(folder, "prune.save.20000101_000000.bak");
        File.WriteAllBytes(old, [1]);
        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            string? made = SaveBackups.Create(save, retention: 1);
            Assert.IsTrue(File.Exists(made), "The backup is made although an older one cannot be removed yet.");
        }
        Assert.IsTrue(File.Exists(old));
        SaveBackups.Create(save, retention: 1);
        Assert.IsFalse(File.Exists(old), "The next backup removes it.");
    }
}
