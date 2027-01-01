using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsShops => CurrentPage == AppPage.Shops;
    [ObservableProperty] private ShopState[]? shops;
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadShopsAsync() => LoadPageAsync(doc => doc.ReadShops(), value => Shops = value);
    public async Task SetShopLevelAsync(ushort key, uint level)
    {
        if (!CanSave() || Shops is null) return;
        var shop = Shops.FirstOrDefault(r => r.Shop.Key == key);
        await EditPageAsync(Tr.Text("shop.apply"), () => Join(Tr.Text("shop.apply"), level.ToString()), shop is null ? null : () => new ShopRow(shop).Name,
            doc => doc.SetShopLevel(key, level), result => Shops = result, Tr.Text("shop.changed"));
    }

    public async Task ExportShopAsync(ushort shop, string path)
    {
        if (!CanSave()) return;
        await RunAsync(Tr.Text("shop.export"), async () =>
        {
            await Task.Run(() => ShopFiles.Write(path, document!.ExportShop(shop)));
            Status = Tr.Format("shop.exported", ("file", Path.GetFileName(path)));
        });
    }

    public static ShopLayout? ReadShopFile(string path, out string problem) => ReadFile(ShopFiles.Read, path, "shop.unreadable", out problem);

    public async Task ImportShopAsync(ushort shop, ShopLayout layout)
    {
        if (!CanSave()) return;
        var state = Shops?.FirstOrDefault(r => r.Shop.Key == shop);
        await EditPageAsync(Tr.Text("shop.import"), () => Caption("shop.import"), state is null ? null : () => new ShopRow(state).Name,
            doc => doc.ImportShop(shop, layout), result => Shops = result, Tr.Text("shop.imported"));
    }
}
