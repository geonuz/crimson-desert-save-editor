using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsFurniture => CurrentPage == AppPage.Furniture;
    [ObservableProperty] private FurnitureState[]? furniture;
    public bool HasFurnitureBook => document?.HasFurnitureBook == true;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadFurnitureAsync() => LoadPageAsync(doc => doc.ReadFurniture(), value => Furniture = value);

    public async Task RegisterFurnitureAsync(FurnitureEntry[] entries)
    {
        if (!CanSave() || Furniture is null || entries.Length == 0) return;
        uint[] items = entries.Select(e => e.Item).ToArray();
        await EditAsync("furniture.register", () => ItemNames(items), async () =>
        {
            int before = Furniture.Count(s => s.Registered);
            Furniture = await Task.Run(() => document!.RegisterFurniture(entries.Select(e => e.Key)));
            Refresh();
            Status = Tr.Format("furniture.registered", ("count", (Furniture.Count(s => s.Registered) - before).ToString("N0")));
        });
    }
}
