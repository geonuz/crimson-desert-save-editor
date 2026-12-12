using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class HousingTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void EveryPlotHasOneKeyAndANamedRegion()
    {
        var plots = HousingPlotInfo.All;
        Assert.AreEqual(19, plots.Length);
        Assert.AreEqual(plots.Length, plots.Select(p => p.Key).Distinct().Count());
        foreach (var plot in plots)
            if (plot.Region.Length > 0)
                foreach (string language in ClientMetadata.Languages.Keys)
                    Assert.IsTrue(ManagementCatalog.Shared.Regions[plot.Region].ContainsKey(language), $"{plot.Key} {language}");
            else Assert.IsTrue(plot.Name.Length > 0, plot.Key.ToString());
        Assert.AreEqual(2, plots.Count(p => p.Kliff));
        // The 15 DLC plots each turn on their own House_Construction variable and learn their own plot knowledge, which is DLC content.
        var sites = plots.Where(p => p.Variable != 0).ToArray();
        CollectionAssert.AreEqual(Enumerable.Range(1000095, 15).Select(v => (uint)v).ToArray(), sites.Select(p => p.Variable).ToArray());
        CollectionAssert.AreEquivalent(Enumerable.Range(1006843, 15).Select(v => (uint)v).ToArray(), sites.Select(p => p.Knowledge).ToArray());
        Assert.IsTrue(sites.All(p => !p.Kliff && p.Region.Length > 0 && DlcContent.Shared.Knowledge.Contains(p.Knowledge)));
        // Any active plot takes an import unless furniture stands in its ready-built house; DefaultHouse_Lv4 without a row is free construction too.
        var empty = new HouseCounts(0, 0, 0, 0, 0, 0, 0, 0);
        var small = new HousingPlot(sites[0], true, 16967, false, empty);
        Assert.IsTrue(small.Active && small.CanImport && !small.CanActivate);
        Assert.AreEqual(HouseKind.Small, small.Kind);
        Assert.IsFalse((small with { Placed = 2 }).CanImport);
        Assert.AreEqual(HouseKind.Free, new HousingPlot(sites[0], true, HousingPlot.FreeHouse, false, empty).Kind);
        Assert.AreEqual(HouseKind.Large, new HousingPlot(plots[1], true, 16970, false, empty).Kind);
        var inactive = new HousingPlot(sites[0], false, null, false, empty);
        Assert.IsTrue(inactive.CanActivate && !inactive.CanImport && inactive.Kind == HouseKind.None);
        // The Ocean plots are named by their islands' knowledge.
        Assert.AreEqual(1006364u, HousingPlotInfo.Find(1000485).NameKnowledge);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HalfTurnMovesEveryKindOfPartAndTwoGiveTheHouseBack()
    {
        JsonObject Part(int key, int[] min, int[] max, float[] rotation, float[] position) => new()
        {
            ["_housingObjectKey"] = key, ["_minLocalIndex"] = new JsonArray(min.Select(v => (JsonNode)v).ToArray()), ["_maxLocalIndex"] = new JsonArray(max.Select(v => (JsonNode)v).ToArray()),
            ["_localTransform"] = new JsonArray(new[] { 1f, 1f, 1f }.Concat(rotation).Concat(position).Select(v => (JsonNode)v).ToArray())
        };
        var wall = Part(16960, [2, 0, 4], [10, 8, 4], [0, 0, 0, 1], [3, 0, 2]);
        wall["_textureHousingObjectKeyList"] = new JsonArray(1, 2);
        var pillar = Part(17898, [1, 0, 1], [2, 8, 2], [0, 0, 0, 1], [1, 0, 1]);
        var hanging = Part(17286, [2, 2, 4], [4, 4, 4], [0, 0, 0, 1], [3, 2, 2]);
        var table = Part(17183, [1, 0, 1], [3, 2, 5], [0, 0, 0, 1], [1, 0, 1.5f]);
        var stair = new JsonObject
        {
            ["_housingObjectSaveData"] = Part(17000, [2, 0, 0], [6, 8, 6], [0, 0, 0, 1], [4, 0, 3]),
            ["_stairLocalLowerLandingIndex"] = new JsonArray(2, 0, -2),
            ["_stairLocalUpperLandingIndex"] = new JsonArray(2, 8, 6),
        };
        var house = new JsonObject
        {
            ["_housingObjectSaveDataList"] = new JsonArray(wall, pillar, hanging, table),
            ["_stairHousingObjectSaveDataList"] = new JsonArray(stair),
            ["_customHouseRoomSaveDataList"] = new JsonArray(new JsonObject { ["_localAnchorIndex"] = new JsonArray(0, 5) }),
            ["_housingPlacedPathSubGridSaveDataList"] = new JsonArray(new JsonObject { ["_subGridIndex"] = new JsonArray(-1, 2), ["_placedHousingObjectKeyList"] = new JsonArray(Enumerable.Range(0, 64).Select(i => (JsonNode)i).ToArray()) })
        };
        string before = house.ToJsonString();
        HousingPlot Plot(HouseCounts? counts = null) => new(HousingPlotInfo.All[0], true, HousingPlot.FreeHouse, true, counts ?? SaveDocument.CountHouse(house));
        Assert.IsNull(SaveDocument.RotationBlock(Plot()));
        Assert.AreEqual("curved", SaveDocument.RotationBlock(Plot(new(0, 0, 0, 0, 1, 0, 0, 0))));
        Assert.AreEqual("holes", SaveDocument.RotationBlock(Plot(new(0, 0, 0, 0, 0, 1, 0, 0))));
        table["_housingObjectKey"] = SaveDocument.LastHousingObject + 1;
        Assert.AreEqual("newer", SaveDocument.RotationBlock(Plot()), "A part newer than the lists may be a wall.");
        table["_housingObjectKey"] = 17183;
        SaveDocument.TurnAround(house);
        var turned = house["_housingObjectSaveDataList"]!.AsArray();
        Assert.AreEqual("[-10,0,-4]", turned[0]!["_minLocalIndex"]!.ToJsonString());
        Assert.AreEqual("[2,1]", turned[0]!["_textureHousingObjectKeyList"]!.ToJsonString(), "A wall keeps its direction and trades its sides.");
        Assert.AreEqual(1f, turned[0]!["_localTransform"]![6]!.GetValue<float>());
        Assert.AreEqual(1f, turned[1]!["_localTransform"]![6]!.GetValue<float>(), "A pillar keeps its orientation.");
        Assert.IsFalse(((JsonObject)turned[2]!).ContainsKey("_rotationStep"), "A wall-hanging decoration holds no rotation step.");
        Assert.AreEqual(1f, turned[2]!["_localTransform"]![4]!.GetValue<float>());
        Assert.AreEqual((4, 1f), (turned[3]!["_rotationStep"]!.GetValue<int>(), turned[3]!["_localTransform"]![4]!.GetValue<float>()), "Other parts turn.");
        var turnedStair = (JsonObject)house["_stairHousingObjectSaveDataList"]![0]!;
        Assert.AreEqual("[-6,0,0]", turnedStair["_stairLocalLowerLandingIndex"]!.ToJsonString());
        Assert.AreEqual("[-6,8,-8]", turnedStair["_stairLocalUpperLandingIndex"]!.ToJsonString());
        Assert.AreEqual(2, turnedStair["_housingObjectSaveData"]!["_rotationStep"]!.GetValue<int>(), "Stairs turn in quarter turns.");
        Assert.AreEqual("[-1,-6]", house["_customHouseRoomSaveDataList"]![0]!["_localAnchorIndex"]!.ToJsonString());
        var grid = house["_housingPlacedPathSubGridSaveDataList"]![0]!;
        // A zero pair is left out of a row, but this one is (0, -3).
        Assert.AreEqual("[0,-3]", grid["_subGridIndex"]!.ToJsonString());
        Assert.AreEqual(63, grid["_placedHousingObjectKeyList"]![0]!.GetValue<int>());
        SaveDocument.TurnAround(house);
        // A quaternion and its negative are one rotation; two half turns give the negative for turned parts.
        foreach (var obj in new[] { turned[2]!, turned[3]!, turnedStair["_housingObjectSaveData"]! })
        {
            Assert.AreEqual(-1f, obj["_localTransform"]![6]!.GetValue<float>());
            obj["_localTransform"]![6] = 1f;
        }
        Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse(before), JsonNode.Parse(house.ToJsonString())));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HouseFilesRefuseWhatTheyDoNotKnow()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(Encoding.UTF8.GetBytes("{\"format\":\"other\"}")));
        Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(Encoding.UTF8.GetBytes("{\"format\":\"CDSE.House\",\"version\":2,\"house\":{}}")));
        Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(Encoding.UTF8.GetBytes("not json")));
        // Type definitions an import could not write.
        foreach (string types in new[] { """{"T":[["_a","int32",5,4,0]]}""", """{"T":[["_a","int32",0,0,0]]}""", """{"T":[["_a","int32",0,4,0],["_a","int32",0,4,0]]}""",
            """{"T":[]}""", """{"bad name":[["_a","int32",0,4,0]]}""", """{"T":[["_a","int32",0,4]]}""" })
            Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(Encoding.UTF8.GetBytes("""{"format":"CDSE.House","version":1,"types":""" + types + ""","house":{}}""")), types);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HouseFilesHoldOnlyHouseParts()
    {
        static byte[] File(string house, string types = "null") => Encoding.UTF8.GetBytes("""{"format":"CDSE.House","version":1,"types":""" + types + ""","house":""" + house + "}");
        // A house part reads; other game records, a type of the file's own outside the part names, or a list the row has not do not.
        Assert.AreEqual(1, HouseFiles.Read(File("""{"_housingObjectSaveDataList":[{"$type":"HousingObjectSaveData","_housingObjectKey":16967}]}""")).Counts.Parts);
        // The old SaveUltimate name is no longer read, and a shop file says what it holds.
        Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(Encoding.UTF8.GetBytes("""{"format":"SaveUltimate.House","version":1,"house":{}}""")));
        Assert.AreEqual("This file holds shop decorations.", Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(Encoding.UTF8.GetBytes("""{"format":"CDSE.Shop","version":1}"""))).Message);
        foreach (var (house, types) in new[]
        {
            ("""{"_housingObjectSaveDataList":[{"$type":"InventorySaveData"}]}""", "null"),
            ("""{"_housingObjectSaveDataList":[{"$type":"InventorySaveData"}]}""", """{"InventorySaveData":[["_a","int32",0,4,0]]}"""),
            ("""{"_housingObjectSaveDataList":[{"$type":"CustomHouseElementSaveData"}]}""", "null"),
            ("""{"_housingObjectSaveDataList":[{"_housingObjectKey":1}]}""", "null"),
            ("""{"_inventoryList":[]}""", "null"),
        })
            Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(File(house, types)), house + types);
        // A part type the file defines for parts the save has not seen is accepted when named as the game names them.
        Assert.AreEqual(1, HouseFiles.Read(File("""{"_curvedWallHousingObjectSaveDataList":[{"$type":"CurvedWallHousingObjectSaveData","_a":1}]}""",
            """{"CurvedWallHousingObjectSaveData":[["_a","int32",0,4,0]]}""")).Counts.CurvedWalls);
        // The 2.07.01 house schema added _navigationHintSplineList on CustomHouseElementSaveData and _dyeDataList on HousingObjectSaveData.
        Assert.AreEqual(0, HouseFiles.Read(File("""{"_navigationHintSplineList":[]}""")).Counts.Total);
        Assert.IsTrue(SaveDocument.KnownHouseTypes.Single(t => t.Name == "HousingObjectSaveData").Fields.Any(f => f.Name == "_dyeDataList"));
        // Too many rows fail as damage instead of stopping the editor.
        string many = string.Join(",", Enumerable.Repeat("""{"$type":"HousingObjectSaveData"}""", HouseFiles.MaxRows + 1));
        Assert.ThrowsExactly<InvalidDataException>(() => HouseFiles.Read(File("""{"_housingObjectSaveDataList":[""" + many + "]}")));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void LayoutStairWithoutRailingsHasNoRailingKey()
    {
        byte[] json = Encoding.UTF8.GetBytes("""
            {"format":"sharehouse-live-layout-v5","editorToSavedQuarterTurns":0,"rooms":[],"pathTiles":[],"parts":[{"partKey":18109,
            "editorKind":0,"nativeCategory":10,"rotationStep":0,"placementType":0,"floorIndex":0,"minGrid":[-10,0,-25],"maxGrid":[0,8,-23],
            "halfMeterSize":[2,2],"plotRelativeTransform":{"scaleXYZ":[1,1,1],"rotationXYZW":[0,0,0,1],"translationXYZ":[0,0,0]},"materialKeys":[],
            "stair":{"lowerSavedGrid":[-10,0,-24],"upperSavedGrid":[0,8,-24],"lowerFloor":0,"upperFloor":1,"instanceCount":8,"width":1,
            "railingKey":null,"leftRailing":false,"rightRailing":false}}]}
            """);
        byte[] noBinaryCopies = new byte[4 * sizeof(uint)];
        byte[] file = [.. "SHPACK01"u8, .. BitConverter.GetBytes(json.Length), .. noBinaryCopies, .. json];
        var stair = (JsonObject)HouseFiles.Read(file).House["_stairHousingObjectSaveDataList"]![0]!;
        Assert.AreEqual(8, stair["_stairInstanceCount"]!.GetValue<int>());
        Assert.IsFalse(stair.ContainsKey("_stairRailingHousingObjectKey"));
        Assert.IsFalse(stair.ContainsKey("_hasLeftStairRailing") || stair.ContainsKey("_hasRightStairRailing"));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HouseFileKeepsItsHouseAndTypes()
    {
        var house = (JsonObject)JsonNode.Parse("""{"_housingObjectSaveDataList":[{"$type":"HousingObjectSaveData","_housingObjectKey":16967,"_localTransform":[1,1,1,0,0,0,1,0.5,0,7]}]}""")!;
        var types = new[] { new ParcType("HousingObjectSaveData", [new("_housingObjectKey", "HousingObjectKey", 0, 2, 0, 0), new("_textureHousingObjectKeyList", "HousingObjectKey", 3, 2, 4096, 1)]) };
        using var temp = new TempFolder();
        string path = temp.Named("house" + CdseFiles.Extension);
        HouseFiles.Write(path, new(house, 1000258, "2.05.01", "cdse", types));
        var back = HouseFiles.Read(path);
        Assert.AreEqual(house.ToJsonString(), back.House.ToJsonString());
        Assert.AreEqual((1000258u, "2.05.01"), (back.SourcePlot, back.GameVersion));
        Assert.AreEqual(1, back.Types!.Count);
        Assert.AreEqual("HousingObjectSaveData", back.Types[0].Name);
        CollectionAssert.AreEqual(types[0].Fields.ToArray(), back.Types[0].Fields.ToArray());
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ShopCatalogNamesEveryRegionInEveryLanguage()
    {
        var catalog = ManagementCatalog.Shared;
        Assert.AreEqual(18, catalog.Shops.Length);
        Assert.IsTrue(catalog.Shops.All(s => s.Kind != "festival" && s.MaxLevel == 5));
        foreach (var shop in catalog.Shops)
            foreach (string language in ClientMetadata.Languages.Keys)
                Assert.IsTrue(catalog.Regions[shop.Region].ContainsKey(language), $"{shop.Key} {language}");
        Assert.AreEqual("에르난드", catalog.RegionName("Her", "ko"));
    }

    // The furniture catalog's five top tabs hold every sub tab, and every part is in a sub tab, costs camp currencies and brings stats.
    [TestMethod]
    [TestCategory("Unit")]
    public void FurnitureCatalogNamesEveryTabAndStatInEveryLanguage()
    {
        var catalog = FurnitureCatalog.Shared;
        CollectionAssert.AreEqual(new[] { "가구", "장식", "조명", "야외", "특수" }, catalog.Groups.Where(g => g.Parent == 0).Select(g => FurnitureCatalog.Name(g.Names, "ko")).ToArray());
        CollectionAssert.AreEqual(new[] { "접객", "벌목", "대장술", "제련", "공예", "요리", "직조" }, catalog.Stats.Select(s => FurnitureCatalog.Name(s.Names, "ko")).ToArray());
        foreach (var names in catalog.Groups.Select(g => g.Names).Concat(catalog.Stats.Select(s => s.Names)))
            foreach (string language in ClientMetadata.Languages.Keys) Assert.IsTrue(names.ContainsKey(language), language);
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
    public void ShopFileKeepsItsShopRowsAndCounts()
    {
        var rows = (JsonArray)JsonNode.Parse("""
        [
            {"$type":"FieldGimmickSaveData","_fieldGimmickSaveDataKey":1,"_housingPlacedGamePlayTriggerInfoKey":100,"_item":{"$type":"ItemSaveData","_itemNo":12345}},
            {"$type":"FieldGimmickSaveData","_fieldGimmickSaveDataKey":2,"_housingPlacedGamePlayTriggerInfoKey":100,"_item":{"$type":"ItemSaveData","_itemNo":18446744073709551615}},
            {"$type":"FieldGimmickSaveData","_fieldGimmickSaveDataKey":3,"_item":{"$type":"ItemSaveData","_itemNo":67890}}
        ]
        """)!;
        var types = new[] { new ParcType("FieldGimmickSaveData", [new("_fieldGimmickSaveDataKey", "FieldGimmickSaveDataKey", 0, 4, 0, 0)]) };
        using var temp = new TempFolder();
        string path = temp.Named("shop" + CdseFiles.Extension);
        ShopFiles.Write(path, new(16961, 100, 1, "2.06.01", rows, types));
        var back = ShopFiles.Read(path);
        Assert.AreEqual((16961, 100u, 1u, "2.06.01"), ((int)back.Shop, back.Trigger, back.Field, back.GameVersion));
        Assert.AreEqual((2, 2, 3), (back.Decorations, back.Items, back.Rows.Count), "Decorations counts root trigger rows; Items counts numbered items excluding housing book placements.");
        Assert.AreEqual(rows.ToJsonString(), back.Rows.ToJsonString());
        Assert.AreEqual(1, back.Types.Count);
        CollectionAssert.AreEqual(types[0].Fields.ToArray(), back.Types[0].Fields.ToArray());
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void DamagedShopFilesReadAsDamage()
    {
        const string valid = """{"format":"CDSE.Shop","version":1,"shop":1,"trigger":2,"field":3,"types":{},"rows":[]}""";
        Assert.AreEqual(0, ShopFiles.Read(Encoding.UTF8.GetBytes(valid)).Rows.Count);
        // Cross-format files report what they hold; old SaveUltimate name and newer version are refused.
        Assert.AreEqual("This file holds a house.", Assert.ThrowsExactly<InvalidDataException>(() => ShopFiles.Read(Encoding.UTF8.GetBytes("""{"format":"CDSE.House","version":1}"""))).Message);
        Assert.AreEqual("This file holds dyes.", Assert.ThrowsExactly<InvalidDataException>(() => ShopFiles.Read(Encoding.UTF8.GetBytes("""{"format":"CDSE.Dye","version":1}"""))).Message);
        Assert.ThrowsExactly<InvalidDataException>(() => ShopFiles.Read(Encoding.UTF8.GetBytes(valid.Replace("CDSE.Shop", "SaveUltimate.Shop"))));
        Assert.ThrowsExactly<InvalidDataException>(() => ShopFiles.Read(Encoding.UTF8.GetBytes(valid.Replace("\"version\":1", "\"version\":2"))));
        // A key given twice, a number out of range, a missing value, a short field, a type not named as the game names them, not JSON.
        foreach (string damaged in new[]
        {
            valid.Replace("\"rows\":[]", "\"rows\":[],\"rows\":[]"), valid.Replace("\"shop\":1", "\"shop\":-1"), valid.Replace("\"shop\":1,", ""),
            valid.Replace("\"types\":{}", "\"types\":{\"T\":[[\"_a\",\"int32\",0,4]]}"), valid.Replace("\"rows\":[]", "\"rows\":[{\"$type\":\"bad name\"}]"), "not json",
        })
            Assert.ThrowsExactly<InvalidDataException>(() => ShopFiles.Read(Encoding.UTF8.GetBytes(damaged)), damaged);
        string many = string.Join(",", Enumerable.Repeat("""{"$type":"FieldGimmickSaveData"}""", ShopFiles.MaxRows + 1));
        Assert.ThrowsExactly<InvalidDataException>(() => ShopFiles.Read(Encoding.UTF8.GetBytes(valid.Replace("\"rows\":[]", "\"rows\":[" + many + "]"))));
    }
}
