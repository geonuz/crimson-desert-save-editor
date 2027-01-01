using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsFriendship => CurrentPage == AppPage.Friendship;
    [ObservableProperty] private NpcFriendship[]? friendship;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadFriendshipAsync() => LoadPageAsync(doc => doc.ReadFriendship(), value => Friendship = value, "npc.load");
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
}
