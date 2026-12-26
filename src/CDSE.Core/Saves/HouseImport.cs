using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    private static ParcType Type(string name, params (string Name, string Type, ushort Kind, ushort Size, uint Auxiliary)[] fields)
        => new(name, fields.Select((f, i) => new ParcField(f.Name, f.Type, f.Kind, f.Size, f.Auxiliary, i)).ToArray());

    // A save holds only the types it has used, and the game reads them by name, so an import appends the missing ones.
    internal static readonly ParcType[] KnownHouseTypes =
    [
        Type("CustomHouseSaveData", ("_customHouseElementSaveDataList", "ReflectObject", 6, 0, 4104)),
        Type("CustomHouseElementSaveData", ("_ownerGamePlayTriggerInfoKey", "GamePlayTriggerInfoKey", 0, 4, 0), ("_housingObjectSaveDataList", "ReflectObject", 6, 0, 4104),
            ("_curvedWallHousingObjectSaveDataList", "ReflectObject", 6, 0, 4104), ("_fenceHousingObjectSaveDataList", "ReflectObject", 6, 0, 4104),
            ("_roofHousingObjectSaveDataList", "ReflectObject", 6, 0, 4104), ("_stairHousingObjectSaveDataList", "ReflectObject", 6, 0, 4104),
            ("_customHouseRoomSaveDataList", "ReflectObject", 6, 0, 4104), ("_customHouseHoleAnchorSaveDataList", "ReflectObject", 6, 0, 4104),
            ("_housingPlacedPathSubGridSaveDataList", "ReflectObject", 6, 0, 4104), ("_navigationHintSplineList", "ReflectObject", 6, 0, 4104)),
        Type("HousingObjectSaveData", ("_housingObjectKey", "HousingObjectKey", 0, 2, 0), ("_floor", "int32", 0, 4, 0), ("_rotationStep", "uint32", 0, 4, 0),
            ("_placementType", "HousingPlaceType", 2, 1, 0), ("_minLocalIndex", "int3", 0, 12, 0), ("_maxLocalIndex", "int3", 0, 12, 0),
            ("_overridedHalfMeterSize", "int2", 0, 8, 0), ("_localTransform", "Transform", 0, 40, 0), ("_textureHousingObjectKeyList", "HousingObjectKey", 3, 2, 4096),
            ("_dyeDataList", "ReflectObject", 6, 0, 4104)),
        Type("FenceHousingObjectSaveData", ("_housingObjectSaveData", "ReflectObject", 4, 8, 8), ("_isUsedForRoomBoundary", "bool", 0, 1, 0)),
        Type("RoofHousingObjectSaveData", ("_housingObjectSaveData", "ReflectObject", 4, 8, 8), ("_roofDeformCurveKeyR", "float", 0, 4, 0)),
        Type("StairHousingObjectSaveData", ("_housingObjectSaveData", "ReflectObject", 4, 8, 8), ("_stairLocalLowerLandingIndex", "int3", 0, 12, 0),
            ("_stairLocalUpperLandingIndex", "int3", 0, 12, 0), ("_stairLowerFloor", "int32", 0, 4, 0), ("_stairUpperFloor", "int32", 0, 4, 0),
            ("_stairInstanceCount", "int32", 0, 4, 0), ("_stairWidth", "int32", 0, 4, 0), ("_stairRailingHousingObjectKey", "HousingObjectKey", 0, 2, 0),
            ("_hasLeftStairRailing", "bool", 0, 1, 0), ("_hasRightStairRailing", "bool", 0, 1, 0)),
        Type("CustomHouseRoomSaveData", ("_floor", "int32", 0, 4, 0), ("_localAnchorIndex", "int2", 0, 8, 0), ("_wallScaleY", "int32", 0, 4, 0),
            ("_floorOffsetIndexY", "int32", 0, 4, 0), ("_hasCeiling", "bool", 0, 1, 0), ("_floorTextureHousingObjectKey", "HousingObjectKey", 0, 2, 0),
            ("_ceilingTextureHousingObjectKey", "HousingObjectKey", 0, 2, 0), ("_moldingHousingObjectSaveDataList", "ReflectObject", 6, 0, 4104)),
        Type("MoldingHousingObjectSaveData", ("_moldingHousingObjectKey", "HousingObjectKey", 0, 2, 0), ("_localPositionY", "float", 0, 4, 0),
            ("_minIndexY", "int32", 0, 4, 0), ("_maxIndexY", "int32", 0, 4, 0)),
        Type("HousingPlacedPathSubGridSaveData", ("_subGridIndex", "int2", 0, 8, 0), ("_placedHousingObjectKeyList", "HousingObjectKey", 3, 2, 4096)),
    ];

    internal static bool SameType(ParcType a, ParcType b) => a.Name == b.Name &&
        a.Fields.Select(f => (f.Name, f.TypeName, f.Kind, f.Size, f.Auxiliary)).SequenceEqual(b.Fields.Select(f => (f.Name, f.TypeName, f.Kind, f.Size, f.Auxiliary)));

    public HouseLayout ExportHouse(uint plot)
    {
        var row = HouseRow(blob, Layout, plot) ?? throw new InvalidOperationException("This plot has no free-construction house.");
        var house = HouseJson(blob, row);
        var types = UsedTypes(house).Select(t => Layout.Types[Layout.TypeIndex(t)]).ToArray();
        return new(house, plot, GameVersionText(SavedGameVersion(blob, Layout)), "cdse", types);
    }

    /// <summary>A ready-built house becomes free construction as in the game: by its house key, with the furniture on it gone. Furniture from the inventory gives no item back.</summary>
    public HousingPlot[] ImportHouse(uint plot, HouseLayout layout, bool allowOverLimit = false)
    {
        var target = ReadHousing().FirstOrDefault(p => p.Key == plot);
        if (target is not { Active: true }) throw new InvalidOperationException("Activate this plot first.");
        var (added, unknown) = HouseTypes(layout);
        if (unknown.Length > 0) throw new InvalidDataException("The house uses part types this editor does not know: " + string.Join(", ", unknown) + ".");
        if (!allowOverLimit && layout.BeyondBox > 0) throw new InvalidDataException("A structure stands outside the plot's build area.");
        if (!allowOverLimit && layout.Counts.OverLimit) throw new InvalidDataException("The house exceeds the game's placed item limit.");
        var house = WithPlacements(layout.House);
        var row = HouseRow(blob, Layout, plot);
        if (row is not null && added.Length == 0 && HouseRowBytes(Layout, plot, house, row.StartOffset).AsSpan().SequenceEqual(blob.AsSpan(row.StartOffset, row.EndOffset - row.StartOffset)) && target.HouseKey is null or HousingPlot.FreeHouse) return ReadHousing();
        bool hadBlock = Layout.Has(HouseBlock);
        int plots = hadBlock && SaveRecords.Read(blob, Layout, HouseBlock).Fields.Named(HouseRows) is { Present: true } before ? before.ListElements.Length : 0;

        byte[] grown = RecordLists.AddTypes(blob, added);
        var grownLayout = added.Length == 0 ? Layout : ParcLayout.Parse(grown);
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>();
        bool switches = target.Owned && target.HouseKey != HousingPlot.FreeHouse;
        if (switches)
        {
            var key = HouseList(grown, grownLayout)!.ListElements.Single(h => h.ChildFields.Named("_gamePlayTriggerInfoKey").Scalar(grown, "GamePlayTriggerInfoKey", 4) == plot).ChildFields.Named("_houseKey");
            if (!key.Present || key.EndOffset - key.StartOffset != 2) throw new InvalidDataException("Unsupported house key.");
            regions.Add((key.StartOffset, key.EndOffset, _ => BitConverter.GetBytes(HousingPlot.FreeHouse)));
        }
        bool clears = !target.FreeBuild && target.Placed > 0;
        if (clears)
            foreach (var (_, list) in GimmickLists(grown, grownLayout))
            {
                var gone = list.ListElements.Where(r => RowTrigger(grown, r) == plot).ToArray();
                if (gone.Length == 0) continue;
                regions.Add((list.StartOffset + 1, list.StartOffset + 5, _ => BitConverter.GetBytes(list.ListElements.Length - gone.Length)));
                regions.AddRange(gone.Select(r => (r.StartOffset, r.EndOffset, (Func<int, byte[]>)(_ => []))));
            }
        if (HouseRow(grown, grownLayout, plot) is { } existing)
            regions.Add((existing.StartOffset, existing.EndOffset, start => HouseRowBytes(grownLayout, plot, house, start)));
        else if (hadBlock)
        {
            var houseBlock = grownLayout.Blocks.Single(b => b.Name == HouseBlock);
            var list = SaveRecords.Read(grown, grownLayout, HouseBlock).Fields.Named(HouseRows);
            if (list.Present)
            {
                regions.Add((list.StartOffset + 1, list.StartOffset + 5, _ => BitConverter.GetBytes(list.ListElements.Length + 1)));
                regions.Add((list.EndOffset, list.EndOffset, start => HouseRowBytes(grownLayout, plot, house, start)));
            }
            else
            {
                int bit = houseBlock.Offset + 2 + list.FieldIndex / 8;
                regions.Add((bit, bit + 1, _ => [(byte)(grown[bit] | (1 << (list.FieldIndex % 8)))]));
                regions.Add((list.StartOffset, list.EndOffset, start => HouseListBytes(grownLayout, plot, house, start)));
            }
        }
        byte[] candidate = RecordLists.RewriteRegions(grown, EditBuffer, regions);
        if (!hadBlock)
        {
            var type = grownLayout.Types[grownLayout.TypeIndex(HouseBlock)];
            if (!type.Is((HouseRows, "ReflectObject", 6, 0))) throw new InvalidDataException("Unsupported house block layout.");
            // u16 mask size, the mask, u32 0, then the list.
            candidate = RecordLists.AddBlock(candidate, HouseBlock, "FactionSaveData", start => [1, 0, 1, 0, 0, 0, 0, .. HouseListBytes(grownLayout, plot, house, start + 7)]);
        }
        var kept = clears ? GimmickRows(blob, Layout).Where(r => r.Trigger != plot).ToArray() : [];
        Transact(candidate, [HouseBlock, .. switches ? [MiscBlock] : Array.Empty<string>(), .. clears ? [FieldBlock] : Array.Empty<string>()], (written, _) =>
        {
            if (clears && !GimmickRows(candidate, written).SequenceEqual(kept)) throw new InvalidDataException("House import changed other placed objects.");
            var back = HouseRow(candidate, written, plot) ?? throw new InvalidDataException("The house row went missing.");
            if (!JsonNode.DeepEquals(HouseJson(candidate, back), house)) throw new InvalidDataException("House import verification failed.");
            if (SaveRecords.Read(candidate, written, HouseBlock).Fields.Named(HouseRows).ListElements.Length != plots + (row is null ? 1 : 0)) throw new InvalidDataException("House import changed the plot count.");
            if (written.Types.Count != Layout.Types.Count + added.Length || !written.Types.Skip(Layout.Types.Count).Zip(added).All(p => SameType(p.First, p.Second)))
                throw new InvalidDataException("House import changed the schema unexpectedly.");
            var houses = HouseList(candidate, written)?.ListElements ?? [];
            if (target.Owned && !houses.Any(h => h.ChildFields.Named("_gamePlayTriggerInfoKey").Scalar(candidate, "GamePlayTriggerInfoKey", 4) == plot &&
                h.ChildFields.Named("_houseKey").ScalarOrZero(candidate, "HouseKey", 2) == HousingPlot.FreeHouse))
                throw new InvalidDataException("House import left the plot out of free construction.");
        }, addsTypes: added.Length > 0, addsBlock: hadBlock ? null : HouseBlock);
        return ReadHousing();
    }

    private static IEnumerable<(uint Field, uint Key, uint? Trigger, int Size)> GimmickRows(byte[] raw, ParcLayout layout) =>
        GimmickLists(raw, layout).SelectMany(l => l.List.ListElements.Select(r => (l.Field, RowKey(raw, r), RowTrigger(raw, r), r.EndOffset - r.StartOffset)));

    // 00, u32 count, 13 zero bytes, then the row.
    private static byte[] HouseListBytes(ParcLayout layout, uint plot, JsonObject house, int start)
        => [.. RecordLists.ListHeader(1), .. HouseRowBytes(layout, plot, house, start + ParcReader.ListHeaderSize)];

    public string[] AddedHouseTypes(HouseLayout layout) => HouseTypes(layout).Added.Select(t => t.Name).Where(n => n is not HouseBlock and not "CustomHouseElementSaveData").ToArray();

    public string[] UnknownHouseTypes(HouseLayout layout) => HouseTypes(layout).Unknown;

    private (ParcType[] Added, string[] Unknown) HouseTypes(HouseLayout layout)
    {
        var added = new List<ParcType>(); var unknown = new List<string>();
        foreach (string name in new[] { HouseBlock, "CustomHouseElementSaveData" }.Concat(UsedTypes(layout.House)))
        {
            if (Layout.Types.Any(t => t.Name == name)) continue;
            if ((KnownHouseTypes.FirstOrDefault(t => t.Name == name) ?? layout.Types?.FirstOrDefault(t => t.Name == name)) is { } type) added.Add(type);
            else unknown.Add(name);
        }
        return (added.ToArray(), unknown.ToArray());
    }

    private static string? GameVersionText(uint version) => version == 0 ? null : FormatGameVersion(version);

    private static JsonObject HouseJson(byte[] raw, SaveField row)
    {
        var house = ObjectJson(raw, row, "house", texts: false);
        house.Remove("$type");
        house.Remove(HouseOwner);
        return WithPlacements(house);
    }

    // The game always writes _placementType. It does not reset one that is missing and saves whatever was in memory, 19 for one.
    private static JsonObject WithPlacements(JsonObject house)
    {
        static JsonObject Copy(JsonObject o) => (JsonObject)JsonNode.Parse(o.ToJsonString())!;
        static void Set(JsonNode? node)
        {
            if (node is JsonArray rows)
                foreach (var row in rows) Set(row);
            if (node is not JsonObject o) return;
            foreach (var (_, value) in o) Set(value);
            if (o["$type"]?.GetValue<string>() == "HousingObjectSaveData") o["_placementType"] = Placement(OptionalInt(o, "_placementType"));
        }
        var copy = Copy(house);
        Set(copy);
        return Copy(copy);
    }
    private static int Placement(int value) => value is >= 0 and <= LastPlacement ? value : 0;

    private static byte[] HouseRowBytes(ParcLayout layout, uint plot, JsonObject house, int start)
    {
        var row = (JsonObject)house.DeepClone();
        row["$type"] = "CustomHouseElementSaveData";
        row[HouseOwner] = plot;
        return ObjectBytes(layout, row, start, "house", texts: false);
    }
}
