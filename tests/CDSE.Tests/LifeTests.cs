using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.App;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class LifeTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void BusinessCatalogNamesEveryRegionInEveryLanguage()
    {
        var catalog = ManagementCatalog.Shared;
        Assert.AreEqual(18, catalog.Shops.Length);
        Assert.IsTrue(catalog.Shops.All(s => s.Kind != "festival" && s.MaxLevel == 5));
        foreach (var shop in catalog.Shops)
            foreach (string language in new[] { "ko", "en", "ja", "ru", "fr", "de", "es", "pt" })
                Assert.IsTrue(catalog.Regions[shop.Region].ContainsKey(language), $"{shop.Key} {language}");
        Assert.AreEqual("에르난드", catalog.RegionName("Her", "ko"));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void FieldClockReadsAsTheGameShowsIt()
    {
        // A 2.04.08 save's clock, day 148 at 11:56:35. A save (13714949388) and the same save moved forward (13752906888) showed
        // 10:17 and 20:50 in the game, a few minutes after loading.
        var sample = new FieldClock(11226395028);
        Assert.AreEqual((148UL, new TimeSpan(11, 56, 35)), (sample.Days, sample.TimeOfDay));
        Assert.AreEqual((new TimeSpan(10, 12, 29), new TimeSpan(20, 45, 6)), (new FieldClock(13714949388).TimeOfDay, new FieldClock(13752906888).TimeOfDay));
        for (ulong s = 0; s < 86400; s += 1799) Assert.AreEqual(s, FieldClock.FromSeconds(181 * 86400 + s).SecondOfDay, "Shown seconds and raw values convert both ways.");
    }

    // The housing book's five top tabs hold every sub tab, and every part is in a sub tab, costs camp currencies and brings stats.
    [TestMethod]
    [TestCategory("Unit")]
    public void FurnitureCatalogNamesEveryTabAndStatInEveryLanguage()
    {
        var catalog = FurnitureCatalog.Shared;
        string[] languages = ["ko", "en", "ja", "ru", "fr", "de", "es", "pt"];
        CollectionAssert.AreEqual(new[] { "가구", "장식", "조명", "야외", "특수" }, catalog.Groups.Where(g => g.Parent == 0).Select(g => FurnitureCatalog.Name(g.Names, "ko")).ToArray());
        CollectionAssert.AreEqual(new[] { "접객", "벌목", "대장술", "제련", "공예", "요리", "직조" }, catalog.Stats.Select(s => FurnitureCatalog.Name(s.Names, "ko")).ToArray());
        foreach (var names in catalog.Groups.Select(g => g.Names).Concat(catalog.Stats.Select(s => s.Names)))
            foreach (string language in languages) Assert.IsTrue(names.ContainsKey(language), language);
        var stats = catalog.Stats.Select(s => s.Key).ToHashSet();
        Assert.AreEqual(catalog.Furniture.Length, catalog.Furniture.Select(f => f.Key).Distinct().Count());
        foreach (var part in catalog.Furniture)
        {
            Assert.IsTrue(catalog.Group(part.Group) is { Parent: > 0 }, $"{part.Key}");
            Assert.IsTrue(part.Cost.Length > 0 && part.Cost.All(c => c[0] is >= 11 and <= 15 && c[1] > 0), $"{part.Key}");
            Assert.IsTrue(part.Stats is { Length: > 0 } && part.Stats.All(s => stats.Contains(s[0]) && s[1] > 0), $"{part.Key}");
        }
        // As the game shows them: a masterwork picture and an outhouse.
        var picture = catalog.Furniture.Single(f => f.Item == 1004364);
        Assert.AreEqual((16968, 2190UL, 21U), ((int)picture.Group, picture.Cost.Single()[1], picture.Stat(1000079)));
        var outhouse = catalog.Furniture.Single(f => f.Item == 1005279);
        Assert.AreEqual((31600UL, 35U, 17U, false), (outhouse.Cost.Single()[1], outhouse.Stat(1000056), outhouse.Stat(1000057), outhouse.Base));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void DamagedShopFilesReadAsDamage()
    {
        const string valid = """{"format":"CDSE.Shop","version":1,"shop":1,"trigger":2,"field":3,"types":{},"rows":[]}""";
        Assert.AreEqual(0, ShopFiles.Read(Encoding.UTF8.GetBytes(valid)).Rows.Count);
        // A key given twice, a number out of range, a missing value, a short field, a type not named as the game names them, not JSON.
        foreach (string damaged in new[]
        {
            valid.Replace("\"rows\":[]", "\"rows\":[],\"rows\":[]"), valid.Replace("\"shop\":1", "\"shop\":-1"), valid.Replace("\"shop\":1,", ""),
            valid.Replace("\"types\":{}", "\"types\":{\"T\":[[\"_a\",\"int32\",0,4]]}"), valid.Replace("\"rows\":[]", "\"rows\":[{\"$type\":\"bad name\"}]"), "not json",
        })
            Assert.ThrowsExactly<InvalidDataException>(() => ShopFiles.Read(Encoding.UTF8.GetBytes(damaged)), damaged);
    }
}
