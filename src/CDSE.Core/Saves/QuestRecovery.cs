using System.Buffers.Binary;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

public enum CheckpointAction { Restart, Rollback, Skip }
// Why a recovery cannot run on a checkpoint; None when it can.
public enum RecoveryBlock { None, NotInCatalog, Dlc, DamagedRows, QuestNotInProgress, QuestNotStarted, MissionNotInProgress, MissionNotFinished, NothingToRollBack,
    QuestAlreadyCompleted, MissionAlreadyCompleted }

// What a recovery changes, row by row. Started missions and stages go back to in progress (rows added where the save has none),
// closed ones to completed, deleted ones leave the save. Kept stages are left as they are: another mission runs them, or they
// hold connected characters. Held missions follow only on a condition, which Skip leaves to the game. StartsQuest: the quest row
// goes to in progress from not started, waiting or paused. StartsUnstarted: Skip completes a quest or checkpoint the game never
// started, so whatever its start would have run (scripts, items, characters, flags) never ran.
public sealed record CheckpointPlan(CheckpointAction Action, uint Quest, uint Mission,
    uint[] StartedMissions, uint[] ClosedMissions, uint[] DeletedMissions,
    uint[] StartedStages, uint[] AddedStages, uint[] ClosedStages, uint[] DeletedStages, uint[] KeptStages,
    uint[] HeldMissions, bool ReopensQuest, bool StartsQuest = false, bool StartsUnstarted = false)
{
    public int MissionCount => StartedMissions.Length + ClosedMissions.Length + DeletedMissions.Length;
    public int StageCount => StartedStages.Length + AddedStages.Length + ClosedStages.Length + DeletedStages.Length;
}

// Last-resort checkpoint recovery for a stuck quest. The game's runtime scripts and world flags are not run again or undone:
// only the journal rows change.
public static class QuestRecovery
{
    private const uint StartTag = 0x872571C6, CompleteTag = 0x599D2AA7;
    private static QuestCatalog Catalog => QuestCatalog.Shared;

    public static (CheckpointPlan? Plan, RecoveryBlock Block) Plan(QuestJournalState journal, CheckpointAction action, uint quest, uint mission)
    {
        if (!Enum.IsDefined(action)) throw new ArgumentOutOfRangeException(nameof(action));
        if (!Catalog.Quests.ContainsKey(quest) || !Catalog.Missions.TryGetValue(mission, out var m) || m.Quest != quest) return (null, RecoveryBlock.NotInCatalog);
        if (DlcContent.Hidden && DlcContent.Shared.Quests.Contains(quest)) return (null, RecoveryBlock.Dlc);
        if (journal.DamagedMissions.Count > 0) return (null, RecoveryBlock.DamagedRows);
        return action switch
        {
            CheckpointAction.Restart => Restart(journal, quest, mission),
            CheckpointAction.Rollback => Rollback(journal, quest, mission),
            _ => Skip(journal, quest, mission)
        };
    }

    /// <summary>The one reset that fits the checkpoint: Rollback when anything follows it or it is finished, otherwise Restart.</summary>
    public static (CheckpointPlan? Plan, RecoveryBlock Block) ResolveReset(QuestJournalState journal, uint quest, uint mission)
    {
        var rollback = Plan(journal, CheckpointAction.Rollback, quest, mission);
        return rollback.Block == RecoveryBlock.None ? rollback : Plan(journal, CheckpointAction.Restart, quest, mission);
    }

