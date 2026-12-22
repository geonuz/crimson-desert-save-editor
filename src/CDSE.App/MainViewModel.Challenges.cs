using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsChallenges => CurrentPage == AppPage.Challenges;
    [ObservableProperty] private ChallengeState? challenges;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task LoadChallengesAsync() => LoadPageAsync(doc => doc.ReadChallenges(), value => Challenges = value, "Load Challenges");

    public async Task CompleteChallengesAsync(uint[] roots, uint[]? checkpoints = null)
    {
        if (!CanSave() || Challenges is null) return;
        await EditAsync(Tr.Text("challenge.completing"), () => Tr.Text("challenge.complete_all"), () => Tr.Format("ui.selected_count", ("count", (roots.Length + (checkpoints?.Length ?? 0)).ToString("N0"))), async () =>
        {
            var result = await Task.Run(() => document!.CompleteChallenges(roots, checkpoints));
            Challenges = result.State;
            if (Map is not null) Map = Map with { Progress = result.State };
            if (QuestJournal is not null) QuestJournal = await Task.Run(() => document!.ReadQuestJournal());
            Refresh();
            Status = Tr.Text("challenge.applied").Replace("{goals}", result.Completed.ToString());
        });
    }
}
