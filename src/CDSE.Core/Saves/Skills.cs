using System.Collections.ObjectModel;

namespace CDSE.Core.Saves;

public sealed record SkillDefinition(uint Key, uint Skill, int Default, int Owner, uint[][][] Grants, uint? Observe, string[]? Description);
public sealed record SkillCatalog(Dictionary<uint, SkillDefinition> Skills, Dictionary<uint, string[]> Names)
{
    public static SkillCatalog Shared { get; } = Embedded.Load<SkillCatalog>("Skills.json");
}

public enum LearnFrom : uint
{
    Dialog, DialogGlossary, Sequencer, Threat, Region, Cooking, Eavesdrop, FollowComplete, Login, ForceLockOn, Read, Tool, Zoom, Gimmick,
    Following, FollowManualLockOn, Battle, BattleComplete, Meditation, SkillPoint, LearnedPriorKnowledge, Shop, ResetKnowledgeLevel,
    RemoveKnowledge, MiniGame, None, Friendly
}

public sealed record SkillState(IReadOnlyDictionary<uint, uint> Levels, IReadOnlyDictionary<uint, uint> Follow)
{
    public uint Level(uint key) => Levels.GetValueOrDefault(key);
    // Observed level 1 survives a skill reset, so what scripted fights and a reset leave counts too.
    public bool Observed(uint key) => SkillCatalog.Shared.Skills[key].Observe is not null && Level(key) > 0 &&
        (LearnFrom)Follow.GetValueOrDefault(key, (uint)LearnFrom.None) is LearnFrom.Sequencer or LearnFrom.FollowComplete or LearnFrom.FollowManualLockOn or LearnFrom.ResetKnowledgeLevel;

    internal static SkillState Read(byte[] raw, ParcLayout layout) => Read(raw, SaveRecords.Read(raw, layout, "KnowledgeSaveData"));

    internal static Dictionary<uint, uint> ReadFollow(byte[] raw, SaveObject block)
    {
        var follow = new Dictionary<uint, uint>();
        foreach (var element in block.Fields.Named("_learnedFollowLearnKnowledge").Elements("FollowLearnElementSaveData"))
        {
            ulong Value(string name, string type, int size)
            {
                var field = element.ChildFields.Named(name);
                if (field.TypeName != type || field.MetaSize != size || field.MetaKind is not 0 and not 2) throw new InvalidDataException("Unsupported skill record format.");
                return field.ScalarOrZero(raw, type, size);
            }
            uint key = checked((uint)Value("_knowledgeKey", "KnowledgeKey", 4));
            if (key == 0 || !follow.TryAdd(key, (uint)Value("_learnFromTypeRaw", "uint8", 1))) throw new InvalidDataException("Duplicate or invalid skill record.");
        }
        return follow;
    }

    internal static SkillState Read(byte[] raw, SaveObject block)
    {
        var follow = ReadFollow(raw, block);
        var levels = SaveDocument.KnowledgeLevels(raw, block);
        foreach (var (key, definition) in SkillCatalog.Shared.Skills)
        {
            if (levels.GetValueOrDefault(key) > definition.Grants.Length) throw new InvalidDataException("Invalid skill level.");
            if (definition.Default != 0) levels[key] = Math.Max(1, levels.GetValueOrDefault(key));
        }
        bool changed;
        do
        {
            changed = false;
            foreach (var (key, definition) in SkillCatalog.Shared.Skills)
                foreach (var grant in definition.Grants.Take((int)levels.GetValueOrDefault(key)).SelectMany(g => g))
                    if (levels.GetValueOrDefault(grant[0]) < grant[1]) { levels[grant[0]] = grant[1]; changed = true; }
        } while (changed);
        return new(new ReadOnlyDictionary<uint, uint>(levels), new ReadOnlyDictionary<uint, uint>(follow));
    }

    /// <summary>A granted skill with no record gets LearnedPriorKnowledge, as natural saves hold it.</summary>
    internal (Dictionary<uint, uint> Levels, Dictionary<uint, uint> Follow) Observe(IEnumerable<uint> keys)
    {
        var levels = new Dictionary<uint, uint>(Levels);
        var changes = new Dictionary<uint, uint>();
        var follow = new Dictionary<uint, uint>();
        foreach (uint key in keys.Distinct())
        {
            if (SkillCatalog.Shared.Skills.GetValueOrDefault(key)?.Observe is not uint record) throw new InvalidOperationException("This skill cannot be learned by observation.");
            if (Observed(key)) continue;
            follow[key] = record;
            if (levels.GetValueOrDefault(key) > 0) continue;
            levels[key] = changes[key] = 1;
            foreach (var grant in SkillCatalog.Shared.Skills[key].Grants[0])
                if (levels.GetValueOrDefault(grant[0]) < grant[1])
                {
                    levels[grant[0]] = changes[grant[0]] = grant[1];
                    if (!Follow.ContainsKey(grant[0])) follow.TryAdd(grant[0], (uint)LearnFrom.LearnedPriorKnowledge);
                }
        }
        if (follow.Count == 0) throw new InvalidOperationException("This skill is already learned by observation.");
        return (changes, follow);
    }
}

public sealed partial class SaveDocument
{
    public SkillState ReadSkills() => SkillState.Read(blob, Layout);

    public SkillState ObserveSkills(IEnumerable<uint> keys)
    {
        uint[] chosen = keys.Distinct().ToArray();
        DlcContent.Refuse(chosen.Any(DlcContent.Shared.Knowledge.Contains));
        var block = SaveRecords.Read(blob, Layout, "KnowledgeSaveData");
        var before = SkillState.Read(blob, block);
        var (changes, follow) = before.Observe(chosen);
        var stored = KnowledgeLevels(blob, block);
        byte[] candidate = RecordLists.Rewrite(blob, Layout, EditBuffer, KnowledgeEdits(block, stored, changes, follow).ToArray());
        SkillState? after = null;
        Transact(candidate, ["KnowledgeSaveData"], (layout, _) =>
        {
            var current = SaveRecords.Read(candidate, layout, "KnowledgeSaveData");
            after = SkillState.Read(candidate, current);
            var expectedLevels = new Dictionary<uint, uint>(stored);
            foreach (var entry in changes) expectedLevels[entry.Key] = entry.Value;
            var expectedFollow = new Dictionary<uint, uint>(before.Follow);
            foreach (var entry in follow) expectedFollow[entry.Key] = entry.Value;
            if (!expectedLevels.OrderBy(p => p.Key).SequenceEqual(KnowledgeLevels(candidate, current).OrderBy(p => p.Key)) ||
                !expectedFollow.OrderBy(p => p.Key).SequenceEqual(after.Follow.OrderBy(p => p.Key)) || !chosen.All(after.Observed))
                throw new InvalidDataException("Skill edit verification failed.");
        });
        return after!;
    }
}
