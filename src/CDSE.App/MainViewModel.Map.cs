using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsMapPlaces => CurrentPage == AppPage.MapPlaces;
    public bool IsMapFragments => CurrentPage == AppPage.MapFragments;
    public bool IsMapEnvironment => CurrentPage == AppPage.MapEnvironment;
    [ObservableProperty] private MapState? map;
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadMapAsync() => LoadPageAsync(doc => doc.ReadMap(), value => Map = value, "map.load");
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task RevealMapAsync()
    {
        if (Map is null) return;
        await EditPageAsync("map.reveal", null, doc => doc.RevealMap(), result => Map = Map with { Fog = result }, Tr.Text("map.fog_full"));
    }
    public async Task ActivateMapAsync(int index)
    {
        if (!CanSave() || Map is null) return;
        await EditAsync("map.activate_all", index >= 0 && index < MapAction.All.Length ? () => MapRow.ActionName(MapAction.All[index]) : null, async () =>
        {
            if (index >= 0 && index < MapAction.All.Length && MapAction.All[index].Mode != "icons")
            {
                var result = await Task.Run(() => document!.LearnMapLocations(index));
                UpdateKnowledgeViews(result.Levels);
                if (Skills is not null) Skills = result.Skills;
            }
            else
            {
                var result = await Task.Run(() => document!.ActivateMap(index));
                ShowActivation(result.Map, result.Skills);
            }
            Refresh(); Status = Tr.Text("Map activation applied. Save the file to apply.");
        });
    }
    public async Task ActivateMapEntriesAsync(IReadOnlyCollection<MapEntry> entries)
    {
        if (!CanSave() || Map is null || entries.Count == 0) return;
        await EditPageAsync("map.activate_selected", () => Tr.Format("ui.selected_count", ("count", entries.Count.ToString("N0"))),
            doc => doc.ActivateMapEntries(entries), result => ShowActivation(result.Map, result.Skills), Tr.Text("Map activation applied. Save the file to apply."));
    }
    private void ShowActivation(MapState activated, SkillState skills)
    {
        Map = activated;
        UpdateKnowledgeViews(activated.Knowledge);
        if (Skills is not null) Skills = skills;
        if (Challenges is not null) Challenges = activated.Progress;
    }
}