    private static IEnumerable<uint> Next(uint mission) =>
        Catalog.Missions[mission].Branches.Where(b => !b.OnStart && Catalog.Missions.TryGetValue(b.Target, out var t) && t.Quest == Catalog.Missions[mission].Quest).Select(b => b.Target);
    // The catalog is a tree; a mission below itself in a damaged one reads as damage rather than running forever.
    private static IEnumerable<uint> Descendants(uint mission)
    {
        var path = new HashSet<uint> { mission };
        var result = new List<uint>();
        void Walk(uint key)
        {
            foreach (uint child in Catalog.Missions[key].Children)
            {
                if (!path.Add(child)) throw new InvalidDataException("The quest catalog's missions form a cycle.");
                result.Add(child);
                Walk(child);
                path.Remove(child);
            }
        }
        Walk(mission);
        return result;
    }
    private static IEnumerable<uint> Ancestors(uint mission)
    {
        var seen = new HashSet<uint> { mission };
        for (uint? parent = Catalog.Missions[mission].Parent; parent is uint key; parent = Catalog.Missions[key].Parent)
        {
            if (!seen.Add(key)) throw new InvalidDataException("The quest catalog's missions form a cycle.");
            yield return key;
        }
    }
    // A mission and the missions its start branches start with it.
    private static HashSet<uint> Starting(uint mission)
    {
        var result = new HashSet<uint>();
        var queue = new Queue<uint>([mission]);
        while (queue.TryDequeue(out uint key))
            if (Catalog.Missions.ContainsKey(key) && result.Add(key))
                foreach (var b in Catalog.Missions[key].Branches.Where(b => b.OnStart)) queue.Enqueue(b.Target);
        return result;
    }
    // The sub-missions a mission starts with.
    private static HashSet<uint> Initial(uint mission)
    {
        var below = Descendants(mission).ToHashSet();
        return Starting(mission).Where(below.Contains).ToHashSet();
    }
    // The mission and its sub-missions in progress, through those in progress.
    private static List<uint> Active(QuestJournalState journal, uint mission)
    {
        var result = new List<uint> { mission };
        foreach (uint child in Catalog.Missions[mission].Children.Where(c => journal.Mission(c) == QuestStatus.InProgress)) result.AddRange(Active(journal, child));
        return result;
    }
    // A stage may change when every other mission that runs it is part of the edit or has not started.
    private static bool Free(QuestJournalState journal, uint stage, uint mission, IReadOnlySet<uint> edited) =>
        Catalog.Owners(stage, mission).All(o => edited.Contains(o) || journal.Mission(o) == QuestStatus.NotStarted);
    private static (uint Stage, uint Mission)[] StagesOf(IEnumerable<uint> missions) =>
        missions.SelectMany(m => Catalog.Missions[m].Stages.Select(s => (s, m))).DistinctBy(p => p.s).ToArray();

    private static (CheckpointPlan?, RecoveryBlock) Restart(QuestJournalState journal, uint quest, uint mission)
    {
        if (journal.Quest(quest) != QuestStatus.InProgress) return (null, RecoveryBlock.QuestNotInProgress);
        if (journal.Mission(mission) != QuestStatus.InProgress) return (null, RecoveryBlock.MissionNotInProgress);
        var started = Active(journal, mission);
        if (Catalog.Missions[mission].Children.Length > 0 && started.Count == 1) started.AddRange(Initial(mission));
        var set = started.ToHashSet();
        var stages = StagesOf(started);
        uint[] added = stages.Where(p => !journal.Stages.ContainsKey(p.Stage)).Select(p => p.Stage).ToArray();
        uint[] reset = stages.Where(p => journal.Stages.ContainsKey(p.Stage) && Free(journal, p.Stage, p.Mission, set)).Select(p => p.Stage).ToArray();
        uint[] kept = stages.Select(p => p.Stage).Except(added).Except(reset).ToArray();
        return (new(CheckpointAction.Restart, quest, mission, [.. started], [], [], reset, added, [], [], kept, [], false), RecoveryBlock.None);
    }

