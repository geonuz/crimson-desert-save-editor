using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsFishing => CurrentPage == AppPage.Fishing;
    [ObservableProperty] private FishingRecord[]? fishing;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadFishingAsync() => LoadPageAsync(doc => doc.ReadFishing(), value => Fishing = value);

    public async Task SetFishingRecordAsync(uint key, double size)
    {
        if (!CanSave() || Fishing is null) return;
        await EditPageAsync(Tr.Text("fishing.apply"), () => Join(Tr.Text("fishing.apply"), size.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " cm"), () => KnowledgeNames([key]),
            doc => doc.SetFishingRecord(key, size), result => Fishing = result, Tr.Text("Catch record changed. Save the file to apply."));
    }
}
