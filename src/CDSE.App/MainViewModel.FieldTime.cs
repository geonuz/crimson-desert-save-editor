using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsFieldTime => CurrentPage == AppPage.FieldTime;
    [ObservableProperty] private FieldClock? clock;
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadClockAsync() => LoadPageAsync(doc => doc.ReadFieldTime(), value => Clock = value);

    public async Task AdvanceClockAsync(FieldClock target)
    {
        if (!CanSave() || Clock is null) return;
        await EditPageAsync("fieldtime.apply", () => FieldTimePage.Describe(target),
            doc => doc.AdvanceFieldTime(target), result => Clock = result, Tr.Text("fieldtime.changed"));
    }
}
