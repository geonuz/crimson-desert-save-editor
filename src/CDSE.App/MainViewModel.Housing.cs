using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsHousing => CurrentPage == AppPage.Housing;
    public bool IsPond => CurrentPage == AppPage.Pond;
    public bool IsInsects => CurrentPage == AppPage.Insects;
    [ObservableProperty] private HousingPlot[]? housing;
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadHousingAsync() => LoadPageAsync(doc => doc.ReadHousing(), value => Housing = value);
    public async Task ExportHouseAsync(uint plot, string path)
    {
        if (!CanSave()) return;
        await RunAsync(Tr.Text("housing.export"), async () =>
        {
            await Task.Run(() => HouseFiles.Write(path, document!.ExportHouse(plot)));
            Status = Tr.Format("housing.exported", ("file", Path.GetFileName(path)));
        });
    }

    public HouseLayout? ReadHouseFile(string path, out string problem)
    {
        var layout = ReadFile(HouseFiles.Read, path, "housing.unreadable", out problem);
        if (layout is not null && document?.UnknownHouseTypes(layout) is { Length: > 0 } unknown)
            problem = Tr.Format("housing.unknown_types", ("types", string.Join(", ", unknown.Select(HousingText.TypeName))));
        return layout;
    }

    public async Task ImportHouseAsync(uint plot, HouseLayout layout, bool allowOverLimit = false)
    {
        if (!CanSave()) return;
        var info = Housing?.FirstOrDefault(r => r.Info.Key == plot)?.Info;
        await EditPageAsync(Tr.Text("housing.import"), () => Caption("housing.import"), info is null ? null : () => HousingText.PlotName(info),
            doc => doc.ImportHouse(plot, layout, allowOverLimit), result => Housing = result, Tr.Text("housing.imported"));
    }

    public async Task RotateHouseAsync(uint plot, bool allowOverLimit = false)
    {
        if (!CanSave()) return;
        var info = Housing?.FirstOrDefault(r => r.Info.Key == plot)?.Info;
        await EditPageAsync("housing.rotate", info is null ? null : () => HousingText.PlotName(info),
            doc => doc.RotateHouse(plot, allowOverLimit), result => Housing = result, Tr.Text("housing.rotated"));
    }

    public async Task ActivatePlotsAsync(uint[] plots)
    {
        if (!CanSave() || plots.Length == 0) return;
        var info = Housing?.FirstOrDefault(r => r.Info.Key == plots[0])?.Info;
        await EditPageAsync("housing.activate", info is null ? null : () => Some([HousingText.PlotName(info)], plots.Length),
            doc => doc.ActivatePlots(plots), result => { Housing = result; UpdateKnowledgeViews(document!.ReadKnowledge()); },
            Tr.Format("housing.activated", ("count", plots.Length.ToString("N0"))));
    }
}
