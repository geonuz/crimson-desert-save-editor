using System.IO;
using System.Text;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
[TestCategory("Unit")]
public sealed class DyeTests
{
    [TestMethod]
    public void DyeMountAndOutfitCatalogIsConsistent()
    {
        var catalog = GearCatalog.Shared;
        Assert.IsTrue(catalog.Dye.Count > 0 && catalog.Dye.Values.All(p => p.Length <= GearCatalog.DyeParts && p.All("clmnx-".Contains)));
        Assert.AreEqual(GearCatalog.Textures, catalog.ColorGroups.Count);
        foreach (var (character, mount) in catalog.Mounts)
        {
            Assert.AreEqual(2, mount.Length);
            Assert.IsTrue(catalog.SlotsOf(character).Length > 0, $"{character}");
        }
        Assert.IsTrue(catalog.Slots.Values.SelectMany(s => s).SelectMany(t => t).All(catalog.EquipTypes.ContainsKey));
        foreach (var (group, keys) in catalog.Addable)
            Assert.IsTrue(keys.All(k => CompanionTypes.Shared.Group(k) == group), group);
        Assert.IsFalse(catalog.CanWear(0, 0, catalog.Wearables.Keys.First()));
        foreach (var (character, gear) in catalog.Comes)
            Assert.AreEqual(gear.Length, gear.SelectMany(k => Enumerable.Range(0, catalog.SlotsOf(character).Length).Where(s => catalog.CanWear(character, s, k))).Distinct().Count(), $"{character}");
        Assert.IsTrue(catalog.Addable["ship"].All(catalog.Comes.ContainsKey));
        Assert.IsTrue(catalog.Addable["wagon"].Length > 0 && catalog.Services.Count > 0 && catalog.Parts.Keys.All(catalog.Wearables.ContainsKey) && catalog.Parts.Values.All(c => c > 0));
        foreach (uint wagon in catalog.Addable["wagon"])
            for (int slot = 0; slot < catalog.SlotsOf(wagon).Length; slot++)
                Assert.IsTrue(catalog.Parts.Keys.Any(k => catalog.CanWear(wagon, slot, k)), $"{wagon} {slot}");
        // A mercenary's look comes only from what the player can wear: the Demeniss council robe, not broken Noble Cloth Armor
        // ("it cannot be worn") or QA gloves, which have the armor and gloves types too.
        Assert.IsTrue(catalog.Outfits.Characters.Keys.Any(c => catalog.CanDress(c, 4, 1004500)));
        foreach (var (item, slot) in new[] { (114613u, 4), (1000925u, 5) })
            Assert.IsFalse(catalog.Outfits.Characters.Keys.Any(c => catalog.CanDress(c, slot, item)), $"{item}");
    }

    [TestMethod]
    public void DyeFilesReadBackAndRefuseDamage()
    {
        uint item = GearCatalog.Shared.Dye.First().Key;
        DyeEntry[] entries =
        [
            new(item, "이름", [new(0, true, 1, 2, 255, 3363967477, 3, 0, true), new(11, false, 0, 0, 0, 0, 10, null, false)]),
            new(item, "", [])
        ];
        using var temp = new TempFolder();
        string path = temp.Named("a" + CdseFiles.Extension);
        DyeFiles.Write(path, entries);
        var back = DyeFiles.Read(path);
        Assert.AreEqual(2, back.Length);
        Assert.AreEqual(entries[0] with { Parts = back[0].Parts }, back[0]);
        CollectionAssert.AreEqual(entries[0].Parts, back[0].Parts);
        Assert.AreEqual(0, back[1].Parts.Length);
        string text = File.ReadAllText(path);
        string code = DyeFiles.ToCode(entries);
        StringAssert.StartsWith(code, DyeFiles.CodePrefix);
        var pasted = DyeFiles.FromCode(" " + code[..20] + "\r\n" + code[20..] + "\n");
        Assert.AreEqual(2, pasted.Length);
        Assert.AreEqual("", pasted[0].Name);
        CollectionAssert.AreEqual(entries[0].Parts, pasted[0].Parts);
        CollectionAssert.AreEqual(entries[1].Parts, DyeFiles.FromCode(code[DyeFiles.CodePrefix.Length..])[1].Parts);
        foreach (string wrong in new[] { "", "CDSE-DYE:", "hello", "CDSE-DYE:!!!!", DyeFiles.CodePrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)), code[..^8] })
            Assert.ThrowsExactly<InvalidDataException>(() => DyeFiles.FromCode(wrong), wrong);
        Assert.AreEqual("This file holds a house.", Assert.ThrowsExactly<InvalidDataException>(() => DyeFiles.Read(Encoding.UTF8.GetBytes(text.Replace("CDSE.Dye", "CDSE.House")))).Message);
        foreach (string damaged in new[] { "", "[]", "{}", text.Replace("CDSE.Dye", "Other"), text.Replace("CDSE.Dye", "SaveUltimate.Dye"), text.Replace("\"version\": 1", "\"version\": 2"), text.Replace("#0102FF", "#0102F"), text.Replace("\"part\": 11", "\"part\": 12"),
            text.Replace("\"material\": 10", "\"material\": 70000"), text.Replace("\"grime\": 0", "\"grime\": 256"), text[..^20] })
            Assert.ThrowsExactly<InvalidDataException>(() => DyeFiles.Read(Encoding.UTF8.GetBytes(damaged)), damaged);
    }

    [TestMethod]
    public void PartsAndSlotsOutOfRangeAreRefused()
    {
        var catalog = GearCatalog.Shared;
        uint dyed = catalog.Dye.First().Key;
        Assert.AreEqual(('-', '-'), (catalog.MaterialOf(dyed, -1), catalog.MaterialOf(dyed, GearCatalog.DyeParts)));
        Assert.IsFalse(catalog.CanDress(catalog.Outfits.Characters.Keys.First(), -1, catalog.Wearables.Keys.First()));
        Assert.AreEqual(0, catalog.OutfitTypes(-1).Length);
    }
}
