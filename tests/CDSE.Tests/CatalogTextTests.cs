using System.IO;
using System.Reflection;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.App;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tests;

// The text the editor shows for game keys, and the catalog files it reads them from. CDSE.App keeps its text helpers internal
// and gives tests no access to them, so App.Call reaches them by name; a renamed helper fails here, not silently.
[TestClass]
public sealed class CatalogTextTests
{
    private static class App
    {
        internal static object? Call(string type, string method, params object[] arguments) =>
            (typeof(ItemCatalog).Assembly.GetType("CDSE.App." + type, throwOnError: true)!
                .GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, arguments.Select(a => a.GetType()).ToArray())
                ?? throw new AssertFailedException($"{type}.{method} not found.")).Invoke(null, arguments);
        internal static string Text(object? record, string property) =>
            (string)(record ?? throw new AssertFailedException("No record.")).GetType().GetProperty(property)!.GetValue(record)!;
    }

    private static (uint Key, string Name, string Display) FirstKnowledge()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(CatalogFiles.Resources, "data", "knowledge_keys_all.json")));
        var row = json.RootElement[0];
        return (row.GetProperty("key").GetUInt32(), row.GetProperty("name").GetString()!, row.GetProperty("display_name").GetString()!);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void GameTextResolvesKnowledgeAndItemReferencesAndKeepsTheFallback()
    {
        string Display(string text) => (string)App.Call("GameText", "Display", text)!;
        var (key, name, _) = FirstKnowledge();
        string knowledge = App.Text(App.Call("KnowledgeText", "Get", key), "Name");
        Assert.AreEqual("plain text", Display("plain text"));
        Assert.AreEqual($"<{knowledge}>", Display($"<{{StaticInfo:Knowledge:{name}#fallback}}>"));
        Assert.AreEqual("대체", Display("{StaticInfo:Knowledge:No_Such_Knowledge#대체}"), "An unknown reference shows its own text.");
        var item = ItemCatalog.Shared.Choices.First(c => c.InternalName.Length > 0);
        Assert.AreEqual(item.Name, Display($"{{staticinfo:item:{item.InternalName}#x}}"), "References match whatever their case.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void KnowledgeCharacterAndQuestTextNameKnownKeysAndFallBackForUnknownOnes()
    {
        var (key, name, _) = FirstKnowledge();
        var knowledge = App.Call("KnowledgeText", "Get", key);
        Assert.AreEqual(name, App.Text(knowledge, "InternalName"));
        Assert.IsTrue(App.Text(knowledge, "Name").Length > 0);
        Assert.IsNull(App.Call("KnowledgeText", "Find", uint.MaxValue));
        var descriptions = KnowledgeCatalog.Shared.Characters.Values.Take(50)
            .Select(k => App.Call("KnowledgeText", "Find", k)).OfType<object>().Select(t => App.Text(t, "Description")).ToArray();
        Assert.IsTrue(descriptions.Any(d => d.Length > 0));
        Assert.IsFalse(descriptions.Any(d => d.Contains('<') || d.Contains("{StaticInfo:", StringComparison.OrdinalIgnoreCase)), "Descriptions show no markup.");

        Assert.AreEqual("Kliff", App.Text(App.Call("CharacterText", "Get", 1u), "InternalName"));
        Assert.IsTrue(App.Text(App.Call("CharacterText", "Get", 1u), "Name").Length > 0);
        Assert.AreEqual(Tr.Format("mercenary.unknown", ("character_key", uint.MaxValue)), App.Text(App.Call("CharacterText", "Get", uint.MaxValue), "Name"));

        Assert.AreEqual(uint.MaxValue.ToString(), App.Call("QuestText", "Quest", uint.MaxValue));
        Assert.AreEqual(uint.MaxValue.ToString(), App.Call("QuestText", "Mission", uint.MaxValue));
        var quest = QuestCatalog.Shared.Quests.First().Value;
        string shown = (string)App.Call("QuestText", "Quest", quest.Key)!;
        Assert.AreEqual(App.Call("GameText", "Display", QuestCatalog.Text(Tr.Language, quest.Name, quest.NameKo, quest.Names, quest.InternalName)), shown);
        Assert.AreEqual(Tr.Text("Completed"), App.Call("QuestText", "Status", QuestStatus.Completed));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ItemCatalogNamesCategoriesAndStacksItems()
    {
        var catalog = ItemCatalog.Shared;
        Assert.AreEqual($"Item {uint.MaxValue}", catalog.Name(uint.MaxValue), "An unknown item keeps its key.");
        Assert.AreEqual("", catalog.InternalName(uint.MaxValue));
        Assert.IsTrue(catalog.Name(SyntheticSave.Stone).Length > 0);
        Assert.AreEqual((50UL, 1UL), (catalog.MaxStack(SyntheticSave.Stone), catalog.MaxStack(SyntheticSave.Sword)));
        Assert.AreEqual(0UL, catalog.MaxStack(uint.MaxValue));
        Assert.IsTrue(catalog.IsCurrency(1) && !catalog.IsCurrency(SyntheticSave.Stone));
        var named = catalog.Choices.First(c => c.InternalName.Length > 0);
        Assert.AreEqual(named.Name, catalog.Name(named.Key));
        Assert.AreEqual(named.InternalName, catalog.InternalName(named.Key));
        Assert.AreEqual(catalog.Choices.Length, catalog.Choices.Select(c => c.Key).Distinct().Count(), "Each item is listed once.");
        Assert.IsTrue(catalog.Choices.All(c => c.Name.Length > 0));
    }

    // The game data cache beside the program is process-wide, as are the catalogs read from it.
    [TestMethod]
    [TestCategory("Unit")]
    [DoNotParallelize]
    public void CatalogFilesUseAValidCacheAndFallBackToTheShippedData()
    {
        string cache = CatalogFiles.Cache;
        string language = Tr.Language;
        Assert.IsFalse(Directory.Exists(cache), "The test output folder holds no synced data.");
        CatalogFiles.Reload();
        Assert.IsFalse(CatalogFiles.Synced);
        Assert.AreEqual(Path.Combine(CatalogFiles.Resources, "data/item_names.json"), CatalogFiles.Find("data/item_names.json"));
        try
        {
            Directory.CreateDirectory(Path.Combine(cache, "data"));
            string items = Path.Combine(cache, "data/item_names.json");
            void WriteStone(int stack) => File.WriteAllText(items, JsonSerializer.Serialize(
                new { items = new[] { new { itemKey = SyntheticSave.Stone, name = "Stone", maxStack = stack, socketLimit = 2 } } }));
            WriteStone(60);
            File.WriteAllText(Path.Combine(cache, "data/max_enchant_map.json"), "{}");
            Assert.IsNull(CatalogFiles.TryReload());
            Assert.IsFalse(CatalogFiles.Synced, "A cache without its manifest is not used.");
            File.WriteAllText(Path.Combine(cache, "manifest.json"), "{}");
            Assert.IsNull(CatalogFiles.TryReload());
            Assert.IsTrue(CatalogFiles.Synced);
            Assert.AreEqual(Path.Combine(cache, "data/item_names.json"), CatalogFiles.Find("data/item_names.json"));
            Assert.AreEqual(Path.Combine(CatalogFiles.Resources, "data/gear_catalog.json"), CatalogFiles.Find("data/gear_catalog.json"), "A file the cache lacks comes from the shipped data.");
            Assert.AreEqual(60UL, ItemCatalog.Shared.MaxStack(SyntheticSave.Stone));
            string icon = Path.Combine(cache, "images/items", $"{SyntheticSave.Stone}.webp");
            Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
            Directory.CreateDirectory(Path.Combine(cache, "locale"));
            File.WriteAllText(Path.Combine(cache, "locale/names_ko.json"), """{"test":{"key":"synced"}}""");
            Tr.SetLanguage("ko");
            using (var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Crimson, 8, 8)) image.Write(icon);
            void Load()
            {
                WriteStone(77);
                CatalogFiles.Reload();
                Assert.AreEqual(77UL, ItemRules.Stack(SyntheticSave.Stone));
                Assert.AreEqual(77UL, ItemCatalog.Shared.MaxStack(SyntheticSave.Stone));
                Assert.AreEqual(2, ItemRules.Sockets(SyntheticSave.Stone));
                Assert.AreEqual("synced", Tr.Name("test", "key", "fallback"));
                Assert.IsNotNull(ItemImages.Get(SyntheticSave.Stone, 4));
            }
            void Shipped()
            {
                Assert.IsFalse(CatalogFiles.Synced);
                Assert.AreEqual(50UL, ItemRules.Stack(SyntheticSave.Stone));
                Assert.AreEqual(50UL, ItemCatalog.Shared.MaxStack(SyntheticSave.Stone));
                Assert.AreEqual(0, ItemRules.Sockets(SyntheticSave.Stone));
                Assert.AreEqual("fallback", Tr.Name("test", "key", "fallback"));
                Assert.IsNull(ItemImages.Get(SyntheticSave.Stone, 4));
            }
            Load();
            File.Delete(Path.Combine(cache, "manifest.json"));
            CatalogFiles.Reload();
            Shipped();
            string StoneName() => ItemCatalog.Shared.Choices.Single(c => c.Key == SyntheticSave.Stone).Name;
            string korean = StoneName();
            Tr.SetLanguage("en");
            Assert.AreNotEqual(korean, StoneName());
            Tr.SetLanguage("ko");
            Assert.AreEqual(korean, StoneName());
            File.WriteAllText(Path.Combine(cache, "manifest.json"), "{}");
            Load();
            File.WriteAllText(items, "{");
            Assert.Throws<JsonException>(CatalogFiles.Reload);
            Shipped();
            Load();
            CatalogFiles.ClearCache();
            Shipped();
            Assert.IsFalse(Directory.Exists(cache) || CatalogFiles.Synced);
        }
        finally
        {
            Tr.SetLanguage(language);
            if (Directory.Exists(cache)) Directory.Delete(cache, true);
            CatalogFiles.Reload();
        }
    }
}
