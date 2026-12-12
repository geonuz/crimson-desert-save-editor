using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.Core.Saves;
using System.IO;

namespace CDSE.Tests;

[TestClass]
public sealed class QuestTests
{
    private static QuestCatalog Catalog => QuestCatalog.Shared;

    [TestMethod]
    [TestCategory("Unit")]
    public void CatalogGroupsMainQuestsByChapterAndFactionQuestsByRegion()
    {
        Assert.AreEqual(15, Catalog.Chapters.Length);
        Assert.AreEqual(43, Catalog.Quests.Values.Count(q => q.IsMain));
        Assert.AreEqual(253, Catalog.Quests.Values.Count(q => !q.IsMain));
        uint[] chapters = Catalog.Chapters.SelectMany(c => c.Quests).ToArray();
        CollectionAssert.AreEquivalent(Catalog.Quests.Values.Where(q => q.IsMain).Select(q => q.Key).ToArray(), chapters);
        Assert.IsTrue(Catalog.Chapters.All(c => c.Quests.All(q => Catalog.Quests[q].Chapter == c.Key)));

        var sections = Catalog.Regions.SelectMany(r => r.Sections.Select(s => (Region: r.Key, Section: s))).ToArray();
        uint[] faction = sections.SelectMany(s => s.Section.Quests).ToArray();
        CollectionAssert.AreEquivalent(Catalog.Quests.Values.Where(q => !q.IsMain).Select(q => q.Key).ToArray(), faction);
        Assert.IsTrue(sections.All(s => s.Section.Quests.All(q => Catalog.Quests[q] is var quest &&
            quest.Region == s.Region && quest.Faction == s.Section.Faction && quest.Section == s.Section.Index)));
        // A faction with journal cards lists one section per card, in the game's order.
        var cards = sections.Where(s => s.Section.Kind == "card").GroupBy(s => s.Section.Faction).ToDictionary(g => g.Key, g => g.Select(s => s.Section.Quests.Length).ToArray());
        CollectionAssert.AreEqual(new[] { 14, 7, 1, 5 }, cards[1000000]);
        Assert.AreEqual(27, cards[1000000].Sum());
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

        // Complete also takes a quest the game has not started, and says it starts the quest and skips its start.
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

        // Reset Progress rolls back what has moved on, and restarts a checkpoint nothing follows yet.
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
}
