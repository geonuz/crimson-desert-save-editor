using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsManagement => CurrentPage == AppPage.Management;
    [ObservableProperty] private ManagementState[]? management;
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadManagementAsync() => LoadPageAsync(doc => doc.ReadManagement(), value => Management = value);
    public async Task SetManagementLevelAsync(ushort key, uint level)
    {
        if (!CanSave() || Management is null) return;
        var shop = Management.FirstOrDefault(r => r.Shop.Key == key);
        await EditPageAsync(Tr.Text("management.apply"), () => Join(Tr.Text("management.apply"), level.ToString()), shop is null ? null : () => new ManagementRow(shop).Name,
            doc => doc.SetManagementLevel(key, level), result => Management = result, Tr.Text("management.changed"));
    }

    public async Task ExportShopAsync(ushort shop, string path)
    {
        if (!CanSave()) return;
        await RunAsync(Tr.Text("management.export"), async () =>
        {
            await Task.Run(() => ShopFiles.Write(path, document!.ExportShop(shop)));
            Status = Tr.Format("management.exported", ("file", Path.GetFileName(path)));
        });
    }

    public static ShopLayout? ReadShopFile(string path, out string problem) => ReadFile(ShopFiles.Read, path, "management.unreadable", out problem);

    public async Task ImportShopAsync(ushort shop, ShopLayout layout)
    {
        if (!CanSave()) return;
        var state = Management?.FirstOrDefault(r => r.Shop.Key == shop);
        await EditPageAsync(Tr.Text("management.import"), () => Caption("management.import"), state is null ? null : () => new ManagementRow(state).Name,
            doc => doc.ImportShop(shop, layout), result => Management = result, Tr.Text("management.imported"));
    }
}