    private static (CheckpointPlan?, RecoveryBlock) Rollback(QuestJournalState journal, uint quest, uint mission)
    {
        if (journal.Quest(quest) is not (QuestStatus.InProgress or QuestStatus.Paused or QuestStatus.Closed or QuestStatus.Completed)) return (null, RecoveryBlock.QuestNotStarted);
        var status = journal.Mission(mission);
        if (status is not (QuestStatus.InProgress or QuestStatus.Closed or QuestStatus.Completed)) return (null, RecoveryBlock.MissionNotFinished);
        var initial = Initial(mission);
        var ancestors = Ancestors(mission).ToArray();
        var restarted = new HashSet<uint>([mission, .. initial]);
        var kept = new HashSet<uint>([.. restarted, .. ancestors]);
        // Everything that follows: the checkpoints completion branches lead to from the target, what it starts with and its parents,
        // with their sub-missions, and the target's other sub-missions.
        var downstream = new HashSet<uint>(Descendants(mission).Where(k => !kept.Contains(k)));
        var queue = new Queue<uint>(kept.Concat(downstream));
        while (queue.TryDequeue(out uint key))
            foreach (uint next in Next(key))
                foreach (uint follower in Starting(next).Concat(Descendants(next)).Prepend(next))
                    if (!kept.Contains(follower) && downstream.Add(follower)) queue.Enqueue(follower);
        uint[] deleted = downstream.Where(journal.Missions.ContainsKey).Order().ToArray();
        if (status == QuestStatus.InProgress && deleted.Length == 0) return (null, RecoveryBlock.NothingToRollBack);
        uint[] started = [.. restarted.Where(k => k == mission || journal.Mission(k) != QuestStatus.InProgress), .. ancestors.Where(k => journal.Mission(k) != QuestStatus.InProgress)];
        var startedSet = started.ToHashSet();
        var edited = new HashSet<uint>([.. restarted, .. downstream]);
        var own = StagesOf(restarted);
        uint[] reset = own.Where(p => journal.Stages.ContainsKey(p.Stage) && Free(journal, p.Stage, p.Mission, edited)).Select(p => p.Stage).ToArray();
        var ownSet = own.Select(p => p.Stage).ToHashSet();
        var following = StagesOf(deleted).Where(p => !ownSet.Contains(p.Stage) && journal.Stages.ContainsKey(p.Stage)).ToArray();
        uint[] removed = following.Where(p => !journal.ConnectedStages.Contains(p.Stage) && Free(journal, p.Stage, p.Mission, downstream)).Select(p => p.Stage).ToArray();
        uint[] untouched = own.Where(p => journal.Stages.ContainsKey(p.Stage)).Select(p => p.Stage).Concat(following.Select(p => p.Stage)).Except(reset).Except(removed).ToArray();
        return (new(CheckpointAction.Rollback, quest, mission, started, [], deleted, reset, [], [], removed, untouched, [],
            journal.Quest(quest) == QuestStatus.Completed), RecoveryBlock.None);
    }

    private static bool Finished(QuestStatus status) => status is QuestStatus.Completed or QuestStatus.Closed or QuestStatus.Unknown;

    // Completes the checkpoint and starts what follows it. A checkpoint (or quest) the game has not started yet is completed too,
    // with its sub-missions, and the quest and the parents it sits in are set in progress; the plan says so (StartsUnstarted).
    private static (CheckpointPlan?, RecoveryBlock) Skip(QuestJournalState journal, uint quest, uint mission)
    {
        var questStatus = journal.Quest(quest);
        var missionStatus = journal.Mission(mission);
        if (Finished(questStatus)) return (null, RecoveryBlock.QuestAlreadyCompleted);
        if (Finished(missionStatus)) return (null, RecoveryBlock.MissionAlreadyCompleted);
        bool startsQuest = questStatus != QuestStatus.InProgress;
        bool startsUnstarted = startsQuest || missionStatus != QuestStatus.InProgress;
        var closed = missionStatus == QuestStatus.InProgress ? Active(journal, mission)
            : [mission, .. Descendants(mission).Where(k => journal.Mission(k) != QuestStatus.Completed)];
        var closedSet = closed.ToHashSet();
        var inside = Descendants(mission).ToHashSet();
        var started = new List<uint>(); var held = new List<uint>();
        bool Done(uint key) => closedSet.Contains(key) || journal.Mission(key) == QuestStatus.Completed && !started.Contains(key);
        // What a completed mission's completion branches lead to, outside the checkpoint itself: started, or on a condition left to the game.
        void Follow(uint from)
        {
            foreach (var branch in Catalog.Missions[from].Branches.Where(b => !b.OnStart && Next(from).Contains(b.Target)))
            {
                if (Done(branch.Target) || inside.Contains(branch.Target)) continue;
                if (branch.Condition != 0) { held.Add(branch.Target); continue; }
                foreach (uint key in Starting(branch.Target))
                    if (!Done(key) && journal.Mission(key) != QuestStatus.InProgress && !started.Contains(key)) started.Add(key);
            }
        }
        foreach (uint key in closed.ToArray()) Follow(key);
        // A parent completes with its last sub-mission, and its own completion branches follow.
        uint current = mission;
        while (Catalog.Missions[current].Parent is uint parent && Catalog.Missions[parent].Children.All(Done))
        {
            if (journal.Mission(parent) != QuestStatus.Completed && closedSet.Add(parent)) closed.Add(parent);
            Follow(parent);
            current = parent;
        }
        // The parents still open around it run on: one the game has not started starts with it.
        foreach (uint ancestor in Ancestors(current))
            if (!Done(ancestor) && journal.Mission(ancestor) != QuestStatus.InProgress && !started.Contains(ancestor)) started.Insert(0, ancestor);
        var own = StagesOf(closed).Where(p => journal.Stages.ContainsKey(p.Stage) && journal.Stage(p.Stage) != QuestStatus.Completed).ToArray();
        uint[] finished = own.Where(p => Free(journal, p.Stage, p.Mission, closedSet)).Select(p => p.Stage).ToArray();
        uint[] added = StagesOf(started).Select(p => p.Stage).Where(s => !journal.Stages.ContainsKey(s)).Distinct().ToArray();
        uint[] kept = own.Select(p => p.Stage).Except(finished).ToArray();
        uint[] waiting = held.Where(k => !Done(k) && journal.Mission(k) != QuestStatus.InProgress && !started.Contains(k)).Distinct().ToArray();
        return (new(CheckpointAction.Skip, quest, mission, [.. started], [.. closed], [], [], added, finished, [], kept, waiting, false, startsQuest, startsUnstarted), RecoveryBlock.None);
    }

