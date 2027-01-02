using System.IO;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;
using static CDSE.Tests.SyntheticSave;

namespace CDSE.Tests;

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
        document.SaveTo(copy);
        string saved = document.BlobSha256;
        Assert.AreEqual(2, document.SavedPosition);
        Assert.IsFalse(document.IsDirty);
        Assert.AreEqual(20UL, Row(SaveDocument.Open(copy), Stone).Quantity);
        Assert.ThrowsExactly<IOException>(() => document.SaveTo(temp.Named("synthetic.save")), "Another file is not replaced unless its content was checked.");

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
    [DataRow(false)]
    [DataRow(true)]
    public void ADamagedSnapshotStopsAMoveBeforeAnythingChanges(bool redo)
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120));
        var states = new List<string> { document.BlobSha256 };
        document.SetQuantity(Row(document, Stone), 30);
        states.Add(document.BlobSha256);
        document.AddItems([Sword], 1);
        states.Add(document.BlobSha256);
        document.SetQuantity(Row(document, Stone), 10);
        states.Add(document.BlobSha256);
        Assert.IsTrue(document.History[0].Patches is not null && document.History[2].Patches is not null, "The damaged step lies between two quantity steps.");
        var (from, to) = redo ? (0, 3) : (3, 0);
        document.MoveTo(from);
        ulong quantity = Row(document, Stone).Quantity;
        byte[] packed = (redo ? document.History[1].After : document.History[1].Before)!.Packed;

        // The header fails at once, the checksum at the end only after every byte is out.
        foreach (Index at in new Index[] { 0, ^1 })
        {
            packed[at] ^= 0xFF;
            Assert.ThrowsExactly<InvalidDataException>(() => document.MoveTo(to));
            Assert.AreEqual((states[from], quantity, from, 3, 0), (document.BlobSha256, Row(document, Stone).Quantity, document.Position, document.History.Count, document.SavedPosition));
            Assert.AreEqual((!redo, !redo, redo), (document.IsDirty, document.CanUndo, document.CanRedo));
            packed[at] ^= 0xFF;
        }
        document.MoveTo(to);
        Assert.AreEqual(states[to], document.BlobSha256);
        document.MoveTo(from);
        Assert.AreEqual(states[from], document.BlobSha256);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HistoryLimitCountsSnapshotsAndKeepsWhatIsLeftWhole()
    {
        using var temp = new TempFolder();
        var document = SyntheticSave.Open(temp, (Stone, 120));
        document.AddItems([Sword], 1);
        document.HistoryLimit = document.HistorySize() * 2;
        var states = new List<string> { document.BlobSha256 };
        while (!document.HistoryTrimmed && states.Count < 20)
        {
            document.AddItems([Sword], 1);
            states.Add(document.BlobSha256);
        }
        Assert.IsTrue(document.HistoryTrimmed);
        Assert.IsTrue(document.History.Count > 1 && document.HistorySize() <= document.HistoryLimit, $"{document.History.Count}: {document.HistorySize()}");
        Assert.AreEqual(-1, document.SavedPosition);
        document.MoveTo(0);
        Assert.AreEqual(states[^(document.History.Count + 1)], document.BlobSha256);
        document.MoveTo(document.History.Count);
        Assert.AreEqual(states[^1], document.BlobSha256);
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

    [TestMethod]
    [TestCategory("Unit")]
    public void HugeQuantitiesAreRefusedBeforeAnyRowIsMade()
    {
        using var temp = new TempFolder();
        var doc = SaveDocument.Open(SyntheticSave.Write(temp, "sword.save", (SyntheticSave.Sword, 1)));
        string before = doc.BlobSha256;
        var sword = doc.Items.Single(i => i.Key == SyntheticSave.Sword);
        Assert.AreEqual(QuantityEffect.Split, SaveDocument.EffectOf(sword, SaveDocument.MaxQuantity));
        // Past the limit as well, a bag numbers at most 65,535 slots: 999,999,998 copies are refused without building them.
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => doc.SetQuantity(sword, SaveDocument.MaxQuantity, allowOverLimit: true)).Message, "empty slots");
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => doc.AddItems([SyntheticSave.Sword], SaveDocument.MaxQuantity, allowOverLimit: true)).Message, "empty slots");
        Assert.AreEqual(before, doc.BlobSha256);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => doc.BagSpace(99), "A bag new items never go to.");

        // A stack already at the top of a ulong: adding wraps neither the quantity nor the slot count.
        var full = SaveDocument.Open(SyntheticSave.Write(temp, "full.save", (SyntheticSave.Stone, ulong.MaxValue)));
        ulong stack = ItemRules.Stack(SyntheticSave.Stone);
        Assert.AreEqual(ulong.MaxValue / stack + 1, SaveDocument.SlotsFor(SyntheticSave.Stone, ulong.MaxValue));
        Assert.AreEqual(0m, full.SlotsToAdd([SyntheticSave.Stone], SaveDocument.MaxQuantity));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => full.AddItems([SyntheticSave.Stone], 1, allowOverLimit: true)).Message, "Quantity");
        var near = SaveDocument.Open(SyntheticSave.Write(temp, "near.save", (SyntheticSave.Stone, SaveDocument.MaxQuantity)));
        Assert.ThrowsExactly<InvalidOperationException>(() => near.AddItems([SyntheticSave.Stone], 1, allowOverLimit: true));
    }

    // One quest document in the quest bag (5) and an inventory (2) that is empty, or was never used and holds no list.
    private static byte[] QuestBagSave(uint document, bool inventoryList)
    {
        var blob = SyntheticSave.InventoryWriter(withMovedItems: true);
        blob.Block([0b11], () =>
        {
            blob.List(2);
            if (inventoryList) blob.Object(1, [0b101], () => { blob.U16(2); blob.List(0); });
            else blob.Object(1, [0b001], () => { blob.U16(2); blob.Bytes(1); });
            blob.Object(1, [0b101], () =>
            {
                blob.U16(5);
                blob.List(1);
                blob.Object(2, [0b1011_1111, 0, 0], () =>
                {
                    blob.U32(1).U64(SyntheticSave.FirstNumber).U32(document).U16(0).U64(1).U16(ushort.MaxValue);
                    blob.List(0);
                    blob.Bytes(1).Bytes(1);
                });
            });
            blob.List(0);
        });
        foreach (int _ in new[] { 4, 5, 6 }) blob.Block([1], () => blob.List(0));
        blob.Block([1], () => { blob.List(1); blob.Object(8, [0b1011], () => blob.U32(77).Bytes(5, 1, 0)); });
        return blob.Finish();
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void QuestDocumentsReleaseIntoAnEmptyOrUnusedInventory()
    {
        uint document = CollectionCatalog.Shared.Items.First(e => e.Quest && e.Base).Key;
        using var temp = new TempFolder();
        foreach (bool inventoryList in new[] { true, false })
        {
            string path = temp.Named($"release-{inventoryList}.save");
            File.WriteAllBytes(path, SaveContainer.Encode(SyntheticSave.Header(), QuestBagSave(document, inventoryList)));
            var doc = SaveDocument.Open(path);
            var held = doc.Items.Single(i => i.Key == document);
            Assert.IsTrue(SaveDocument.InQuestBag(held));
            Assert.IsTrue(doc.ReleasableKeys().Contains(document));
            doc.ReleaseQuestItems([held]);
            var moved = doc.Items.Single(i => i.Number == SyntheticSave.FirstNumber);
            Assert.AreEqual((SyntheticSave.InventoryBag, document, 1UL, 0UL), (moved.Bag, moved.Key, moved.Quantity, moved.Slot), inventoryList ? "empty list" : "no list");
            Assert.IsFalse(doc.ReleasableKeys().Contains(document), "The key is listed as moved.");
            doc.Undo();
            Assert.IsTrue(SaveDocument.InQuestBag(doc.Items.Single(i => i.Key == document)));
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void GameVersionsAreThreeNumbersOfAByteEach()
    {
        Assert.AreEqual(2u << 16 | 6u << 8 | 1u, SaveDocument.ParseGameVersion("2.06.01"));
        foreach (string version in new[] { "2.06", "2.06.01.1", "2.256.0", "2.x.0", "-1.0.0", "" })
            Assert.ThrowsExactly<FormatException>(() => SaveDocument.ParseGameVersion(version), version);
    }
}
