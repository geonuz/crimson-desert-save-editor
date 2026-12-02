using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class MapTests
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
        Assert.IsTrue(bells.SceneNames.Values.All(n => ClientMetadata.Languages.Keys.All(l => n.GetValueOrDefault(l) is { Length: > 0 })));
    }
}
