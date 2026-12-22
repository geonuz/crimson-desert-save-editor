using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsCompanions => CurrentPage == AppPage.Companions;
    public bool IsPets => CurrentPage == AppPage.Pets;
    [ObservableProperty] private Companion[]? companions;
    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadCompanionsAsync() => LoadPageAsync(doc => doc.ReadCompanions(), value => Companions = value, "mercenary.scanning");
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
    public bool CanAddWorkers => document?.CanAddWorkers == true;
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
