using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.App;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using CDSE.Tools;

namespace CDSE.Tests;

[TestClass]
public sealed class SyncTests
{
    // CDSE_GAME names the game folder; without it the tests use the folder the editor finds on its own (the Steam libraries),
    // and a machine without the game reports Inconclusive.
    internal static string InstalledGame()
    {
        string? named = Environment.GetEnvironmentVariable("CDSE_GAME");
        string game = string.IsNullOrWhiteSpace(named) ? SaveLocations.GameFolder(new EditorSettings { AutoGameFolder = true }) : named.Trim();
        return game.Length > 0 && SaveLocations.ValidGame(game) ? game
            : throw new AssertInconclusiveException("The game was not found; set CDSE_GAME to its folder.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ClientTablesRejectTruncationAndDuplicateLocalizedKeys()
    {
        Assert.Throws<InvalidDataException>(() => ClientTables.Records([1, 0], []));
        Assert.Throws<InvalidDataException>(() => ClientTables.Strings([0, 0]));
        using var memory = new MemoryStream(); using var writer = new BinaryWriter(memory);
        for (int i = 0; i < 2; i++)
        {
            writer.Write(0ul); writer.Write(1u); writer.Write(Encoding.UTF8.GetBytes("x"));
            writer.Write(1u); writer.Write(Encoding.UTF8.GetBytes("y"));
        }
        writer.Write(2u);
        Assert.Throws<InvalidDataException>(() => ClientTables.Strings(memory.ToArray()));
        Assert.Throws<InvalidDataException>(() => ClientTables.Strings(memory.ToArray(), new HashSet<string> { "unrelated" }));
        var reader = new ClientReader(new byte[4]);
        Assert.Throws<InvalidDataException>(() => reader.Take(5));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void InspectEntriesRequireACompleteNameAndTrailer()
    {
        byte[] name = "InspectSocket_1"u8.ToArray();
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write(name.Length);
        writer.Write(name);
        writer.Write(new byte[9]);
        writer.Write(42u);
        writer.Write(CollectionCatalogBuilder.ReadAction);
        byte[] entry = bytes.ToArray();
        var found = CollectionCatalogBuilder.Inspected(new("item", entry, 0));
        Assert.AreEqual((42u, CollectionCatalogBuilder.ReadAction), found.Single());
        for (int cut = 1; cut <= 15; cut++)
            Assert.ThrowsExactly<InvalidDataException>(() => CollectionCatalogBuilder.Inspected(new("item", entry[..^cut], 0)));
        foreach (int length in new[] { -1, 0, name.Length - 2, name.Length + 1, int.MaxValue })
        {
            bytes.Position = 0;
            writer.Write(length);
            Assert.ThrowsExactly<InvalidDataException>(() => CollectionCatalogBuilder.Inspected(new("item", bytes.ToArray(), 0)));
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void GearStatusNeedsEightValueBytesUnlessTheLineUsesALevel()
    {
        const uint id = 1234567, status = 1234;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(1); stream.Position = 8; writer.Write(1);
        stream.Position = 48;
        byte[] label = Encoding.UTF8.GetBytes("\uAC00\uB098");
        writer.Write(label.Length); writer.Write(label);
        long line = stream.Position;
        writer.Write(id);
        stream.Position = line + 56;
        writer.Write(3); writer.Write((byte)0); writer.Write(status); writer.Write(2000L);
        byte[] bytes = stream.ToArray();
        var lines = new Dictionary<uint, string> { [id] = "+{Param1}" };
        var patterns = new Dictionary<string, Dictionary<uint, string>> { ["ko"] = lines, ["en"] = lines };
        JsonObject? Read(byte[] data) => GearEffectsBuilder.Line(new("buff", data, 0), 1, new() { [status] = new("status", new byte[10], 0) }, patterns);
        Assert.AreEqual("+2", Read(bytes)!["ko"]!.GetValue<string>());
        Assert.ThrowsExactly<InvalidDataException>(() => Read(bytes[..^1]));
        patterns["ko"][id] = "Lv{Param1}";
        bytes[^8] = 3;
        Assert.AreEqual("Lv3", Read(bytes[..^7])!["ko"]!.GetValue<string>());
    }

    private static (byte[] Header, byte[] Body) Table(bool old, params (uint Key, string Name, byte Payload)[] rows)
    {
        using var header = new MemoryStream(); using var h = new BinaryWriter(header);
        using var body = new MemoryStream(); using var b = new BinaryWriter(body);
        h.Write((ushort)rows.Length);
        uint row = 0;
        foreach (var (key, name, payload) in rows)
        {
            long start = body.Length;
            if (old) { h.Write(key); h.Write((uint)start); b.Write((uint)name.Length); b.Write(Encoding.UTF8.GetBytes(name)); b.Write(key); }
            else { b.Write(key); b.Write(row++); }
            b.Write((byte)0); b.Write(payload);
            if (!old) { h.Write(key); h.Write((uint)name.Length); h.Write(Encoding.UTF8.GetBytes(name)); h.Write((uint)start); h.Write((uint)(body.Length - start)); }
        }
        return (header.ToArray(), body.ToArray());
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ClientTablesRefuseTheOldRecordLayoutAndLetDlcReplaceBaseRecords()
    {
        var (h, b) = Table(true, (7, "Old", 1));
        Assert.Throws<InvalidDataException>(() => ClientTables.Records(h, b));
        var base_ = Table(false, (7, "Base", 1), (8, "Kept", 2));
        var dlc = Table(false, (7, "Dlc", 3), (9, "New", 4));
        var merged = ClientTables.Records([("", base_.Header, base_.Body), (".dlc_01", dlc.Header, dlc.Body)]);
        CollectionAssert.AreEquivalent(new uint[] { 7, 8, 9 }, merged.Keys.ToArray());
        Assert.AreEqual("Dlc", merged[7].Name);
        Assert.AreEqual(3, merged[7].Bytes.Span[merged[7].Prefix]);
        var (badHeader, badBody) = Table(false, (7, "Base", 1)); badBody[^2] = 1;
        Assert.Throws<InvalidDataException>(() => ClientTables.Records(badHeader, badBody));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SyncRejectsOverlappingCacheAndInputFoldersBeforeStaging()
    {
        using var temp = new TempFolder();
        string game = temp.Named("game") + Path.DirectorySeparatorChar;
        string resources = temp.Named("resources");
        foreach (string cache in new[] { game, temp.Root, Path.Combine(game, "cache"), Path.Combine(resources, "cache") })
            Assert.ThrowsExactly<ArgumentException>(() => GameDataSync.Run(game, resources, cache));
        Assert.IsEmpty(Directory.GetFileSystemEntries(temp.Root));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SyncRequiresExclusiveLockBeforeReadingInputs()
    {
        using var temp = new TempFolder();
        string destination = temp.Named("cache");
        // Missing inputs make it observable whether Run reached the game files.
        void Run() => GameDataSync.Run(temp.Named("game"), temp.Named("resources"), destination);

        using (File.Open(destination + ".lock", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            var conflict = Assert.ThrowsExactly<IOException>(Run);
            Assert.AreEqual(unchecked((int)0x80070020), conflict.HResult, conflict.Message);
            Assert.IsEmpty(Directory.GetDirectories(temp.Root));
        }
        Assert.ThrowsExactly<DirectoryNotFoundException>(Run);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void PublishingNewCacheMovesCompleteDirectory()
    {
        using var temp = new TempFolder();
        string stage = temp.Named("stage"), destination = temp.Named("cache");
        Directory.CreateDirectory(Path.Combine(stage, "images"));
        File.WriteAllText(Path.Combine(stage, "images", "sample.png"), "image");
        File.WriteAllText(Path.Combine(stage, "manifest.json"), "manifest");
        GameDataSync.Publish(stage, destination);
        Assert.IsFalse(Directory.Exists(stage));
        Assert.AreEqual("image", File.ReadAllText(Path.Combine(destination, "images", "sample.png")));
        Assert.AreEqual("manifest", File.ReadAllText(Path.Combine(destination, "manifest.json")));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void LockedManifestRestoresReplacedFilesAndRemovesNewFiles()
    {
        using var temp = new TempFolder();
        string stage = temp.Named("stage"), destination = temp.Named("cache");
        Directory.CreateDirectory(stage); Directory.CreateDirectory(destination);
        File.WriteAllText(Path.Combine(destination, "data.json"), "original");
        File.WriteAllText(Path.Combine(destination, "manifest.json"), "original manifest");
        File.WriteAllText(Path.Combine(stage, "data.json"), "replacement");
        File.WriteAllText(Path.Combine(stage, "new.json"), "new");
        File.WriteAllText(Path.Combine(stage, "manifest.json"), "replacement manifest");
        using (File.Open(Path.Combine(destination, "manifest.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var conflict = Assert.ThrowsExactly<IOException>(() => GameDataSync.Publish(stage, destination));
            Assert.AreEqual(unchecked((int)0x80070020), conflict.HResult, conflict.Message);
        }
        // Both moves must have happened before the manifest failed.
        CollectionAssert.AreEqual(new[] { Path.Combine(stage, "manifest.json") }, Directory.GetFiles(stage));
        Assert.AreEqual("original", File.ReadAllText(Path.Combine(destination, "data.json")));
        Assert.IsFalse(File.Exists(Path.Combine(destination, "new.json")));
        Assert.AreEqual("original manifest", File.ReadAllText(Path.Combine(destination, "manifest.json")));
        Assert.IsFalse(Directory.Exists(stage + "-recovery"));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void PublishingRemovesPicturesTheManifestNoLongerLists()
    {
        using var temp = new TempFolder();
        string destination = temp.Named("cache");
        foreach (string name in new[] { "images/knowledge/2.webp", "images/knowledge/1.webp", "images/knowledge/3.webp", "images/knowledge/4.webp", "images/knowledge/notes.txt", "images/custom/1.webp", "data/item_names.json" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(destination, name))!);
            File.WriteAllText(Path.Combine(destination, name), "x");
        }
        var previous = new[] { "images/knowledge/1.webp", "images/knowledge/2.webp", "images/knowledge/3.webp", "data/item_names.json" }
            .ToDictionary(name => name, name => CacheFile.For(Path.Combine(destination, name), GameDataSync.Hash(File.ReadAllBytes(Path.Combine(destination, name)))));
        File.WriteAllText(Path.Combine(destination, "images/knowledge/3.webp"), "y");
        GameDataSync.RemoveUnlisted(destination, previous, new Dictionary<string, CacheFile> { ["images/knowledge/1.webp"] = previous["images/knowledge/1.webp"] });
        Assert.AreEqual("y", File.ReadAllText(Path.Combine(destination, "images/knowledge/3.webp")));
        Assert.IsTrue(File.Exists(Path.Combine(destination, "images/knowledge/4.webp")), "An untracked picture belongs to the user.");
        Assert.IsFalse(File.Exists(Path.Combine(destination, "images/knowledge/2.webp")));
        Assert.IsTrue(File.Exists(Path.Combine(destination, "images/knowledge/1.webp")));
        Assert.IsTrue(File.Exists(Path.Combine(destination, "data/item_names.json")), "Only pictures are cleaned up.");
        Assert.IsTrue(File.Exists(Path.Combine(destination, "images/knowledge/notes.txt")));
        Assert.IsTrue(File.Exists(Path.Combine(destination, "images/custom/1.webp")));
    }

    // ItemRules is process-wide, and loading the test's cache into it must not reach tests running beside this one.
    [TestMethod]
    [TestCategory("Game")]
    [DoNotParallelize]
    public void InstalledGameSyncMatchesShippedMetadataAndReusesValidatedCache()
    {
        string game = InstalledGame();
        using var temp = new TempFolder();
        try
        {
            string destination = temp.Named("cache");
            string resources = Path.Combine(AppContext.BaseDirectory, "resources");
            Assert.IsFalse(GameDataSync.IsCurrent(game, resources, destination));
            var result = GameDataSync.Run(game, resources, destination);
            Assert.IsFalse(result.Reused); Assert.IsTrue(result.Items > 0 && result.Images > 0);
            Assert.IsTrue(Directory.GetFiles(Path.Combine(destination, "images", "characters"), "*.webp").Length > 600);
            Assert.IsTrue(GameDataSync.IsCurrent(game, resources, destination));
            JsonNode Load(string folder, string name) => JsonNode.Parse(File.ReadAllBytes(Path.Combine(folder, name)))!;
            string repository = TestFiles.Resources;
            foreach (string name in new[] { "data/item_names.json", "data/max_enchant_map.json" }.Concat(ClientMetadata.Languages.Keys.Where(c => c != "en").Select(c => $"locale/names_{c}.json")))
                Assert.IsTrue(JsonNode.DeepEquals(Load(repository, name), Load(destination, name)), name);
            foreach (string part in new[] { "items", "stats" })
                Assert.IsTrue(JsonNode.DeepEquals(Load(repository, "data/item_details.json")[part], Load(destination, "data/item_details.json")[part]), part);
            ItemRules.LoadCache(destination);
            var warm = GameDataSync.Run(game, resources, destination);
            Assert.IsTrue(warm.Reused); Assert.AreEqual(0, warm.Decoded); Assert.AreEqual(0, warm.Written);
            byte[] manifest = File.ReadAllBytes(Path.Combine(destination, "manifest.json"));
            Assert.Throws<OperationCanceledException>(() => GameDataSync.Run(game, resources, destination, cancel: new CancellationToken(true)));
            CollectionAssert.AreEqual(manifest, File.ReadAllBytes(Path.Combine(destination, "manifest.json")));
            string metadata = Path.Combine(destination, "data/max_enchant_map.json");
            byte[] valid = File.ReadAllBytes(metadata); File.WriteAllText(metadata, "{}");
            var repair = GameDataSync.Run(game, resources, destination);
            Assert.IsFalse(repair.Reused); CollectionAssert.AreEqual(valid, File.ReadAllBytes(metadata));
            Assert.AreEqual(0, repair.Decoded, "Metadata repair must preserve valid images.");
        }
        finally { ItemRules.Reset(); }
    }

    [TestMethod]
    [TestCategory("Game")]
    public void HouseRotationKnowsEveryPartOfTheInstalledGame()
    {
        string game = InstalledGame();
        var parts = ClientTables.Records16(new CDSE.Core.Archives.GameFiles(game).Tables("housingobjectinfo")).ToDictionary(p => (int)p.Key, p =>
        {
            byte[] fields = p.Value.Reader.Take(27).ToArray();
            return (Category: fields[0], Place: fields[26]);
        });
        Assert.AreEqual(SaveDocument.LastHousingObject, parts.Keys.Max());
        CollectionAssert.AreEquivalent(SaveDocument.Walls.ToArray(), parts.Where(p => p.Value.Category == 2).Select(p => p.Key).ToArray());
        CollectionAssert.AreEquivalent(SaveDocument.Pillars.ToArray(), parts.Where(p => p.Value.Category == 3).Select(p => p.Key).ToArray());
        CollectionAssert.AreEquivalent(parts.Keys.Where(SaveDocument.Hangs).ToArray(), parts.Where(p => p.Value.Place == 2).Select(p => p.Key).ToArray());
    }

    [TestMethod]
    [TestCategory("Game")]
    public void ShippedCatalogsAreWhatTheBuildersReadFromTheInstalledGame()
    {
        string game = InstalledGame();
        JsonNode Load(string name) => JsonNode.Parse(File.ReadAllBytes(Path.Combine(TestFiles.Resources, name)))!;
        var files = new CDSE.Core.Archives.GameFiles(game);
        var source = new ClientSource(files);
        var outputs = KnowledgeCatalogBuilder.Build(source.ForCatalog(), Load)
            .Concat(CharacterCatalogBuilder.Build(source.ForCatalog(), Load))
            .Concat(MapCatalogBuilder.Build(source.ForCatalog(), Load))
            .Concat(SkillCatalogBuilder.Build(source.ForCatalog(), Load))
            .Append(new("data/dlc_content.json", DlcContentBuilder.Build(source.ForCatalog())))
            .Append(new("data/collection_catalog.json", CollectionCatalogBuilder.Build(source.ForCatalog())))
            .Append(new("data/gear_catalog.json", GearCatalogBuilder.Build(files)))
            .Append(new("data/furniture_catalog.json", FurnitureCatalogBuilder.Build(new ClientSource(files))))
            .Append(new("data/learn_sources.json", LearnSourceBuilder.Build(source.ForCatalog())))
            .Append(new("data/challenge_catalog.json", ChallengeCatalogBuilder.Build(new ClientSource(files), Load("data/challenge_catalog.json").AsObject())))
            .Append(new("data/quest_catalog.json", QuestCatalogBuilder.Build(new ClientSource(files))));
        foreach (var (name, node) in outputs)
        {
            var expected = Load(name);
            Assert.IsTrue(JsonNode.DeepEquals(expected, node), name);
            if (expected is JsonObject obj && obj["sourceSha256"] is JsonObject hashes)
                CollectionAssert.AreEqual(hashes.Select(p => p.Key).ToArray(), node["sourceSha256"]!.AsObject().Select(p => p.Key).ToArray(), name);
        }
    }
}