    internal static string Reason(RecoveryBlock block) => block switch
    {
        RecoveryBlock.NotInCatalog => "Select a checkpoint of this quest.",
        RecoveryBlock.Dlc => "DLC content cannot be added to a game without the DLC installed.",
        RecoveryBlock.QuestNotInProgress => "The quest is not in progress.",
        RecoveryBlock.QuestNotStarted => "The quest has not started.",
        RecoveryBlock.MissionNotInProgress => "The checkpoint is not in progress.",
        RecoveryBlock.MissionNotFinished => "The checkpoint has not been reached.",
        RecoveryBlock.NothingToRollBack => "Nothing follows this checkpoint yet.",
        RecoveryBlock.QuestAlreadyCompleted => "The quest is already completed.",
        RecoveryBlock.MissionAlreadyCompleted => "The checkpoint is already completed.",
        _ => ""
    };

    internal static CheckpointPlan Require(QuestJournalState journal, CheckpointAction action, uint quest, uint mission)
    {
        var (plan, block) = Plan(journal, action, quest, mission);
        if (block == RecoveryBlock.DamagedRows) throw new InvalidDataException("Damaged mission row. Repair the save with File > Save Doctor first.");
        if (block == RecoveryBlock.Dlc) DlcContent.Refuse(true);
        return plan ?? throw new InvalidOperationException(Reason(block));
    }

    // ---- writing a plan

    internal static Dictionary<string, ScalarValue> StartedMission(uint key, uint[]? used, ulong timestamp, bool branch)
    {
        var fields = new Dictionary<string, ScalarValue>
        {
            ["_key"] = new("MissionKey", 4, key), ["_state"] = new("QuestStateType", 1, 2), ["_uiState"] = new("MissionUIState", 1, 1),
            ["_usedTagList"] = new("StringInfoKey", 4, 0, [StartTag]),
            ["_completedTime"] = ScalarValue.Remove, ["_delayedTime"] = ScalarValue.Remove, ["_delayedFromMissionKey"] = ScalarValue.Remove, ["_completeCount"] = ScalarValue.Remove
        };
        // Every mission row in reference saves has _newAlarm, always 0.
        if (branch || used is null) { fields["_branchedTime"] = new("uint64", 8, timestamp); fields["_newAlarm"] = new("bool", 1, 0); }
        return fields;
    }

