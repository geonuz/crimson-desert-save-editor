using CDSE.Core.Saves;
using CDSE.Tools;
using System.IO;

namespace CDSE.Tests;

[TestClass]
public sealed class ChallengeTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void CompletionKeepsSharedCheckpointsInOrderAndRejectsCycles()
    {
        var missions = new Dictionary<string, string[]> { ["1"] = ["2", "3"], ["2"] = ["4"], ["3"] = ["4"], ["4"] = [] };
        var tree = ChallengeCompletionBuilder.Traverse(missions, "1");
        CollectionAssert.AreEqual(new[] { "1", "2", "4", "3", "4" }, tree.Keys);
        CollectionAssert.AreEqual(new[] { 2, 1, 0, 1, 0 }, tree.Arity);
        foreach (var child in new[] { "4", "1", "missing" })
        {
            missions["4"] = [child];
            Assert.ThrowsExactly<InvalidDataException>(() => ChallengeCompletionBuilder.Traverse(missions, "1"));
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ShippedCompletionCoversEveryOfferedChallenge()
    {
        var catalog = ChallengeCatalog.Shared; var completion = ChallengeCatalog.Completion;
        CollectionAssert.AreEquivalent(catalog.SourceSha256.ToArray(), completion.ClientSources.ToArray());
        Assert.IsTrue(completion.Missions.Keys.All(catalog.Missions.ContainsKey));
        var roots = catalog.Groups.SelectMany(g => g.Quests).SelectMany(q => catalog.Quests[q].Missions!).ToHashSet();
        CollectionAssert.AreEquivalent(roots.ToArray(), completion.Roots);
        Assert.IsTrue(completion.Roots.All(r => catalog.Descendants(r).All(completion.Missions.ContainsKey)));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void CompletedTagsFollowDefinitionsAndLeaveNewPatchTagsToTheGame()
    {
        const uint start = 0x872571C6, complete = 0x599D2AA7, patchDay1 = 0xF4A09B0C, patch2_04_06 = 0x62316B37;
        CollectionAssert.AreEqual(new[] { start, patchDay1, complete }, ChallengeCatalog.CompletedTags(1000217));
        CollectionAssert.AreEqual(new[] { start, complete }, ChallengeCatalog.CompletedTags(uint.MaxValue));
        // Only the 1.x game wrote the empty string's tag.
        Assert.IsFalse(ChallengeCatalog.Completion.Missions.Keys.Any(k => ChallengeCatalog.CompletedTags(k).Contains(0xEAC5E173)));
        // The definition names the new patch tag, but saves hold it only after the complete tag: the game adds such tags to completed rows on load.
        CollectionAssert.Contains(ChallengeCatalog.Shared.Missions[1004960].Tags, patch2_04_06);
        CollectionAssert.DoesNotContain(ChallengeCatalog.CompletedTags(1004960), patch2_04_06);
    }
}
