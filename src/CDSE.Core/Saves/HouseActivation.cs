using System.Buffers.Binary;

namespace CDSE.Core.Saves;

public sealed partial class SaveDocument
{
    private const string MiscBlock = "ContentsMiscSaveData", VariableBlock = "GamePlayVariableSaveData", KnowledgeBlock = "KnowledgeSaveData";
    private const string PhaseList = "_activatedContentsPhaseGamePlayTriggerInfoKeyList";
    private const ushort FirstHouse = 16967;

    private static SaveField? HouseList(byte[] raw, ParcLayout layout)
        => layout.Has(MiscBlock) && layout.Types.Any(t => t.Name == "PlayerHouseSaveData") &&
           SaveRecords.Read(raw, layout, MiscBlock).Fields.FirstOrDefault(f => f.Name == "_playerHouseList") is { Present: true } list ? list : null;

    private static uint[] PhaseKeys(byte[] raw, SaveField field)
    {
        if (field.MetaKind != 3 || field.MetaSize != 4 || field.TypeName != "GamePlayTriggerInfoKey") throw new InvalidDataException("Unsupported activated contents list.");
        if (!field.Present) return [];
        int count = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(field.StartOffset + 1));
        if (count < 0 || field.EndOffset - field.StartOffset != 5 + 4L * count) throw new InvalidDataException("Invalid activated contents list.");
        return Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(field.StartOffset + 5 + 4 * i))).ToArray();
    }

    private static Dictionary<uint, bool> Variables(byte[] raw, SaveField list)
        => list.Elements("GamePlayVariableElementSaveData").ToDictionary(r => (uint)r.ChildFields.Named("_gamePlayVariableKey").Scalar(raw, "GamePlayVariableKey", 4),
            r => r.ChildFields.Named("_currentVariable").ScalarOrZero(raw, "bool", 1) != 0);

    /// <summary>As the game does when the construction work ends. Switching to free construction stays in the game.</summary>
    public HousingPlot[] ActivatePlots(IEnumerable<uint> plots)
    {
        var sites = plots.Distinct().Select(HousingPlotInfo.Find).ToArray();
        if (sites.Length == 0 || sites.Any(p => p.Variable == 0)) throw new InvalidOperationException("Only the DLC house plots can be activated.");
        DlcContent.Refuse(true);
        var houses = HouseList(blob, Layout) ?? throw new InvalidOperationException("This save has no house yet; get the first house in the game.");
        var before = ReadHousing();
        sites = sites.Where(p => !before.Any(h => h.Key == p.Key && (h.Owned || h.FreeBuild))).ToArray();
        if (sites.Length == 0) return before;

        var houseType = Layout.Types[Layout.TypeIndex("PlayerHouseSaveData")];
        var variableType = Layout.Types.FirstOrDefault(t => t.Name == "GamePlayVariableElementSaveData");
        if (!houseType.Is(("_gamePlayTriggerInfoKey", "GamePlayTriggerInfoKey", 0, 4), ("_ownerCharacterKey", "CharacterKey", 0, 4), ("_houseKey", "HouseKey", 0, 2)) ||
            variableType is null || !variableType.Is(("_gamePlayVariableKey", "GamePlayVariableKey", 0, 4), ("_currentVariable", "bool", 0, 1)))
            throw new InvalidDataException("Unsupported house or variable layout.");
        var misc = SaveRecords.Read(blob, Layout, MiscBlock);
        var phase = misc.Fields.Named(PhaseList);
        uint[] phaseBefore = PhaseKeys(blob, phase);
        var variableList = SaveRecords.Read(blob, Layout, VariableBlock).Fields.Named("_gamePlayVariableElementSaveData");
        if (!variableList.Present) throw new InvalidDataException("This save has no gameplay variables.");
        var variablesBefore = Variables(blob, variableList);
        var knowledge = SaveRecords.Read(blob, Layout, KnowledgeBlock);
        var levels = KnowledgeLevels(blob, knowledge);

        var edits = new List<ListEdit>
        {
            new(houses, houseType.Name, "_gamePlayTriggerInfoKey", sites.ToDictionary(p => p.Key, p => new Dictionary<string, ScalarValue>
                { ["_gamePlayTriggerInfoKey"] = new("GamePlayTriggerInfoKey", 4, p.Key), ["_houseKey"] = new("HouseKey", 2, FirstHouse) })),
        };
        var variables = sites.Where(p => !variablesBefore.GetValueOrDefault(p.Variable)).ToDictionary(p => p.Variable, p => new Dictionary<string, ScalarValue>
            { ["_gamePlayVariableKey"] = new("GamePlayVariableKey", 4, p.Variable), ["_currentVariable"] = new("bool", 1, 1) });
        if (variables.Count > 0) edits.Add(new(variableList, variableType.Name, "_gamePlayVariableKey", variables));
        var learned = sites.Where(p => levels.GetValueOrDefault(p.Knowledge) == 0).ToDictionary(p => p.Knowledge, p => KnowledgeCatalog.Shared.LevelCounts.GetValueOrDefault(p.Knowledge, 1u));
        var paths = NewLearnPaths(knowledge, levels, learned, SkillState.Read(blob, knowledge).Follow);
        if (learned.Count > 0) edits.AddRange(KnowledgeEdits(knowledge, levels, learned, paths));

        // An absent array also needs its presence bit.
        uint[] phaseAfter = [.. phaseBefore, .. sites.Select(p => p.Key).Where(k => !phaseBefore.Contains(k))];
        var regions = RecordLists.Regions(blob, Layout, edits).ToList();
        if (phaseAfter.Length != phaseBefore.Length)
        {
            regions.Add((phase.StartOffset, phase.EndOffset, _ => RecordLists.ArrayBytes(phaseAfter)));
            if (!phase.Present)
            {
                int bit = Layout.Blocks.Single(b => b.Name == MiscBlock).Offset + 2 + phase.FieldIndex / 8;
                byte mask = (byte)(blob[bit] | (1 << (phase.FieldIndex % 8)));
                regions.Add((bit, bit + 1, _ => [mask]));
            }
        }
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        Transact(candidate, [MiscBlock, VariableBlock, KnowledgeBlock], (written, _) =>
        {
            var after = HouseList(candidate, written)!.ListElements;
            var owned = after.ToDictionary(h => (uint)h.ChildFields.Named("_gamePlayTriggerInfoKey").Scalar(candidate, "GamePlayTriggerInfoKey", 4),
                h => h.ChildFields.Named("_houseKey").ScalarOrZero(candidate, "HouseKey", 2));
            var vars = Variables(candidate, SaveRecords.Read(candidate, written, VariableBlock).Fields.Named("_gamePlayVariableElementSaveData"));
            var known = KnowledgeLevels(candidate, SaveRecords.Read(candidate, written, KnowledgeBlock));
            if (after.Length != houses.ListElements.Length + sites.Length || sites.Any(p => owned.GetValueOrDefault(p.Key) != FirstHouse || !vars.GetValueOrDefault(p.Variable) || known.GetValueOrDefault(p.Knowledge) == 0) ||
                vars.Count != variablesBefore.Count + variables.Keys.Count(k => !variablesBefore.ContainsKey(k)) || known.Count != levels.Count + learned.Count ||
                !PhaseKeys(candidate, SaveRecords.Read(candidate, written, MiscBlock).Fields.Named(PhaseList)).SequenceEqual(phaseAfter))
                throw new InvalidDataException("Plot activation verification failed.");
        });
        return ReadHousing();
    }
}