    internal static Dictionary<string, ScalarValue> ClosedMission(uint key, uint[]? used, ulong timestamp)
    {
        var fields = new Dictionary<string, ScalarValue>
        {
            ["_key"] = new("MissionKey", 4, key), ["_state"] = new("QuestStateType", 1, 5), ["_completedTime"] = new("uint64", 8, timestamp),
            ["_delayedTime"] = ScalarValue.Remove, ["_delayedFromMissionKey"] = ScalarValue.Remove
        };
        uint[] tags = (used ?? []).Union([StartTag, CompleteTag]).ToArray();
        if (used is null || tags.Length != used.Length) fields["_usedTagList"] = new("StringInfoKey", 4, 0, tags);
        if (used is null) { fields["_uiState"] = new("MissionUIState", 1, 1); fields["_branchedTime"] = new("uint64", 8, timestamp); fields["_newAlarm"] = new("bool", 1, 0); }
        return fields;
    }

    private static readonly string[] Unfinished = ["_completedTime", "_completedCount", "_delayedTime", "_delayedFromMissionKey", "_delayedFromStageKey", "_isWaitBranch", "_isSkipComplete"];
    private static readonly string[] Delays = ["_delayedTime", "_delayedFromMissionKey", "_delayedFromStageKey"];
    internal static void StartStage(JsonObject row)
    {
        row["_state"] = JsonValue.Create((byte)2);
        foreach (string name in Unfinished) row.Remove(name);
    }
    // Completed stages in game saves all count their completions.
    internal static void CloseStage(JsonObject row, ulong timestamp)
    {
        row["_state"] = JsonValue.Create((byte)5);
        row["_completedTime"] = JsonValue.Create(timestamp);
        if (!row.ContainsKey("_completedCount")) row["_completedCount"] = JsonValue.Create((ushort)1);
        foreach (string name in Delays) row.Remove(name);
    }
    internal static JsonObject NewStage(uint key, ulong timestamp) => new()
    {
        ["$type"] = "StageStateData", ["_key"] = JsonValue.Create(key), ["_state"] = JsonValue.Create((byte)2), ["_branchedTime"] = JsonValue.Create(timestamp)
    };

    // StageStateData holds texts and object lists, which RecordLists.Fields does not read, and a save has some 50,000 of them:
    // only the rows the plan touches are written again, each checked to read back to its own bytes first. Added rows follow
    // the last row, so they ride on its replacement, or on the header's in an empty list: Relocate takes no insertion where the
    // next field's replacement starts. The list's count moves with them.
    internal static List<(int Start, int End, Func<int, byte[]> Encode)> StageRegions(byte[] raw, ParcLayout layout, SaveField list, CheckpointPlan plan, ulong timestamp)
    {
        if (!list.Present) throw new InvalidDataException("Missing quest stage list.");
        var rows = list.Elements("StageStateData");
        var needed = plan.StartedStages.Concat(plan.ClosedStages).Concat(plan.DeletedStages).ToHashSet();
        var found = new Dictionary<uint, SaveField>();
        foreach (var row in rows)
        {
            uint key = checked((uint)row.ChildFields.Named("_key").Scalar(raw, "StageKey", 4));
            if (needed.Contains(key) && !found.TryAdd(key, row)) throw new InvalidDataException("Duplicate journal identity.");
        }
        if (found.Count != needed.Count) throw new InvalidDataException("Missing quest stage row.");
        JsonObject Read(SaveField row)
        {
            var json = SaveDocument.ObjectJson(raw, row, "stage", texts: true);
            if (!SaveDocument.ObjectBytes(layout, json, row.StartOffset, "stage", texts: true).AsSpan().SequenceEqual(raw.AsSpan(row.StartOffset, row.EndOffset - row.StartOffset)))
                throw new InvalidDataException("Quest stage row does not round-trip.");
            return json;
        }
        var touched = new SortedDictionary<int, (SaveField Row, JsonObject? Json)>();
        foreach (uint key in plan.StartedStages) { var json = Read(found[key]); StartStage(json); touched[found[key].StartOffset] = (found[key], json); }
        foreach (uint key in plan.ClosedStages) { var json = Read(found[key]); CloseStage(json, timestamp); touched[found[key].StartOffset] = (found[key], json); }
        foreach (uint key in plan.DeletedStages) touched[found[key].StartOffset] = (found[key], null);
        var added = plan.AddedStages.Select(k => NewStage(k, timestamp)).ToArray();
        var regions = new List<(int, int, Func<int, byte[]>)>();
        // A list header is the marker, count, a reserved byte, the next id and 8 more bytes; rows follow it.
        if (added.Length > 0 && (rows.Length > 0 ? rows[^1].EndOffset : list.StartOffset + 18) != list.EndOffset)
            throw new InvalidDataException("Invalid quest stage list.");
        if (added.Length > 0 && rows.Length > 0 && !touched.ContainsKey(rows[^1].StartOffset))
        {
            // An untouched object's trailing payload size stays the same even if earlier edits move it.
            // Leave its body to Relocate so nested pointers move without a JSON round-trip.
            int end = list.EndOffset;
            byte[] size = raw.AsSpan(end - sizeof(uint), sizeof(uint)).ToArray();
            regions.Add((end - sizeof(uint), end, start => Tail(end, size, start)));
        }
        // The replacement that ends the list carries the added rows after its own bytes.
        byte[] Tail(int end, byte[] head, int start)
        {
            if (added.Length == 0 || end != list.EndOffset) return head;
            using var output = new MemoryStream();
            output.Write(head);
            foreach (var stage in added) output.Write(SaveDocument.ObjectBytes(layout, stage, checked(start + (int)output.Position), "stage", texts: true));
            return output.ToArray();
        }
        int count = rows.Length + added.Length - plan.DeletedStages.Length;
        if (raw[list.StartOffset] != 0 || BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(list.StartOffset + 1)) != rows.Length) throw new InvalidDataException("Invalid quest stage list.");
        if (count != rows.Length)
        {
            // In an empty list the count's replacement runs to the end of the header, so the added rows can follow it.
            int end = rows.Length == 0 ? list.EndOffset : list.StartOffset + 5;
            byte[] head = raw.AsSpan(list.StartOffset + 1, end - list.StartOffset - 1).ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(head, count);
            regions.Add((list.StartOffset + 1, end, start => Tail(end, head, start)));
        }
        foreach (var (row, json) in touched.Values)
            regions.Add((row.StartOffset, row.EndOffset, start => Tail(row.EndOffset, json is null ? [] : SaveDocument.ObjectBytes(layout, json, start, "stage", texts: true), start)));
        return regions;
    }
}

