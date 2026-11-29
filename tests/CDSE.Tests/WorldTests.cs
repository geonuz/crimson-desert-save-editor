using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.App;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class WorldTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void QuestLinkedPlacesLearnOnlyTheFirstLevel()
    {
        // Quests raise the later levels of spires, sanctums, hideouts and the Abyss, so only places without quests go to their last level.
        string[] full = MapAction.All.Where(a => a.FullLevel).Select(a => a.Names["en"]).ToArray();
        CollectionAssert.AreEqual(new[] { "Regions", "Hidden Spaces", "Caves", "Greymane Shrines" }, full);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void EveryAbyssCressetPairsWithItsChallengeAndEveryBellIsNamed()
    {
        var cressets = MapAction.All.Single(a => a.SceneRoots is not null);
        CollectionAssert.AreEquivalent(cressets.Scenes, cressets.SceneRoots!.Keys.ToArray());
        CollectionAssert.AreEquivalent(cressets.ChallengeRoots, cressets.SceneRoots.Values.ToArray());
        var bells = MapAction.All.Single(a => a.SceneNames is not null);
        CollectionAssert.AreEquivalent(bells.Scenes, bells.SceneNames!.Keys.ToArray());
        Assert.IsTrue(bells.SceneNames.Values.All(n => new[] { "en", "ko", "ja", "ru", "fr", "de", "es", "pt" }.All(l => n.GetValueOrDefault(l) is { Length: > 0 })));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void EveryCompanionKindIsOfferedAgainButTheOnesTheGameHasOneOf()
    {
        // Royler, the phoenix, the Flagship of the East ...
        CollectionAssert.IsSubsetOf(new uint[] { 31377, 31378, 31379, 1001618, 1004624 }, CompanionTypes.Shared.Single.ToArray());
        foreach (string group in new[] { "horse", "pet", "special", "ship" })
        {
            var choices = SaveDocument.CompanionChoices(group, []);
            uint many = choices.First(k => !CompanionTypes.Shared.Single.Contains(k)), one = choices.First(CompanionTypes.Shared.Single.Contains);
            Assert.IsTrue(SaveDocument.CompanionChoices(group, [new Companion(1, many, null)]).Contains(many), $"An owned {group} kind is offered again.");
            Assert.IsFalse(SaveDocument.CompanionChoices(group, [new Companion(1, one, null)]).Contains(one), $"A one-of-a-kind {group} is offered twice.");
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void WorkersKeepTheirWorkSkillsAndOnesInUseCannotBeRemoved()
    {
        // Work skills match the game's mercenary list: Devan has Farming I, Smelting I, Farming II, Refining I, Farming III.
        var devan = CompanionTypes.Shared.Skills[1002975];
        Assert.AreEqual(5, devan.Length); Assert.AreEqual(1004213u, devan[0]);
        Assert.IsTrue(CompanionTypes.Shared.Characters.Where(p => p.Value == 73).All(p => CompanionTypes.Shared.Skills.ContainsKey(p.Key)));
        var worker = new Companion(1, SaveDocument.RobotWorker, null);
        Assert.IsNull(SaveDocument.RemoveBlock(worker, null, new HashSet<ulong>()));
        Assert.AreEqual("workplace", SaveDocument.RemoveBlock(worker, new CompanionDetail(null, null, null, null, null, false, false, 1), new HashSet<ulong>()));
        // A camp spawn record names a worker without a workplace; removal refuses it the same way as a workplace operator.
        Assert.AreEqual("spawn", SaveDocument.RemoveBlock(worker, null, new HashSet<ulong> { 1 }));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void BondsOfferTheGamesStepsAndRaiseOnlyWhenAsked()
    {
        CollectionAssert.AreEqual(new[] { 37, 40, 45 }, NpcPage.Choices(37, raiseOnly: true).Take(3).ToArray());
        CollectionAssert.Contains(NpcPage.Choices(37), 35);
    }
}
