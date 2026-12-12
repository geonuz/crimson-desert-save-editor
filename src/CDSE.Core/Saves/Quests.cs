namespace CDSE.Core.Saves;

// The adventure journal's main and faction quests (QuestCatalogBuilder). Names: English and Korean, the other languages under Names.
public sealed record QuestChapter(uint Key, string InternalName, string Name, string NameKo, Dictionary<string, string>? Names, uint[] Quests);
public sealed record QuestSection(int Index, string Kind, uint Faction, uint Knowledge, string InternalName, string Name, string NameKo, Dictionary<string, string>? Names, uint[] Quests);
public sealed record QuestRegion(uint Key, string InternalName, string Name, string NameKo, Dictionary<string, string>? Names, QuestSection[] Sections);
public sealed record JournalQuest(uint Key, string InternalName, string Name, string NameKo, Dictionary<string, string>? Names, string Kind,
    uint Chapter, uint Region, uint Faction, int Section, uint[] Missions)
{
    public bool IsMain => Kind == "main";
}
public sealed record QuestBranch(uint Target, uint Condition, bool OnStart, bool HasDelay);
public sealed record JournalMission(uint Key, uint Quest, string InternalName, string Name, string NameKo, Dictionary<string, string>? Names,
    uint? Parent, uint[] Children, uint[] Stages, QuestBranch[] Branches);
public sealed record QuestCatalog(QuestChapter[] Chapters, QuestRegion[] Regions, Dictionary<uint, JournalQuest> Quests,
    Dictionary<uint, JournalMission> Missions, Dictionary<uint, uint[]> SharedStages, Dictionary<string, string> SourceSha256)
{
    public static QuestCatalog Shared { get; } = Embedded.Load<QuestCatalog>("QuestCatalog.json");
    /// <summary>The name in a language (en, ko, ja, …), falling back to English and then to the internal name.</summary>
    public static string Text(string language, string name, string nameKo, Dictionary<string, string>? names, string internalName)
    {
        string text = language switch { "en" => name, "ko" => nameKo, _ => names?.GetValueOrDefault(language) ?? "" };
        return text.Length > 0 ? text : name.Length > 0 ? name : internalName;
    }
    private HashSet<uint>? stages;
    internal IReadOnlySet<uint> Stages => stages ??= Missions.Values.SelectMany(m => m.Stages).ToHashSet();
    // Every mission that runs a stage, the game's missions outside this catalog included.
    internal uint[] Owners(uint stage, uint mission) => SharedStages.TryGetValue(stage, out var owners) ? owners : [mission];
    /// <summary>The missions of a quest, each root followed by its sub-missions, in play order.</summary>
    public IEnumerable<uint> Tree(uint quest) => Walk(Quests[quest].Missions);

    // A recovery can restrict the walk to branches still active in the journal.
    internal List<uint> Walk(uint[] roots, QuestJournalState? active = null)
    {
        var result = new List<uint>();
        var path = new HashSet<uint>();
        var pending = new Stack<(uint Key, bool Leaving)>();
        for (int i = roots.Length - 1; i >= 0; i--) pending.Push((roots[i], false));
        while (pending.TryPop(out var step))
        {
            uint key = step.Key;
            if (step.Leaving) { path.Remove(key); continue; }
            if (!path.Add(key)) throw new InvalidDataException("The quest catalog's missions form a cycle.");
            if (!Missions.TryGetValue(key, out var mission)) throw new InvalidDataException($"Missing quest mission {key}.");
            result.Add(key);
            pending.Push((key, true));
            for (int i = mission.Children.Length - 1; i >= 0; i--)
            {
                uint child = mission.Children[i];
                if (active is null || active.Mission(child) == QuestStatus.InProgress) pending.Push((child, false));
            }
        }
        return result;
    }
}

// QuestStateType: what the save records for a quest, mission or stage.
public enum QuestStatus { NotStarted, Delayed, InProgress, Paused, Closed, Completed, Unknown }

public sealed record QuestJournalState(IReadOnlyDictionary<uint, JournalRecord> Quests, IReadOnlyDictionary<uint, JournalRecord> Missions,
    IReadOnlyDictionary<uint, JournalRecord> Stages, IReadOnlySet<uint> ConnectedStages, IReadOnlySet<uint> DamagedMissions, uint? TraceMission, uint? LastCompletedMainQuest)
{
    public static QuestStatus StatusOf(JournalRecord? record) => record?.State switch
    {
        null or 0 => QuestStatus.NotStarted, 1 => QuestStatus.Delayed, 2 => QuestStatus.InProgress, 3 => QuestStatus.Paused,
        4 => QuestStatus.Closed, 5 => QuestStatus.Completed, _ => QuestStatus.Unknown
    };
    public QuestStatus Quest(uint key) => StatusOf(Quests.GetValueOrDefault(key));
    public QuestStatus Mission(uint key) => StatusOf(Missions.GetValueOrDefault(key));
    public QuestStatus Stage(uint key) => StatusOf(Stages.GetValueOrDefault(key));

    // Quest and mission rows as the challenge journal reads them; stage rows only for the catalog's stages. Mission rows off the
    // game's layout are read but counted as damaged: no edit may rewrite them before Save Doctor repairs them.
    internal static QuestJournalState Read(byte[] raw, ParcLayout layout, SaveObject block)
    {
        var rows = ChallengeState.Read(raw, block);
        var type = layout.Types[layout.TypeIndex("MissionStateData")];
        var damaged = block.Fields.Named("_missionStateList").ListElements.Where(r => RecordLists.Fields(raw, type, r) is null)
            .Select(r => checked((uint)r.ChildFields.Named("_key").Scalar(raw, "MissionKey", 4))).ToHashSet();
        var known = QuestCatalog.Shared.Stages;
        var stages = new Dictionary<uint, JournalRecord>();
        var connected = new HashSet<uint>();
        var list = block.Fields.Named("_stageStateData");
        foreach (var row in list.Elements("StageStateData"))
        {
            uint key = checked((uint)row.ChildFields.Named("_key").Scalar(raw, "StageKey", 4));
            if (!known.Contains(key)) continue;
            ulong? Value(string name, string typeName, int size) => row.ChildFields.Named(name) is { Present: true } field ? field.Scalar(raw, typeName, size) : null;
            if (!stages.TryAdd(key, new((byte?)Value("_state", "QuestStateType", 1), Value("_completedTime", "uint64", 8), Value("_branchedTime", "uint64", 8),
                (uint?)Value("_completedCount", "uint16", 2))))
                throw new InvalidDataException("Duplicate journal identity.");
            if (row.ChildFields.Named("_connectCharacterList") is { Present: true, ListElements.Length: > 0 }) connected.Add(key);
        }
        uint? Key(string name, string typeName) => block.Fields.Named(name) is { Present: true } field ? checked((uint)field.Scalar(raw, typeName, 4)) : null;
        return new(rows.Quest, rows.Mission, stages, connected, damaged, Key("_savedTraceMissionKey", "MissionKey"), Key("_lastCompletedMainQuestKey", "QuestKey"));
    }
}

public sealed partial class SaveDocument
{
    public QuestJournalState ReadQuestJournal() => QuestJournalState.Read(blob, Layout, SaveRecords.Read(blob, Layout, "QuestSaveData"));
}
