using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Tests.SyntheticSave;

namespace CDSE.Tests;

// The document, its edit history and the item edits, on the synthetic save. These pin what the editor does today.
[TestClass]
public sealed class SaveDocumentTests
{
    private static InventoryItem Row(SaveDocument document, uint key) => document.Items.Single(i => i.Key == key);
    private static SaveDocument Open(TempFolder temp, byte[] blob)
    {
        string path = temp.Named(Guid.NewGuid().ToString("N") + ".save");
        File.WriteAllBytes(path, SaveContainer.Encode(Header(), blob));
        return SaveDocument.Open(path);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void OpeningReadsTheItemsAndStartsAnEmptyHistory()
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120), (Sword, 1));
        Assert.AreEqual(2, document.Items.Count);
        var stone = Row(document, Stone);
        Assert.AreEqual((ItemSource.Inventory, InventoryBag, 120UL, FirstNumber, (ushort)0), (stone.Source, stone.Bag, stone.Quantity, stone.Number, stone.Slot));
        Assert.AreEqual((FirstNumber + 1, (ushort)1), (Row(document, Sword).Number, Row(document, Sword).Slot));
        Assert.AreEqual(0, document.DamagedRows);
        Assert.IsFalse(document.IsDirty || document.CanUndo || document.CanRedo || document.HistoryTrimmed);
        Assert.AreEqual((0, 0, 0), (document.History.Count, document.Position, document.SavedPosition));
        Assert.AreEqual(1, Open(temp, Blob([(Stone, 1)], damagedMissions: true)).DamagedRows, "A damaged save opens and says so.");

        byte[] file = Encoded((Stone, 1));
        file[0x2a] ^= 0xFF;
        File.WriteAllBytes(temp.Named("tampered.save"), file);
        Assert.AreEqual(SaveContainer.BadSignature, Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.Open(temp.Named("tampered.save"))).Message);
        File.WriteAllBytes(temp.Named("short.save"), new byte[100]);
        Assert.ThrowsExactly<InvalidDataException>(() => SaveDocument.Open(temp.Named("short.save")));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void UndoRedoAndMoveToWalkTheHistoryByteForByte()
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120), (Sword, 1));
        string opened = document.BlobSha256;
        var before = Row(document, Stone);
        document.SetQuantity(before, 30);
        string first = document.BlobSha256;
        Assert.ThrowsExactly<InvalidOperationException>(() => document.SetQuantity(before, 40), "An item from before an edit is stale.");
        document.SetQuantity(Row(document, Stone), 45);
        Assert.AreEqual((2, 2), (document.History.Count, document.Position));
        Assert.IsTrue(document.IsDirty && document.CanUndo && !document.CanRedo);
        Assert.IsNotNull(document.History[0].Patches, "A same-size edit keeps only the bytes that differ.");
        CollectionAssert.AreEqual(new[] { "InventorySaveData" }, document.History[0].Changed);

        CollectionAssert.AreEqual(new[] { "InventorySaveData" }, document.Undo());
        Assert.AreEqual((30UL, first, 1), (Row(document, Stone).Quantity, document.BlobSha256, document.Position));
        Assert.IsTrue(document.CanRedo);
        document.Redo();
        Assert.AreEqual(45UL, Row(document, Stone).Quantity);
        document.MoveTo(0);
        Assert.AreEqual((120UL, opened), (Row(document, Stone).Quantity, document.BlobSha256));
        Assert.IsFalse(document.IsDirty || document.CanUndo);
        Assert.AreEqual(0, document.Undo().Length, "Nothing to undo.");
        document.MoveTo(2);
        Assert.AreEqual(45UL, Row(document, Stone).Quantity);
        Assert.AreEqual(0, document.MoveTo(2).Length, "Moving to where it is changes nothing.");
        Assert.AreEqual(0, document.Redo().Length, "Nothing to redo.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => document.MoveTo(3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => document.MoveTo(-1));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HistoryLimitDropsTheOldestEditsAndTheSavedPosition()
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120));
        document.HistoryLimit = 1;
        foreach (ulong quantity in new ulong[] { 10, 20, 30 }) document.SetQuantity(Row(document, Stone), quantity);
        Assert.AreEqual((1, 1, -1), (document.History.Count, document.Position, document.SavedPosition));
        Assert.IsTrue(document.HistoryTrimmed, "The opened file is no longer in the history.");
        document.Undo();
        Assert.AreEqual(20UL, Row(document, Stone).Quantity);
        Assert.IsFalse(document.CanUndo);
        Assert.IsTrue(document.IsDirty, "The oldest state left is not the opened file.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SavedPositionFollowsSavesAndIsLostWhenANewEditReplacesIt()
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120));
        document.SetQuantity(Row(document, Stone), 10);
        document.SetQuantity(Row(document, Stone), 20);
        string copy = temp.Named("copy.save");
        document.SaveCopy(copy);
        string saved = document.BlobSha256;
        Assert.AreEqual(2, document.SavedPosition);
        Assert.IsFalse(document.IsDirty);
        Assert.AreEqual(20UL, Row(SaveDocument.Open(copy), Stone).Quantity);
        Assert.ThrowsExactly<IOException>(() => document.SaveCopy(copy), "A copy never replaces a file.");

        document.Undo();
        Assert.AreEqual((1, 2), (document.Position, document.SavedPosition));
        Assert.IsTrue(document.IsDirty);
        document.Redo();
        Assert.IsFalse(document.IsDirty, "Back at the saved state.");
        document.Undo();
        document.SetQuantity(Row(document, Stone), 15);
        Assert.AreEqual((-1, 2), (document.SavedPosition, document.History.Count));
        Assert.IsFalse(document.CanRedo, "A new edit drops the undone ones.");
        Assert.IsTrue(document.IsDirty);
        document.SetQuantity(Row(document, Stone), 20);
        Assert.AreEqual((saved, -1, false), (document.BlobSha256, document.SavedPosition, document.IsDirty));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ConsecutiveStructuralEditsShareAndCountTheMiddleSnapshotOnce()
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120));
        document.AddItems([Sword], 1);
        string middle = document.BlobSha256;
        document.AddItems([Sword], 1);
        var first = document.History[0];
        var second = document.History[1];
        Assert.IsNotNull(first.Before);
        Assert.IsNotNull(first.After);
        Assert.IsNotNull(second.After);
        Assert.AreSame(first.After, second.Before);
        Assert.AreEqual(first.Before.Packed.LongLength + first.After.Packed.Length + second.After.Packed.Length,
            document.HistorySize());

        document.Undo();
        Assert.AreEqual(middle, document.BlobSha256);
        document.Undo();
        document.Redo();
        Assert.AreEqual(middle, document.BlobSha256);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void FailedMoveToDoesNotCommitAnIntermediateQuantityUndo()
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120));
        string opened = document.BlobSha256;
        document.AddItems([Sword], 1);
        document.SetQuantity(Row(document, Stone), 10);
        string edited = document.BlobSha256;
        Assert.IsNotNull(document.History[1].Patches);
        var before = document.History[0].Before;
        Assert.IsNotNull(before);

        // Break only the zlib header reached after undoing the quantity patch.
        byte header = before.Packed[0];
        before.Packed[0] = 0;
        Assert.ThrowsExactly<InvalidDataException>(() => document.MoveTo(0));
        Assert.AreEqual((edited, 10UL, true), (document.BlobSha256, Row(document, Stone).Quantity, document.IsDirty));
        Assert.AreEqual((2, 2, 0, true, false),
            (document.History.Count, document.Position, document.SavedPosition, document.CanUndo, document.CanRedo));

        before.Packed[0] = header;
        document.MoveTo(0);
        Assert.AreEqual((opened, false), (document.BlobSha256, document.IsDirty));
        document.MoveTo(2);
        Assert.AreEqual(edited, document.BlobSha256);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SaveToReplacesTheFileWithTheEditedSave()
    {
        using var temp = new TempFolder();
        string path = SyntheticSave.Write(temp, (Stone, 120));
        var document = SaveDocument.Open(path);
        document.SetQuantity(Row(document, Stone), 7);
        document.SaveTo(path, backup: false);
        Assert.AreEqual((1, Path.GetFullPath(path)), (document.SavedPosition, document.SourcePath));
        Assert.IsFalse(document.IsDirty);
        var reopened = SaveDocument.Open(path);
        Assert.AreEqual((7UL, document.BlobSha256), (Row(reopened, Stone).Quantity, reopened.BlobSha256));
        Assert.AreEqual(1, Directory.GetFiles(temp.Root).Length, "No prepared file is left beside the save.");
        byte[] hash = SaveBackups.Hash(path);
        File.Delete(path);
        CollectionAssert.AreEqual(hash, document.SourceFileHash(), "Provenance follows the parsed container if its path disappears.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TransactRefusesSchemaChangesNewDamageAndUnrelatedChanges()
    {
        using var temp = new TempFolder();
        (uint, ulong)[] rows = [(Stone, 120), (Sword, 1)];
        var document = Open(temp, Blob(rows));
        string opened = document.BlobSha256;
        void Refused(byte[] candidate, string[] changed, string message, bool verify = false)
        {
            Action<ParcLayout, IReadOnlyList<InventoryItem>>? check = verify ? (_, _) => throw new InvalidDataException("Own check.") : null;
            Assert.AreEqual(message, Assert.ThrowsExactly<InvalidDataException>(() => document.Transact(candidate, changed, check)).Message);
            Assert.AreEqual((opened, 0), (document.BlobSha256, document.History.Count), message);
        }
        byte[] renamed = Blob(rows);
        renamed[renamed.AsSpan().IndexOf("MissionSaveData"u8) + 14] = (byte)'b';
        Refused(renamed, ["MissionSaveData"], "Edit changed the save schema.");
        Refused(Blob(rows, damagedMissions: true), ["MissionSaveData"], "The edit would damage mission rows.");
        Refused(Blob([.. rows, (Stone, 5)]), ["MissionSaveData"], "Edit changed an unrelated block layout.");
        Refused(Blob([(Stone, 121), (Sword, 1)]), ["StoreSaveData"], "Edit changed an unrelated item.");
        Refused(Blob([(Stone, 121), (Sword, 1)]), ["InventorySaveData"], "Own check.", verify: true);

        document.Transact(Blob([(Stone, 121), (Sword, 1)]), ["InventorySaveData"]);
        Assert.AreEqual((121UL, 1), (Row(document, Stone).Quantity, document.History.Count));
        document.Transact(Blob([(Stone, 121), (Sword, 1)]), ["InventorySaveData"]);
        Assert.AreEqual(1, document.History.Count, "An edit that changes no byte is not recorded.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void QuantityEffectsSlotsAndBagSpaceFollowTheStackLimit()
    {
        Assert.AreEqual((50, 1), ((int)ItemRules.Stack(Stone), (int)ItemRules.Stack(Sword)));
        Assert.AreEqual((3UL, 1UL, 4UL), (SaveDocument.SlotsFor(Stone, 120), SaveDocument.SlotsFor(Stone, 50), SaveDocument.SlotsFor(Sword, 4)));
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120), (Sword, 1));
        InventoryItem stone = Row(document, Stone), sword = Row(document, Sword);
        Assert.AreEqual(QuantityEffect.Refused, SaveDocument.EffectOf(stone, 0));
        Assert.AreEqual(QuantityEffect.Refused, SaveDocument.EffectOf(stone, SaveDocument.MaxQuantity + 1));
        Assert.AreEqual(QuantityEffect.Set, SaveDocument.EffectOf(stone, SaveDocument.MaxQuantity));
        Assert.AreEqual(QuantityEffect.Set, SaveDocument.EffectOf(sword, 1));
        Assert.AreEqual(QuantityEffect.Split, SaveDocument.EffectOf(sword, 3), "An item that never stacks becomes separate items.");
        Assert.AreEqual((3m, 1m), (SaveDocument.RowSlots(stone), SaveDocument.RowSlots(sword)));
        Assert.AreEqual((4m, 50), document.BagSpace(), "The inventory starts with 50 slots.");
        Assert.AreEqual((1m, 2m), (document.SlotsToAdd([Stone], 40), document.SlotsToAdd([Sword], 2)));
        Assert.AreEqual((4m, 60), Open(temp, Blob([(Stone, 120), (Sword, 1)], expand: 10)).BagSpace(), "Grown slots count.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SetQuantityWritesStacksInPlaceAndSplitsItemsThatNeverStack()
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120), (Sword, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => document.SetQuantity(Row(document, Stone), 0));
        document.SetQuantity(Row(document, Stone), 75);
        Assert.AreEqual(75UL, Row(document, Stone).Quantity);
        document.SetQuantity(Row(document, Sword), 3);
        var swords = document.Items.Where(i => i.Key == Sword).ToArray();
        Assert.AreEqual(3, swords.Length);
        Assert.IsTrue(swords.All(s => s.Quantity == 1 && s.Bag == InventoryBag));
        Assert.AreEqual(3, swords.Select(s => s.Number).Distinct().Count());
        Assert.AreEqual(4, document.Items.Select(i => i.Slot).Distinct().Count(), "Each copy takes a free slot.");
        Assert.IsTrue(swords.Count(s => s.Number == FirstNumber + 1) == 1, "The chosen item keeps its number.");
        document.Undo();
        Assert.AreEqual(1, document.Items.Count(i => i.Key == Sword));

        Assert.AreEqual("The bag does not have enough empty slots.",
            Assert.ThrowsExactly<InvalidOperationException>(() => document.SetQuantity(Row(document, Sword), 60)).Message);
        document.SetQuantity(Row(document, Sword), 60, allowOverLimit: true);
        Assert.AreEqual(60, document.Items.Count(i => i.Key == Sword));
        Assert.AreEqual((62m, 50), document.BagSpace(), "75 stones take 2 slots, each sword 1.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void AddItemsStacksOnTheHeldRowAndAddsRowsForTheRest()
    {
        using var temp = new TempFolder();
        Assert.IsTrue(ItemRules.CanAdd(Stone) && ItemRules.CanAdd(Sword));
        var document = SyntheticSave.Open(temp, (Stone, 120), (Sword, 1));
        document.AddItems([Stone, Stone], 30);
        Assert.AreEqual((150UL, 1), (Row(document, Stone).Quantity, document.Items.Count(i => i.Key == Stone)));
        string stacked = document.BlobSha256;
        document.AddItems([Sword], 2);
        Assert.IsNull(document.History[1].Patches, "Inserting rows moves records and requires snapshots.");
        Assert.AreEqual(3, document.Items.Count(i => i.Key == Sword));
        string added = document.BlobSha256;
        document.Undo();
        Assert.AreEqual((stacked, 2), (document.BlobSha256, document.Items.Count));
        document.Redo();
        Assert.AreEqual(added, document.BlobSha256);
        document.AddItems([], 5);
        Assert.AreEqual(2, document.History.Count, "Adding nothing is no edit.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => document.AddItems([Stone], 0));
        Assert.ThrowsExactly<InvalidOperationException>(() => document.AddItems([uint.MaxValue], 1));
        Assert.ThrowsExactly<InvalidOperationException>(() => document.AddItems([Sword], 100));
        Assert.AreEqual(2, document.History.Count, "A refused addition changes nothing.");

        document.MoveTo(0);
        Assert.IsFalse(document.IsDirty);
        var fresh = SyntheticSave.Open(temp, (Sword, 1));
        fresh.AddItems([Stone], 70);
        Assert.AreEqual(70UL, Row(fresh, Stone).Quantity, "A stacking item takes one row, whatever the number.");
    }
}
