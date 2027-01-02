using System.IO;
using System.Security.Cryptography;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class BackupTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void RetentionIsPerSaveAndPreservesPristineAndUnrecognizedNames()
    {
        using var temp = new TempFolder();
        string root = temp.Root;
        string source = Path.Combine(root, "slot.save");
        File.WriteAllText(source, "backup content");
        string directory = SaveBackups.DirectoryFor(source);
        Directory.CreateDirectory(directory);
        foreach (string name in new[] { "slot.save.PRISTINE.bak", "slot.save.manual.bak", "slot.save.20000101_000000.bak", "other.save.20000101_000000.bak" })
            File.WriteAllText(Path.Combine(directory, name), "keep");
        for (int i = 0; i < 12; i++) SaveBackups.Create(source);
        Assert.AreEqual(12, SaveBackups.List(source).Length);
        Assert.AreEqual(13, Directory.GetFiles(directory).Length);
        string backup = SaveBackups.Create(source)!;
        SaveBackups.Mirror(source, backup, Path.Combine(root, "app"));
        string mirror = Path.Combine(SaveBackups.MirrorDirectory(source, Path.Combine(root, "app")), Path.GetFileName(backup));
        CollectionAssert.AreEqual(File.ReadAllBytes(source), File.ReadAllBytes(mirror));
        Assert.Throws<IOException>(() => SaveBackups.Mirror(source, backup, Path.Combine(root, "app")));
        CollectionAssert.AreEqual(File.ReadAllBytes(source), File.ReadAllBytes(mirror));
        Assert.IsNull(SaveBackups.Create(Path.Combine(root, "missing.save")));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SlotBackupsSitBesideTheSlotFoldersUnderReadableNames()
    {
        using var temp = new TempFolder();
        string slot = Directory.CreateDirectory(Path.Combine(temp.Root, "12345", "slot101")).FullName, app = Path.Combine(temp.Root, "app");
        string source = Path.Combine(slot, "save.save"), lobby = Path.Combine(slot, "lobby.save");
        File.WriteAllText(source, "save"); File.WriteAllText(lobby, "lobby");
        string shared = Path.Combine(temp.Root, "12345", "backups", "slot101");
        Assert.AreEqual(shared, SaveBackups.DirectoryFor(source));
        Assert.AreEqual(shared, SaveBackups.DirectoryFor(lobby));
        Assert.AreEqual(Path.Combine(app, "backups", "12345", "slot101"), SaveBackups.MirrorDirectory(source, app));
        string loose = Path.Combine(temp.Root, "copies", "save.save");
        Assert.AreEqual(Path.Combine(temp.Root, "copies", "backups"), SaveBackups.DirectoryFor(loose));
        StringAssert.StartsWith(Path.GetFileName(SaveBackups.MirrorDirectory(loose, app)), "copies_");

        // Backups from the old places move over: the slot folder's own backups and the hash-named app folder.
        string old = Directory.CreateDirectory(Path.Combine(slot, "backups")).FullName;
        File.WriteAllText(Path.Combine(old, "save.save.PRISTINE.bak"), "first");
        File.WriteAllText(Path.Combine(old, "lobby.save.20000101_000000.bak"), "old lobby");
        string hashed = Directory.CreateDirectory(Path.Combine(app, "backups", Convert.ToHexString(SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(source.ToLowerInvariant())))[..12].ToLowerInvariant())).FullName;
        File.WriteAllText(Path.Combine(hashed, "save.save.20000101_000000.bak"), "old copy");
        SaveBackups.Pristine(source, appDirectory: app);
        Assert.IsFalse(Directory.Exists(old));
        Assert.AreEqual("first", File.ReadAllText(SaveBackups.PristinePath(source)));
        Assert.AreEqual(1, SaveBackups.List(lobby).Length);
        Assert.IsFalse(Directory.Exists(hashed));
        Assert.IsTrue(File.Exists(Path.Combine(SaveBackups.MirrorDirectory(source, app), "save.save.20000101_000000.bak")));
        // A folder the game wrote that holds other files stays where it is.
        Directory.CreateDirectory(old); File.WriteAllText(Path.Combine(old, "notes.txt"), "mine");
        SaveBackups.Pristine(source, appDirectory: app);
        Assert.IsTrue(File.Exists(Path.Combine(old, "notes.txt")));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void CustomRetentionPrunesToConfiguredCountAndZeroKeepsAll()
    {
        using var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "slot.save");
        File.WriteAllText(source, "backup content");
        for (int i = 0; i < 6; i++) SaveBackups.Create(source, retention: 3);
        Assert.AreEqual(3, SaveBackups.List(source).Length);
        for (int i = 0; i < 4; i++) SaveBackups.Create(source, retention: 0);
        Assert.AreEqual(7, SaveBackups.List(source).Length);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void PruningLeavesALockedOldBackup()
    {
        using var temp = new TempFolder();
        string save = SyntheticSave.Write(temp, "prune.save");
        string folder = SaveBackups.DirectoryFor(save);
        Directory.CreateDirectory(folder);
        string old = Path.Combine(folder, "prune.save.20000101_000000.bak");
        File.WriteAllBytes(old, [1]);
        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            string? made = SaveBackups.Create(save, retention: 1);
            Assert.IsTrue(File.Exists(made), "The backup is made although an older one cannot be removed yet.");
        }
        Assert.IsTrue(File.Exists(old));
        SaveBackups.Create(save, retention: 1);
        Assert.IsFalse(File.Exists(old), "The next backup removes it.");
    }
}
