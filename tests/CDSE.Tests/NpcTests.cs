using System.IO;
using CDSE.App;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class NpcTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void EveryCompanionKindIsOfferedAgainButTheOnesTheGameHasOneOf()
    {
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
    public void GuestWorkerChoicesStopAtTheGameLimitUnlessAllowed()
    {
        uint[] guests = CompanionTypes.Shared.Characters.Keys.Where(SaveDocument.IsGuestWorker).Order().ToArray();
        Assert.IsTrue(guests.Length > SaveDocument.GuestWorkerLimit, "There are more festival recruits than a camp hires.");
        Companion[] Roster(int count) => [.. guests.Take(count).Select((k, i) => new Companion((ulong)i + 1, k, null)),
            new Companion(1000, SaveDocument.RobotWorker, null), new Companion(1001, SaveDocument.RobotWorker, null)];
        var full = Roster(SaveDocument.GuestWorkerLimit);
        Assert.AreEqual(SaveDocument.GuestWorkerLimit, SaveDocument.GuestWorkerCount(full), "Grey-0 does not count.");
        CollectionAssert.AreEqual(new[] { SaveDocument.RobotWorker }, SaveDocument.WorkerChoices(full));
        var over = SaveDocument.WorkerChoices(full, allowOverLimit: true);
        CollectionAssert.Contains(over, guests[SaveDocument.GuestWorkerLimit]);
        CollectionAssert.DoesNotContain(over, guests[0], "A recruit is still hired once.");
        Assert.AreEqual(guests.Length - SaveDocument.GuestWorkerLimit + 1, over.Length);
        Assert.AreEqual(guests.Length - (SaveDocument.GuestWorkerLimit - 1) + 1, SaveDocument.WorkerChoices(Roster(SaveDocument.GuestWorkerLimit - 1)).Length);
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
        HashSet<ulong> none = [], one = [1];
        Assert.IsNull(SaveDocument.RemoveBlock(worker, (none, none)));
        Assert.AreEqual("workplace", SaveDocument.RemoveBlock(worker, (one, none)));
        // A camp spawn record names a worker without a workplace; removal refuses it the same way as a workplace operator.
        Assert.AreEqual("spawn", SaveDocument.RemoveBlock(worker, (none, one)));
    }

    // The worker's own record names the workplace here and nothing else does, so the save must refuse it by itself, not only the page.
    [TestMethod]
    [TestCategory("Unit")]
    public void RemovingAWorkerAssignedToAWorkplaceIsRefusedBySaveDocument()
    {
        using var temp = new TempFolder();
        string path = temp.Named("workers.save");
        File.WriteAllBytes(path, SaveContainer.Encode(SyntheticSave.Header(), SyntheticSave.Workers(SaveDocument.RobotWorker)));
        var document = SaveDocument.Open(path);
        var (free, assigned) = (document.ReadCompanions()[0], document.ReadCompanions()[1]);
        string before = document.BlobSha256;
        Assert.ThrowsExactly<InvalidOperationException>(() => document.RemoveWorker(assigned));
        Assert.AreEqual(before, document.BlobSha256);
        CollectionAssert.AreEqual(new[] { assigned }, document.RemoveWorker(free));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TrustChoicesOfferTheGamesStepsAndRaiseOnlyWhenAsked()
    {
        CollectionAssert.AreEqual(new[] { 37, 40, 45 }, FriendshipPage.Choices(37, raiseOnly: true).Take(3).ToArray());
        CollectionAssert.Contains(FriendshipPage.Choices(37), 35);
    }
}
