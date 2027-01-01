using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed record ItemRow(InventoryItem Item, string Name, string Category = "", string InternalName = "")
{
    public (ItemSource, ulong, uint, ushort, ulong, ushort, ushort, string) Identity =>
        (Item.Source, Item.Number, Item.Key, Item.Bag, Item.OwnerNumber, Item.Slot, Item.StoreKey, Item.OwnerSlot);
    public string SocketText => Item.Sockets.Error is null && ItemRules.Sockets(Item.Key) > 0 ? $"{Item.Sockets.Slots.Count(s => s.Key != 0)} / {Item.Sockets.Unlocked} / {ItemRules.Sockets(Item.Key)}" : "—";
    public string EnchantText => Item.EnchantLevel is ushort level ? $"+{level} / {(Item.MaxEnchant < 0 ? "?" : Item.MaxEnchant.ToString())}" : "—";
    public string EnchantValue => Item.EnchantLevel is ushort level ? $"+{level}" : "-";
    public string OwnerText => ItemCatalog.Shared.Owner(Item);
    public string VendorName => ItemCatalog.Shared.Store(Item.StoreKey);
    public string CategoryHint => ItemCatalog.Shared.CategoryHint(Item.Key);
    public System.Windows.Media.Imaging.BitmapSource? Icon => ItemImages.Get(Item.Key, 32);
    public System.Windows.Media.Imaging.BitmapSource? DetailImage => ItemImages.Get(Item.Key, 180);
    public string Stats => ItemCatalog.Shared.Stats(Item);
    public string Description => ItemCatalog.Shared.Description(Item.Key);
    public string BagName => Item.Source == ItemSource.Equipment ? Tr.Text("Equipment Window")
        : Item.Source == ItemSource.Vendor ? Tr.Text("Vendor") + " · " + ItemCatalog.Shared.Store(Item.StoreKey) : Item.Source == ItemSource.Mercenary ? Tr.Text("Mercenary") : Item.Bag switch
    {
        1 => Tr.Text("Money"), 2 => Tr.Text("tab.inventory"), 4 => Tr.Text("Special Items"), 5 => Tr.Text("quest.type_quest"), 8 => Tr.Text("Personal Storage"), 9 => Tr.Text("Trade Storage"), 10 => Tr.Text("Bank"),
        13 => Tr.Text("Kuku Pot"), 14 => Tr.Text("Default Equipment"), 15 => Tr.Text("Wardrobe"), 16 => Tr.Text("Food Storage"), 18 => Tr.Text("Collectibles Storage"),
        19 => Tr.Text("Gathering Storage"), 20 => Tr.Text("Bird Feeder"), _ => Tr.Format("items.bag", ("id", Item.Bag))
    };
}