public sealed partial class SaveDocument
{
    public CheckpointPlan PreviewRestartCheckpoint(uint questKey, uint missionKey) => QuestRecovery.Require(ReadQuestJournal(), CheckpointAction.Restart, questKey, missionKey);
    public CheckpointPlan PreviewRollbackToCheckpoint(uint questKey, uint targetMissionKey) => QuestRecovery.Require(ReadQuestJournal(), CheckpointAction.Rollback, questKey, targetMissionKey);
    public CheckpointPlan PreviewSkipCheckpoint(uint questKey, uint missionKey) => QuestRecovery.Require(ReadQuestJournal(), CheckpointAction.Skip, questKey, missionKey);

    public QuestJournalState RestartMissionCheckpoint(uint questKey, uint missionKey, bool allowRecovery = false) => Recover(CheckpointAction.Restart, questKey, missionKey, allowRecovery);
    public QuestJournalState RollbackToCheckpoint(uint questKey, uint targetMissionKey, bool allowRecovery = false) => Recover(CheckpointAction.Rollback, questKey, targetMissionKey, allowRecovery);
    public QuestJournalState SkipMissionCheckpoint(uint questKey, uint missionKey, bool allowRecovery = false) => Recover(CheckpointAction.Skip, questKey, missionKey, allowRecovery);

