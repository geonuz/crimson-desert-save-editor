using System.IO;
using CDSE.App;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class ItemTests
{
    private static uint[] Gears(ItemCatalog catalog) => [.. catalog.Gems.Where(g => g.Key != 0).Select(g => g.Key)];

    [TestMethod]
    [TestCategory("Unit")]
    public void EverySocketedItemTakesSomeAbyssGearsButNotAll()
    {
        var catalog = ItemCatalog.Shared;
        uint[] gears = Gears(catalog), socketed = [.. catalog.Choices.Select(c => c.Key).Where(k => ItemRules.Sockets(k) > 0)];
        Assert.IsNotEmpty(socketed);
        foreach (uint equipment in socketed)
        {
            int fits = gears.Count(g => ItemRules.Fits(equipment, g));
            Assert.IsTrue(fits > 0 && fits < gears.Length, $"{equipment}: {fits}");
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TheSocketPickerOffersFittingGearsAndKeepsAnUnknownOne()
    {
        var catalog = ItemCatalog.Shared;
        uint equipment = catalog.Choices.First(c => ItemRules.Sockets(c.Key) > 0).Key;
        uint[] fits = [.. Gears(catalog).Where(g => ItemRules.Fits(equipment, g))];
        var socket = new SocketRow(equipment, 0, 0, true, false);
        CollectionAssert.AreEquivalent(fits, socket.Choices().Select(c => c.Key).ToArray());
        Assert.IsTrue(socket.Choices().All(c => c.Category.Length > 0 && c.Effect.Length > 0), "The picker shows each gear's category and effect.");
        Assert.IsFalse(socket.CanClear, "An empty socket has nothing to take out.");
        socket.SelectedKey = fits[0];
        Assert.IsTrue(socket.CanClear && socket.Name == catalog.Name(fits[0]));

        var unknown = new SocketRow(0, 1, uint.MaxValue, false, true);
        Assert.IsFalse(unknown.IsEditable || unknown.CanClear);
        Assert.IsTrue(unknown.Label.Contains("잠김"));
        Assert.IsTrue(unknown.Choices().Any(g => g.Key == uint.MaxValue));
    }

    [TestMethod]
    [TestCategory("Unit")]
    [DoNotParallelize]
    public void HiddenDlcHidesItsAbyssGears()
    {
        Assert.AreEqual(Tr.Text("Special Effects"), ItemCatalog.Shared.Gems.Single(g => g.Key == 1006108).Category, "A DLC gear is listed.");
        DlcContent.Hidden = true; ItemCatalog.Reset();
        try { Assert.IsFalse(ItemCatalog.Shared.Gems.Any(g => DlcContent.Shared.Items.Contains(g.Key))); }
        finally { DlcContent.Hidden = false; ItemCatalog.Reset(); }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void AbyssGearEffectsReadAsInTheGame()
    {
        var catalog = ItemCatalog.Shared;
        Assert.IsTrue(catalog.Gems.Where(g => g.Key != 0).All(g => g.Effect.Length > 0 && g.Detail.Length > 0), "Every gear says what it does.");
        Assert.AreEqual(Tr.Text("Damage") + " +2", catalog.GemEffect(1002786), "Destruction II");
        Assert.AreEqual(Tr.Text("Crit Rate") + " +" + 2.9.ToString(System.Globalization.CultureInfo.CurrentCulture) + "%", catalog.GemEffect(1002791), "Insight I");
        Assert.AreEqual(Tr.Text("Fire Resist") + " Lv.3", catalog.GemEffect(1001426), "Flameward III");
        Assert.IsTrue(catalog.GemEffect(1002578).StartsWith("벼락이", StringComparison.Ordinal) && catalog.GemDetail(1002578).Contains("천둥의 송곳니"), catalog.GemEffect(1002578));
        // A skill gear with an effect line of its own shows the game's tooltip line for its level, not the knowledge text.
        Assert.AreEqual("반려동물 친밀도 획득 시 2 추가", catalog.GemEffect(1000861), "Companionship II");
        Assert.AreEqual("100% 확률로 화살 미소모", catalog.GemEffect(1002982), "Greater Infinite Arrows");
        foreach (uint gear in new uint[] { 1002786, 1000861 })
            Assert.IsTrue(catalog.GemDetail(gear).StartsWith(catalog.GemEffect(gear) + "\n\n", StringComparison.Ordinal), "The detail starts with the amount.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ItemsThatCanBeAddedHaveANameAndAStackAndNoneIsACollectionItem()
    {
        var addable = ItemCatalog.Shared.Choices.Where(c => ItemRules.CanAdd(c.Key)).ToArray();
        Assert.IsNotEmpty(addable);
        Assert.IsTrue(addable.All(c => c.Name.Length > 0 && ItemRules.Stack(c.Key) > 0));
        Assert.IsFalse(CollectionCatalog.Shared.Items.Any(i => ItemRules.CanAdd(i.Key)));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void StoresAndCategoriesHaveTheGamesNames()
    {
        var catalog = ItemCatalog.Shared;
        Assert.AreEqual("화폐", catalog.Category(1));
        Assert.AreEqual("에르난드 장비상점", catalog.Store(1));
        Assert.AreEqual("캠프 의상점", catalog.Store(6700));
        Assert.AreEqual("Ceramic Artwork", catalog.Store(7000), "A store no NPC runs keeps its label.");
        Assert.AreEqual("65535", catalog.Store(65535));
    }

    // The icon cache is process-wide and not thread-safe, so this test runs alone and leaves no temporary icon in it.
    [TestMethod]
    [TestCategory("Unit")]
    [DoNotParallelize]
    public void ItemImagesDecodeOnceAndShowNothingForMissingOrDamagedOnes()
    {
        using var temp = new TempFolder();
        try
        {
            string icon = temp.Named("icon.png"), blank = temp.Named("blank.png");
            using (var img = new ImageMagick.MagickImage(ImageMagick.MagickColors.Crimson, 8, 8)) img.Write(icon);
            using (var empty = new ImageMagick.MagickImage(ImageMagick.MagickColors.Transparent, 8, 8)) empty.Write(blank);
            var loaded = ItemImages.GetFile(icon, 4);
            Assert.IsNotNull(loaded);
            Assert.IsTrue(loaded.IsFrozen);
            Assert.AreEqual((4, 4), (loaded.PixelWidth, loaded.PixelHeight));
            Assert.AreSame(loaded, ItemImages.GetFile(icon, 4), "A cached icon comes back without decoding again.");
            _ = ItemImages.GetFile(blank, 4, trim: true);
            Assert.IsNull(ItemImages.Get(uint.MaxValue, 32), "Items without a game image show no placeholder.");
            string corrupt = temp.Named("corrupt.webp");
            File.WriteAllText(corrupt, "invalid image");
            Assert.IsNull(ItemImages.GetFile(corrupt, 32), "A corrupt image shows nothing without breaking selection.");
        }
        finally { CatalogFiles.Reload(); } // Clears the icon cache with the catalogs it belongs to.
    }

    internal static InventoryItem Sold(ulong quantity = 1, ushort? enchant = null, ushort endurance = ushort.MaxValue, int gems = 0, int unlocked = 0,
        bool gear = false, bool stack = false, bool contents = false) => new(1, 1002785, quantity, 0, ItemSource.Vendor, 0, 0, Guid.Empty)
    {
        EnchantLevel = enchant, Endurance = endurance, HoldsGearState = gear, HoldsStackState = stack, HoldsContents = contents,
        Sockets = new(5, unlocked, Enumerable.Repeat(new ItemSocket(1, 0, true), gems).ToArray())
    };

    [TestMethod]
    [TestCategory("Unit")]
    public void SoldRecordOnlyBecomesItemsThatCanHoldItsState()
    {
        const uint lumenSword = 1004316, stone = 1002785; // +10, 3 sockets, single / no enchant, no sockets, stacks to 50
        Assert.IsTrue(Sold().CanBecome(lumenSword), "A plain record has the same fields as an unenchanted sword.");
        Assert.IsTrue(Sold(enchant: 10, gems: 3, unlocked: 3, gear: true).CanBecome(lumenSword));
        Assert.IsFalse(Sold(quantity: 2).CanBecome(lumenSword));
        Assert.IsFalse(Sold(gems: 4).CanBecome(lumenSword));
        Assert.IsFalse(Sold(unlocked: 4).CanBecome(lumenSword));
        Assert.IsFalse(Sold(stack: true).CanBecome(lumenSword));
        Assert.IsTrue(Sold(quantity: 50, stack: true).CanBecome(stone));
        Assert.IsFalse(Sold(quantity: 51).CanBecome(stone));
        Assert.IsFalse(Sold(enchant: 0).CanBecome(stone));
        Assert.IsFalse(Sold(gear: true).CanBecome(stone));
        Assert.IsFalse(Sold(gems: 1).CanBecome(stone));
        Assert.IsFalse(Sold(endurance: 30).CanBecome(lumenSword));
        Assert.IsFalse(Sold(contents: true).CanBecome(stone));
        Assert.IsFalse(Sold().CanBecome(uint.MaxValue), "Unknown items are refused.");
    }
}
