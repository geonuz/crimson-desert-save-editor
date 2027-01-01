using System.IO;
using CDSE.Core.Saves;

namespace CDSE.Tests;

// The lobby beside a slot's save counts the item numbers handed out. Saving keeps both files or changes neither.
[TestClass]
public sealed class LobbyTests
{
    private static byte[] Lobby(ulong counter, ulong marker = 0)
    {
        var lobby = new BlobWriter(0, ("LobbySaveData", [("_generateNo", "int64", 0, 8), ("_marker", "int64", 0, 8)]));
        lobby.Block([3], () => lobby.U64(counter).U64(marker));
        return SaveContainer.Encode(SyntheticSave.Header(), lobby.Finish());
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SavingRequiresAReadableDestinationLobby()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Stone, 120)), lobby = temp.Named("lobby.save");
        File.WriteAllBytes(lobby, Lobby(6000));
        var doc = SaveDocument.Open(save);
        doc.SetQuantity(doc.Items.Single(), 7);
        var original = File.ReadAllBytes(save);
        string edited = doc.BlobSha256;
        void Unchanged(byte[] expected)
        {
            CollectionAssert.AreEqual(original, File.ReadAllBytes(save));
            CollectionAssert.AreEqual(expected, File.ReadAllBytes(lobby));
            Assert.AreEqual((save, edited, true, 1, 0, 1), (doc.SourcePath, doc.BlobSha256, doc.IsDirty, doc.Position, doc.SavedPosition, doc.History.Count));
            Assert.AreEqual(2, Directory.GetFiles(temp.Root).Length);
        }

        byte[] newer = Lobby(7000);
        File.WriteAllBytes(lobby, newer);
        foreach (var share in new[] { FileShare.Delete, FileShare.None })
            foreach (bool backup in new[] { false, true })
            {
                // Delete sharing permits replacement even though the newer counter cannot be read.
                using (new FileStream(lobby, FileMode.Open, FileAccess.Read, share))
                    Assert.Throws<IOException>(() => doc.SaveTo(save, backup));
                Unchanged(newer);
            }
        byte[] damaged = [1, 2, 3];
        File.WriteAllBytes(lobby, damaged);
        Assert.ThrowsExactly<InvalidDataException>(() => doc.SaveTo(save, backup: false));
        Unchanged(damaged);

        File.WriteAllBytes(lobby, newer);
        doc.SaveTo(save);
        Assert.AreEqual(7000UL, SaveDocument.Open(save).GeneratedNumber());
        CollectionAssert.AreEqual(newer, File.ReadAllBytes(lobby));
        Assert.IsNull(doc.LobbyBackup);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void LobbyCreationAndReplacementRefuseDestinationChanges()
    {
        using var temp = new TempFolder();
        string lobby = temp.Named("lobby.save"), prepared = temp.Named("prepared");
        File.WriteAllBytes(prepared, Lobby(6000));
        File.WriteAllBytes(lobby, Lobby(6500));
        var expected = SaveBackups.Hash(lobby);
        byte[] newer = Lobby(7000);
        File.WriteAllBytes(lobby, newer);
        Assert.Throws<IOException>(() => SaveBackups.ReplacePrepared(prepared, lobby, expected, false));
        Assert.Throws<IOException>(() => SaveBackups.ReplacePrepared(prepared, lobby, null, false));
        CollectionAssert.AreEqual(newer, File.ReadAllBytes(lobby));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ConflictingDestinationCannotCreateALobby()
    {
        using var from = new TempFolder();
        using var to = new TempFolder();
        string source = SyntheticSave.Write(from, "save.save"), target = SyntheticSave.Write(to, "save.save");
        File.WriteAllBytes(from.Named("lobby.save"), Lobby(6000));
        var doc = SaveDocument.Open(source);
        var original = File.ReadAllBytes(target);
        Assert.Throws<IOException>(() => doc.SaveTo(target, backup: false, expectedDestinationHash: new byte[32]));
        Assert.IsFalse(File.Exists(to.Named("lobby.save")));
        Assert.Throws<IOException>(() => doc.SaveTo(target));
        CollectionAssert.AreEqual(original, File.ReadAllBytes(target));
        Assert.AreEqual(source, doc.SourcePath);
        Assert.IsFalse(File.Exists(to.Named("lobby.save")));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void LockedDestinationCannotReceiveAnotherSlotsLobby()
    {
        using var from = new TempFolder();
        using var to = new TempFolder();
        string source = SyntheticSave.Write(from, "save.save"), target = SyntheticSave.Write(to, "save.save");
        string lobby = to.Named("lobby.save");
        File.WriteAllBytes(from.Named("lobby.save"), Lobby(6000, 11));
        byte[] original = Lobby(7000, 22);
        File.WriteAllBytes(lobby, original);
        var doc = SaveDocument.Open(source);
        byte[] expected = SaveBackups.Hash(target);
        using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Assert.Throws<IOException>(() => doc.SaveTo(target, false, expected));
            Assert.AreEqual(32, error.HResult & 0xffff, error.ToString());
        }
        CollectionAssert.AreEqual(original, File.ReadAllBytes(lobby));
        CollectionAssert.AreEqual(expected, SaveBackups.Hash(target));
        Assert.AreEqual(source, doc.SourcePath);
        doc.SaveTo(target, expectedDestinationHash: expected);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(doc.LobbyBackup!.Value.Backup));
        CollectionAssert.AreEqual(SaveContainer.Decode(Lobby(7000, 11)).Blob, SaveContainer.Check(lobby).Blob);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SavingPreservesLobbyTrailerEvenWhenTheCounterMustAdvance()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Stone, 30)), lobby = temp.Named("lobby.save");
        File.WriteAllBytes(lobby, Lobby(100));
        var doc = SaveDocument.Open(save);
        byte[] disk = [.. Lobby(100), 10, 20, 30];
        File.WriteAllBytes(lobby, disk);
        doc.SaveTo(save);
        CollectionAssert.AreEqual(disk, File.ReadAllBytes(doc.LobbyBackup!.Value.Backup));
        CollectionAssert.AreEqual(disk[^3..], File.ReadAllBytes(lobby)[^3..]);
        CollectionAssert.AreEqual(SaveContainer.Decode(Lobby(SyntheticSave.FirstNumber)).Blob, SaveContainer.Check(lobby).Blob);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ExternalChangesPreserveBothFilesAndPendingEdits()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Stone, 30)), lobby = temp.Named("lobby.save");
        File.WriteAllBytes(lobby, Lobby(6000, 11));
        var doc = SaveDocument.Open(save);
        doc.SetQuantity(doc.Items.Single(), 20);
        string edited = doc.BlobSha256;
        doc.SetQuantity(doc.Items.Single(), 10);
        doc.Undo();
        byte[] original = File.ReadAllBytes(save), newer = Lobby(6000, 22);
        File.WriteAllBytes(lobby, newer);
        byte[] external = SyntheticSave.Encoded((SyntheticSave.Stone, 40));
        File.WriteAllBytes(save, external);
        StringAssert.Contains(Assert.Throws<IOException>(() => doc.SaveTo(save)).Message, "destination");
        CollectionAssert.AreEqual(external, File.ReadAllBytes(save));
        CollectionAssert.AreEqual(newer, File.ReadAllBytes(lobby));

        File.WriteAllBytes(save, original);
        StringAssert.Contains(Assert.Throws<IOException>(() => doc.SaveTo(save)).Message, "lobby");
        CollectionAssert.AreEqual(newer, File.ReadAllBytes(lobby));
        File.Move(lobby, temp.Named("removed"));
        Assert.Throws<IOException>(() => doc.SaveTo(save));
        Assert.IsFalse(File.Exists(lobby));
        Assert.IsNull(doc.LobbyBackup);
        Assert.AreEqual(2, Directory.GetFileSystemEntries(temp.Root).Length);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(save));
        Assert.AreEqual((save, edited, true, 1, 0, true, true),
            (doc.SourcePath, doc.BlobSha256, doc.IsDirty, doc.Position, doc.SavedPosition, doc.CanUndo, doc.CanRedo));

        byte[] reencoded = [.. Lobby(6000, 11), 10, 20, 30];
        File.WriteAllBytes(lobby, reencoded);
        doc.SaveTo(save);
        CollectionAssert.AreEqual(reencoded, File.ReadAllBytes(lobby));
        Assert.IsNull(doc.LobbyBackup);
        Assert.AreEqual(edited, SaveDocument.Open(save).BlobSha256);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RetryAfterLobbyAdvanceAndLockedSaveReplacement()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Stone, 30)), lobby = temp.Named("lobby.save");
        byte[] original = File.ReadAllBytes(save), before = Lobby(100);
        File.WriteAllBytes(lobby, before);
        var doc = SaveDocument.Open(save);
        doc.SetQuantity(doc.Items.Single(), 20);
        string edited = doc.BlobSha256;
        // Allow the checks and both backups, but deny replacement of the main file.
        using (File.Open(save, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Assert.Throws<IOException>(() => doc.SaveTo(save));
            Assert.AreEqual(32, error.HResult & 0xffff, error.ToString());
        }
        CollectionAssert.AreEqual(original, File.ReadAllBytes(save));
        CollectionAssert.AreEqual(original, File.ReadAllBytes(SaveBackups.List(save).Single()));
        CollectionAssert.AreEqual(before, File.ReadAllBytes(doc.LobbyBackup!.Value.Backup));
        byte[] advanced = File.ReadAllBytes(lobby);
        CollectionAssert.AreEqual(SaveContainer.Decode(Lobby(SyntheticSave.FirstNumber)).Blob, SaveContainer.Decode(advanced).Blob);
        Assert.AreEqual((edited, true, 0, 1), (doc.BlobSha256, doc.IsDirty, doc.SavedPosition, doc.Position));
        doc.SaveTo(save, backup: false);
        Assert.IsNull(doc.LobbyBackup);
        Assert.IsFalse(doc.IsDirty);
        Assert.AreEqual(doc.Position, doc.SavedPosition);
        Assert.AreEqual(edited, SaveDocument.Open(save).BlobSha256);
        Assert.IsEmpty(Directory.GetFiles(temp.Root, ".prepared-*"));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void NewNumbersNeverIssueTheReservedMaximumOrWrapToZero()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save", (SyntheticSave.Sword, 1)), lobby = temp.Named("lobby.save");
        File.WriteAllBytes(lobby, Lobby(ulong.MaxValue - 2));
        var doc = SaveDocument.Open(save);
        CollectionAssert.AreEqual(new[] { ulong.MaxValue - 1 }, doc.NewNumbers(1));
        string original = doc.BlobSha256;
        Assert.ThrowsExactly<InvalidOperationException>(() => doc.SetQuantity(doc.Items.Single(), 3));
        Assert.AreEqual((original, false, 0, 0), (doc.BlobSha256, doc.IsDirty, doc.History.Count, doc.Position));

        foreach (ulong counter in new[] { ulong.MaxValue - 1, ulong.MaxValue })
        {
            File.WriteAllBytes(lobby, Lobby(counter));
            doc = SaveDocument.Open(save);
            Assert.IsEmpty(doc.NewNumbers(0));
            Assert.ThrowsExactly<InvalidOperationException>(() => doc.NewNumbers(1));
            Assert.ThrowsExactly<InvalidOperationException>(() => doc.NewNumbers(2));
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void EmptyInventoriesAndUnreadableLobbiesOpen()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "save.save"), lobby = temp.Named("lobby.save");
        // No item holds a number, so the lobby's counter is the last one handed out.
        File.WriteAllBytes(lobby, Lobby(1234));
        var doc = SaveDocument.Open(save);
        Assert.AreEqual(1234UL, doc.GeneratedNumber());
        CollectionAssert.AreEqual(new[] { 1235UL, 1236UL }, doc.NewNumbers(2));
        // A lobby the game holds open, or a damaged one, leaves the save without one.
        using (new FileStream(lobby, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.IsNull(SaveDocument.Open(save).GeneratedNumber());
        File.WriteAllBytes(lobby, [1, 2, 3]);
        Assert.IsNull(SaveDocument.Open(save).GeneratedNumber());
        // Without a lobby an empty inventory has no number to count down from.
        File.Delete(lobby);
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => SaveDocument.Open(save).NewNumbers(1)).Message, "free number");
    }
}