    private QuestJournalState Recover(CheckpointAction action, uint quest, uint mission, bool allowRecovery)
    {
        if (!allowRecovery) throw new InvalidOperationException("Quest recovery is off. Turn on Unlock game limits and quest recovery in Settings first.");
        DlcContent.Refuse(DlcContent.Shared.Quests.Contains(quest));
        var block = SaveRecords.Read(blob, Layout, "QuestSaveData");
        var before = QuestJournalState.Read(blob, Layout, block);
        var plan = QuestRecovery.Require(before, action, quest, mission);
        ulong timestamp = before.Quests.Values.Concat(before.Missions.Values).SelectMany(r => new[] { r.Completed ?? 0, r.Branched ?? 0 }).DefaultIfEmpty().Max();
        if (timestamp == 0 || timestamp >= 1UL << 63) throw new InvalidDataException("No usable quest timestamp.");

        var type = Layout.Types[Layout.TypeIndex("MissionStateData")];
        var rows = block.Fields.Named("_missionStateList").ListElements.ToDictionary(r => checked((uint)r.ChildFields.Named("_key").Scalar(blob, "MissionKey", 4)));
        uint[]? Used(uint key) => rows.TryGetValue(key, out var row)
            ? UsedTags(RecordLists.Fields(blob, type, row) ?? throw new InvalidDataException("Damaged mission row. Repair the save with File > Save Doctor first.")) : null;
        var missions = new Dictionary<uint, Dictionary<string, ScalarValue>>();
        foreach (uint key in plan.StartedMissions) missions[key] = QuestRecovery.StartedMission(key, Used(key), timestamp, branch: action == CheckpointAction.Skip);
        foreach (uint key in plan.ClosedMissions) missions[key] = QuestRecovery.ClosedMission(key, Used(key), timestamp);
        foreach (uint key in plan.DeletedMissions) missions[key] = ListRow.Delete;
        var edits = new List<ListEdit> { new(block.Fields.Named("_missionStateList"), "MissionStateData", "_key", missions) };
        if (plan.ReopensQuest || plan.StartsQuest)
        {
            // A quest the save has no row for gets one as the game writes a started quest: its key and state only.
            var row = new Dictionary<string, ScalarValue> { ["_questKey"] = new("QuestKey", 4, quest), ["_state"] = new("QuestStateType", 1, 2) };
            if (before.Quests.ContainsKey(quest)) row["_completedTime"] = ScalarValue.Remove;
            edits.Add(new(block.Fields.Named("_questStateList"), "QuestStateData", "_questKey", new() { [quest] = row }));
        }
        var regions = RecordLists.Regions(blob, Layout, edits).ToList();
        regions.AddRange(QuestRecovery.StageRegions(blob, Layout, block.Fields.Named("_stageStateData"), plan, timestamp));
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        // A checkpoint already at its start writes every row back as it was: no edit to record.
        if (candidate.AsSpan().SequenceEqual(blob)) return before;
        int stageRows = block.Fields.Named("_stageStateData").ListElements.Length;
        QuestJournalState after = null!;
        Transact(candidate, ["QuestSaveData"], (layout, _) =>
        {
            var written = SaveRecords.Read(candidate, layout, "QuestSaveData");
            after = QuestJournalState.Read(candidate, layout, written);
            if (!Matches(before, after, plan) || written.Fields.Named("_stageStateData").ListElements.Length != stageRows + plan.AddedStages.Length - plan.DeletedStages.Length)
                throw new InvalidDataException("Quest recovery verification failed.");
        });
        return after;
    }

    // Exactly the planned rows changed, to the planned states, and every other row reads as before.
    private static bool Matches(QuestJournalState before, QuestJournalState after, CheckpointPlan plan)
    {
        bool Rows(IReadOnlyDictionary<uint, JournalRecord> old, IReadOnlyDictionary<uint, JournalRecord> now, uint[] started, uint[] closed, uint[] deleted)
        {
            var changed = started.Concat(closed).Concat(deleted).ToHashSet();
            return started.All(k => QuestJournalState.StatusOf(now.GetValueOrDefault(k)) == QuestStatus.InProgress) &&
                closed.All(k => QuestJournalState.StatusOf(now.GetValueOrDefault(k)) == QuestStatus.Completed) &&
                deleted.All(k => !now.ContainsKey(k)) &&
                old.Keys.Concat(now.Keys).Where(k => !changed.Contains(k)).All(k => Equals(old.GetValueOrDefault(k), now.GetValueOrDefault(k)));
        }
        return Rows(before.Missions, after.Missions, plan.StartedMissions, plan.ClosedMissions, plan.DeletedMissions) &&
            Rows(before.Stages, after.Stages, [.. plan.StartedStages, .. plan.AddedStages], plan.ClosedStages, plan.DeletedStages) &&
            Rows(before.Quests, after.Quests, plan.ReopensQuest || plan.StartsQuest ? [plan.Quest] : [], [], []) &&
            before.ConnectedStages.SetEquals(after.ConnectedStages) && after.DamagedMissions.Count == 0 &&
            before.TraceMission == after.TraceMission && before.LastCompletedMainQuest == after.LastCompletedMainQuest;
    }
}
