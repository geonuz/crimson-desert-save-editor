using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

// The housing book tab (Housing menu): every part the game's housing book lists, with its placement cost and life stats, registered
// one by one or all shown at once.
public partial class MainViewModel
{
    public bool IsFurniture => CurrentPage == AppPage.Furniture;
    [ObservableProperty] private FurnitureState[]? furniture;
    /// <summary>False for a save written before 2.06, which has no housing book to register in.</summary>
    public bool HasFurnitureBook => document?.HasFurnitureBook == true;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task LoadFurnitureAsync() => await RunAsync(Tr.Text("ui.load_data"), async () => { Furniture = await Task.Run(() => document!.ReadFurniture()); Status = ""; });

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
