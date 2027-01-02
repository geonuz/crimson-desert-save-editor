using System.Buffers.Binary;
using System.IO;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class QuestTests
{
    private static QuestCatalog Catalog => QuestCatalog.Shared;

    [TestMethod]
    [TestCategory("Unit")]
    public void CatalogGroupsMainQuestsByChapterAndFactionQuestsByRegion()
    {
        uint[] chapters = Catalog.Chapters.SelectMany(c => c.Quests).ToArray();
        CollectionAssert.AreEquivalent(Catalog.Quests.Values.Where(q => q.IsMain).Select(q => q.Key).ToArray(), chapters);
        Assert.IsTrue(Catalog.Chapters.Length > 0 && Catalog.Chapters.All(c => c.Quests.Length > 0 && c.Quests.All(q => Catalog.Quests[q].Chapter == c.Key)));

        var sections = Catalog.Regions.SelectMany(r => r.Sections.Select(s => (Region: r.Key, Section: s))).ToArray();
        uint[] faction = sections.SelectMany(s => s.Section.Quests).ToArray();
        CollectionAssert.AreEquivalent(Catalog.Quests.Values.Where(q => !q.IsMain).Select(q => q.Key).ToArray(), faction);
        Assert.IsTrue(sections.Length > 0 && sections.All(s => s.Section.Quests.Length > 0 && s.Section.Quests.All(q => Catalog.Quests[q] is var quest &&
            quest.Region == s.Region && quest.Faction == s.Section.Faction && quest.Section == s.Section.Index)));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void MissionTreesAndBranchesStayInsideTheirQuest()
    {
        foreach (var quest in Catalog.Quests.Values)
        {
            uint[] tree = Catalog.Tree(quest.Key).ToArray();
            CollectionAssert.AllItemsAreUnique(tree, quest.InternalName);
            CollectionAssert.AreEquivalent(Catalog.Missions.Values.Where(m => m.Quest == quest.Key).Select(m => m.Key).ToArray(), tree, quest.InternalName);
            Assert.IsTrue(quest.Missions.Length > 0 && quest.Missions.All(m => Catalog.Missions[m].Parent is null), quest.InternalName);
        }
        foreach (var mission in Catalog.Missions.Values)
        {
            Assert.IsTrue(mission.Children.All(c => Catalog.Missions[c].Parent == mission.Key), mission.InternalName);
            if (mission.Parent is uint parent) CollectionAssert.Contains(Catalog.Missions[parent].Children, mission.Key, mission.InternalName);
            Assert.IsTrue(mission.Branches.All(b => Catalog.Missions.TryGetValue(b.Target, out var target) && target.Quest == mission.Quest), mission.InternalName);
            Assert.IsTrue(mission.Name.Length + mission.InternalName.Length > 0);
        }
        var owners = Catalog.Missions.Values.SelectMany(m => m.Stages.Select(s => (Stage: s, Mission: m.Key))).Distinct().ToLookup(p => p.Stage, p => p.Mission);
        foreach (var (stage, shared) in Catalog.SharedStages)
        {
            Assert.IsTrue(shared.Length > 1, stage.ToString());
            CollectionAssert.IsSubsetOf(owners[stage].ToArray(), shared, stage.ToString());
        }
        Assert.IsTrue(owners.Where(o => o.Count() > 1).All(o => Catalog.SharedStages.ContainsKey(o.Key)));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RecoveryWalkStopsAtInactiveBranchesAndRejectsActiveCycles()
    {
        var mission = Catalog.Missions.Values.First();
        var catalog = Catalog with { Missions = new() { [1] = mission with { Key = 1, Children = [2] }, [2] = mission with { Key = 2, Children = [1] } } };
        var journal = Journal(mission.Quest, 2, 1, 2);
        CollectionAssert.AreEqual(new uint[] { 1 }, catalog.Walk([1], journal));
        Assert.ThrowsExactly<InvalidDataException>(() => catalog.Walk([1]));
        var active = journal with { Missions = new Dictionary<uint, JournalRecord> { [1] = new(2, null, 1), [2] = new(2, null, 1) } };
        Assert.ThrowsExactly<InvalidDataException>(() => catalog.Walk([1], active));
    }

    private static QuestJournalState Journal(uint quest, byte? questState, uint mission, byte? missionState, bool damaged = false) => new(
        questState is byte q ? new Dictionary<uint, JournalRecord> { [quest] = new(q, null, 1) } : [],
        missionState is byte m ? new Dictionary<uint, JournalRecord> { [mission] = new(m, null, 1) } : [],
        new Dictionary<uint, JournalRecord>(), new HashSet<uint>(), damaged ? new HashSet<uint> { mission } : [], null, null);

    [TestMethod]
    [TestCategory("Unit")]
    public void RecoveryPlansFollowTheJournalAndRefuseWhatItCannotRecover()
    {
        var quest = Catalog.Quests[Catalog.Chapters[0].Quests[0]];
        uint mission = quest.Missions[0];
        var stages = Catalog.Missions[mission].Stages;

        var (restart, block) = QuestRecovery.Plan(Journal(quest.Key, 2, mission, 2), CheckpointAction.Restart, quest.Key, mission);
        Assert.AreEqual(RecoveryBlock.None, block);
        CollectionAssert.Contains(restart!.StartedMissions, mission);
        CollectionAssert.IsSubsetOf(stages.Where(s => !Catalog.SharedStages.ContainsKey(s)).ToArray(), restart.AddedStages);

        var (skip, _) = QuestRecovery.Plan(Journal(quest.Key, 2, mission, 2), CheckpointAction.Skip, quest.Key, mission);
        CollectionAssert.Contains(skip!.ClosedMissions, mission);
        CollectionAssert.DoesNotContain(skip.StartedMissions, mission);
        Assert.IsFalse(skip.StartsQuest || skip.StartsUnstarted, "A checkpoint in progress completes without starting anything new.");

        foreach (byte? state in new byte?[] { null, 1, 3 })
        {
            var (unstarted, unstartedBlock) = QuestRecovery.Plan(Journal(quest.Key, state, mission, null), CheckpointAction.Skip, quest.Key, mission);
            Assert.AreEqual(RecoveryBlock.None, unstartedBlock, state?.ToString() ?? "no row");
            Assert.IsTrue(unstarted!.StartsQuest && unstarted.StartsUnstarted);
            CollectionAssert.Contains(unstarted.ClosedMissions, mission);
        }
        var (pending, _) = QuestRecovery.Plan(Journal(quest.Key, 2, mission, null), CheckpointAction.Skip, quest.Key, mission);
        Assert.IsFalse(pending!.StartsQuest);
        Assert.IsTrue(pending.StartsUnstarted, "A checkpoint not reached yet is skipped past its start.");

        var (reset, resetBlock) = QuestRecovery.ResolveReset(Journal(quest.Key, 5, mission, 5), quest.Key, mission);
        Assert.AreEqual(RecoveryBlock.None, resetBlock);
        Assert.AreEqual(CheckpointAction.Rollback, reset!.Action);
        var (fresh, _) = QuestRecovery.ResolveReset(Journal(quest.Key, 2, mission, 2), quest.Key, mission);
        Assert.AreEqual(CheckpointAction.Restart, fresh!.Action);
        Assert.AreEqual(RecoveryBlock.QuestNotInProgress, QuestRecovery.ResolveReset(Journal(quest.Key, null, mission, null), quest.Key, mission).Block);

        var (rollback, _) = QuestRecovery.Plan(Journal(quest.Key, 5, mission, 5), CheckpointAction.Rollback, quest.Key, mission);
        CollectionAssert.Contains(rollback!.StartedMissions, mission);
        Assert.IsTrue(rollback.ReopensQuest);

        Assert.AreEqual(RecoveryBlock.QuestNotInProgress, QuestRecovery.Plan(Journal(quest.Key, 5, mission, 2), CheckpointAction.Restart, quest.Key, mission).Block);
        Assert.AreEqual(RecoveryBlock.MissionAlreadyCompleted, QuestRecovery.Plan(Journal(quest.Key, 2, mission, 5), CheckpointAction.Skip, quest.Key, mission).Block);
        Assert.AreEqual(RecoveryBlock.QuestAlreadyCompleted, QuestRecovery.Plan(Journal(quest.Key, 5, mission, 2), CheckpointAction.Skip, quest.Key, mission).Block);
        Assert.AreEqual(RecoveryBlock.QuestNotStarted, QuestRecovery.Plan(Journal(quest.Key, null, mission, null), CheckpointAction.Rollback, quest.Key, mission).Block);
        Assert.AreEqual(RecoveryBlock.MissionNotFinished, QuestRecovery.Plan(Journal(quest.Key, 2, mission, null), CheckpointAction.Rollback, quest.Key, mission).Block);
        Assert.AreEqual(RecoveryBlock.DamagedRows, QuestRecovery.Plan(Journal(quest.Key, 2, mission, 2, damaged: true), CheckpointAction.Restart, quest.Key, mission).Block);
        uint other = Catalog.Quests.Values.First(q => q.Key != quest.Key).Key;
        Assert.AreEqual(RecoveryBlock.NotInCatalog, QuestRecovery.Plan(Journal(other, 2, mission, 2), CheckpointAction.Restart, other, mission).Block);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void StagesAppendOnTheReplacementThatEndsTheList()
    {
        (string, (string, string, ushort, ushort)[])[] types =
        [
            ("QuestSaveData", [("_stageStateData", "StageStateData", 6, 0), ("_after", "uint32", 0, 4)]),
            ("StageStateData", [("_key", "StageKey", 0, 4), ("_state", "QuestStateType", 2, 1), ("_branchedTime", "uint64", 0, 8)]),
        ];
        var plan = new CheckpointPlan(CheckpointAction.Restart, 1, 2, [], [], [], [], [100u, 101u], [], [], [], [], false);
        foreach (var (existing, restartLast) in new[] { (0, false), (2, false), (2, true) })
        {
            var writer = new BlobWriter(0, types);
            writer.Block([0b11], () =>
            {
                writer.List(existing);
                for (int i = 0; i < existing; i++) writer.Object(1, [0b111], () => writer.U32(10 + (uint)i).Bytes(5).U64(1000));
                writer.U32(7);
            });
            byte[] raw = writer.Finish();
            var layout = ParcLayout.Parse(raw);
            var list = SaveRecords.Read(raw, layout, "QuestSaveData").Fields.Named("_stageStateData");
            var edit = restartLast ? plan with { StartedStages = [11] } : plan;
            var regions = QuestRecovery.StageRegions(raw, layout, list, edit, 5000);
            int last = restartLast ? list.ListElements[^1].StartOffset : list.EndOffset - sizeof(uint);
            CollectionAssert.AreEquivalent((existing == 0 ? new[] { (list.StartOffset + 1, list.EndOffset) } : [(list.StartOffset + 1, list.StartOffset + 5), (last, list.EndOffset)]),
                regions.Select(r => (r.Start, r.End)).ToArray(), existing.ToString());
            // The next field may be rewritten in the same edit; its replacement starts where the list ends.
            var after = SaveRecords.Read(raw, layout, "QuestSaveData").Fields.Named("_after");
            Assert.AreEqual(list.EndOffset, after.StartOffset);
            regions.Add((after.StartOffset, after.EndOffset, _ => [8, 0, 0, 0]));
            byte[] candidate = RecordLists.RewriteRegions(raw, n => new byte[n], regions);
            var edited = ParcLayout.Parse(candidate);
            ParcReader.Validate(candidate, edited);
            var fields = SaveRecords.Read(candidate, edited, "QuestSaveData").Fields;
            if (existing > 0)
                Assert.AreEqual(restartLast ? 2UL : 5UL, fields.Named("_stageStateData").ListElements[1].ChildFields.Named("_state").Scalar(candidate, "QuestStateType", 1));
            CollectionAssert.AreEqual(Enumerable.Range(10, existing).Select(i => (ulong)i).Concat(new[] { 100UL, 101UL }).ToArray(),
                fields.Named("_stageStateData").ListElements.Select(r => r.ChildFields.Named("_key").Scalar(candidate, "StageKey", 4)).ToArray());
            Assert.AreEqual(8UL, fields.Named("_after").Scalar(candidate, "uint32", 4));
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => QuestRecovery.Plan(null!, (CheckpointAction)99, 1, 1));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void StageAppendPreservesUntouchedIndexedDataAndHandlesLastRowEdits()
    {
        var writer = new BlobWriter(0,
            ("QuestSaveData", [("_stageStateData", "StageStateData", 6, 0), ("_after", "uint32", 0, 4)]),
            ("StageStateData", [("_key", "StageKey", 0, 4), ("_state", "QuestStateType", 2, 1), ("_branchedTime", "uint64", 0, 8),
                ("_completedTime", "uint64", 0, 8), ("_completedCount", "uint16", 0, 2), ("_indexed", "Extra", 7, 0)]),
            ("Extra", [("_value", "uint32", 0, 4)]));
        writer.Block([3], () =>
        {
            writer.List(2);
            writer.Object(1, [0b011111], () => writer.U32(10).Bytes(5).U64(1).U64(2).U16(1).Bytes(1));
            writer.Object(1, [0b100111], () =>
            {
                writer.U32(11).Bytes(2).U64(1).List(1, 9);
                writer.Object(2, [1], () => writer.U32(42), 8);
            });
            writer.U32(7);
        });
        byte[] raw = writer.Finish(), original = raw.ToArray();
        var layout = ParcLayout.Parse(raw);
        ParcReader.Validate(raw, layout);
        var fields = SaveRecords.Read(raw, layout, "QuestSaveData").Fields;
        var list = fields.Named("_stageStateData");
        var after = fields.Named("_after");
        var plan = new CheckpointPlan(CheckpointAction.Restart, 1, 2, [], [], [], [10], [100], [], [], [], [], false);

        // A kind-7 list cannot round-trip through ObjectJson. Editing that row must still fail.
        Assert.ThrowsExactly<InvalidDataException>(() => QuestRecovery.StageRegions(raw, layout, list, plan with { StartedStages = [11] }, 5000));
        foreach (bool deleteLast in new[] { false, true })
        {
            var edit = deleteLast ? plan with { DeletedStages = [11] } : plan;
            var regions = QuestRecovery.StageRegions(raw, layout, list, edit, 5000);
            regions.Add((after.StartOffset, after.EndOffset, _ => [8, 0, 0, 0]));
            byte[] candidate = RecordLists.RewriteRegions(raw, n => new byte[n], regions);
            var updated = ParcLayout.Parse(candidate);
            ParcReader.Validate(candidate, updated);
            var result = SaveRecords.Read(candidate, updated, "QuestSaveData").Fields;
            var rows = result.Named("_stageStateData").ListElements;
            CollectionAssert.AreEqual(deleteLast ? new ulong[] { 10, 100 } : [10, 11, 100],
                rows.Select(r => r.ChildFields.Named("_key").Scalar(candidate, "StageKey", 4)).ToArray());
            Assert.IsFalse(rows[0].ChildFields.Named("_completedTime").Present);
            Assert.AreEqual(5000UL, rows[^1].ChildFields.Named("_branchedTime").Scalar(candidate, "uint64", 8));
            Assert.AreEqual(8UL, result.Named("_after").Scalar(candidate, "uint32", 4));
            if (!deleteLast)
            {
                Assert.IsLessThan(list.ListElements[1].StartOffset, rows[1].StartOffset);
                var extra = rows[1].ChildFields.Named("_indexed").ListElements.Single();
                Assert.AreEqual(8UL, BinaryPrimitives.ReadUInt64LittleEndian(candidate.AsSpan(extra.ChildPayloadOffset - 12)));
                Assert.AreEqual(42UL, extra.ChildFields.Named("_value").Scalar(candidate, "uint32", 4));
            }
        }
        CollectionAssert.AreEqual(original, raw);
    }
}
