using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsMapPlaces => CurrentPage == AppPage.Map;
    public bool IsMapFragments => CurrentPage == AppPage.MapFragments;
    public bool IsMapEnvironment => CurrentPage == AppPage.MapEnvironment;
    public bool IsCompanions => CurrentPage == AppPage.Companions;
    public bool IsFriendship => CurrentPage == AppPage.Friendship;
    public bool IsPets => CurrentPage == AppPage.Pets;
    [ObservableProperty] private MapState? map;
    [ObservableProperty] private Companion[]? companions;
    [ObservableProperty] private NpcFriendship[]? friendship;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadMapAsync() => LoadPageAsync(doc => doc.ReadMap(), value => Map = value, "map.load");
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadCompanionsAsync() => LoadPageAsync(doc => doc.ReadCompanions(), value => Companions = value, "mercenary.scanning");
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadFriendshipAsync() => LoadPageAsync(doc => doc.ReadFriendship(), value => Friendship = value, "npc.load");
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
        await EditPageAsync("map.activate_selected", () => Tr.Format("port.selected", ("count", entries.Count.ToString("N0"))),
            doc => doc.ActivateMapEntries(entries), result => ShowActivation(result.Map, result.Skills), Tr.Text("Map activation applied. Save the file to apply."));
    }
    private void ShowActivation(MapState activated, SkillState skills)
    {
        Map = activated;
        UpdateKnowledgeViews(activated.Knowledge);
        if (Skills is not null) Skills = skills;
        if (Challenges is not null) Challenges = activated.Progress;
    }
    private void UpdateKnowledgeViews(IReadOnlyDictionary<uint, uint> levels)
    {
        // Edits that teach knowledge also write its learn-from record.
        if (Knowledge is not null) { LearnRecords = document!.ReadLearnRecords(); Knowledge = levels; }
        if (Fishing is not null) Fishing = Fishing.Select(r => r with { Level = levels.GetValueOrDefault(r.Fish.Key) }).ToArray();
        if (Map is not null) Map = Map with { Knowledge = levels };
    }
    public async Task SetFriendshipAsync(uint key, ulong expected, int value)
    {
        if (!CanSave() || Friendship is null) return;
        await EditPageAsync(Tr.Text("npc.apply"), () => Join(Tr.Text("npc.apply"), value.ToString("N0")), () => CharacterText.Get(key).Name,
            doc => doc.SetFriendship(key, expected, value), result => Friendship = result, Tr.Text("NPC affinity changed."));
    }
    public async Task SetAffinityAsync(uint key, uint playable, ulong expected, int value)
    {
        if (!CanSave() || Friendship is null) return;
        await EditPageAsync(Tr.Text("npc.apply"), () => Join(Tr.Text("npc.affinity_apply"), value.ToString("N0")), () => CharacterText.Get(key).Name,
            doc => doc.SetAffinity(key, playable, expected, value), result => Friendship = result, Tr.Text("npc.affinity_changed"));
    }
    public Dictionary<ulong, CompanionDetail> CompanionDetails() => document?.ReadCompanionDetails() ?? [];
    public HashSet<ulong> FactionWorkers() => document?.FactionWorkers() ?? [];
    public async Task EditWorkersAsync(uint add, Companion? remove, bool allowOverLimit = false)
    {
        if (!CanSave() || Companions is null) return;
        string key = remove is null ? "companion.robot_add" : "companion.robot_remove";
        uint character = remove?.Key ?? add;
        await EditPageAsync(Tr.Text(key), () => Caption(key), () => CharacterText.Get(character).Name,
            doc => remove is null ? doc.AddWorker(add, allowOverLimit) : doc.RemoveWorker(remove), result => Companions = result, Tr.Text("companion.robot_changed"));
    }
    public bool CanAddTo(string group) => document?.CanAddTo(group) == true;
    public HashSet<ulong> QuestLinked() => document?.QuestLinked() ?? [];
    public string? ReleaseBlock(Companion companion, IReadOnlySet<ulong> questLinked) => document?.ReleaseBlock(companion, questLinked);
    public GearSlot[] GearOf(Companion companion) => document?.GearOf(companion) ?? [];
    public uint[] GearChoices(Companion companion, int slot) => document?.GearChoices(companion, slot) ?? [];
    public GearSlot[] OutfitOf(Companion companion) => document?.OutfitOf(companion) ?? [];
    public uint[] OutfitChoices(Companion companion, int slot) => document is null ? [] : SaveDocument.OutfitChoices(companion, slot);
    public ILookup<uint, InventoryItem> OutfitSources() => (document?.OutfitSources() ?? Array.Empty<InventoryItem>().ToLookup(i => i.Key));
    public async Task SetOutfitAsync(Companion companion, int slot, uint key, InventoryItem? source = null, bool reset = false)
    {
        if (!CanSave() || Companions is null) return;
        await EditPageAsync(reset ? "companion.outfit_reset" : "companion.outfit", () => Join(CompanionName(companion), reset ? Tr.Text("companion.outfit_reset")
            : key == 0 ? Tr.Text("companion.outfit_off") : ItemCatalog.Shared.Name(key)),
            doc => reset ? doc.ResetOutfit(companion) : doc.SetOutfit(companion, slot, key, source), result => Companions = result, Tr.Text("companion.outfit_changed"));
    }
    public async Task AddCompanionAsync(uint key, bool allowOverLimit = false)
    {
        if (!CanSave() || Companions is null) return;
        await EditPageAsync(Tr.Text("companion.add"), () => Caption("companion.add"), () => CharacterText.Get(key).Name,
            doc => doc.AddCompanion(key, allowOverLimit), result => Companions = result, Tr.Text("companion.added"));
    }
    public async Task RemoveCompanionAsync(Companion companion)
    {
        if (!CanSave() || Companions is null) return;
        await EditPageAsync("companion.remove", () => CompanionName(companion),
            doc => doc.RemoveCompanion(companion), result => Companions = result, Tr.Text("companion.removed"));
    }
    public async Task SetGearAsync(Companion companion, int slot, uint key)
    {
        if (!CanSave() || Companions is null) return;
        await EditPageAsync("companion.gear_change", () => Join(CompanionName(companion), key == 0 ? Tr.Text("companion.gear_off") : ItemCatalog.Shared.Name(key)),
            doc => doc.SetGear(companion, slot, key), result => Companions = result, Tr.Text("companion.gear_changed"));
    }
    public async Task SwapCompanionsAsync(Companion first, Companion second)
    {
        if (!CanSave() || Companions is null) return;
        await EditPageAsync("companion.move", () => CompanionName(first),
            doc => doc.SwapCompanions(first, second), result => Companions = result, Tr.Text("companion.moved"));
    }
    private static string CompanionName(Companion c) => string.IsNullOrEmpty(c.Name) ? CharacterText.Get(c.Key).Name : c.Name;
    public async Task RenameCompanionsAsync(Companion[] selected, string? name)
    {
        if (!CanSave() || Companions is null) return;
        await EditPageAsync(Tr.Text("Rename Selected"), () => Tr.Text(name is null ? "Clear Name" : "Rename Selected"),
            () => Some(selected.Take(1).Select(CompanionName), selected.Length) + (name is null ? "" : " → " + name),
            doc => doc.RenameCompanions(selected, name), result => Companions = result, Tr.Text("Companion name changed."));
    }
}
