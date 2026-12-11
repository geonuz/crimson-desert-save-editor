using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsMainQuests => CurrentPage == AppPage.MainQuests;
    public bool IsFactionQuests => CurrentPage == AppPage.FactionQuests;
    /// <summary>Limit Unlock and its quest recovery switch are both on; Settings raises this when applied.</summary>
    public bool QuestRecoveryUnlocked => SettingsStore.Current.QuestRecoveryUnlocked;
    [ObservableProperty] private QuestJournalState? questJournal;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task LoadQuestJournalAsync() => await RunAsync(Tr.Text("quest.loading"), async () =>
    {
        QuestJournal = await Task.Run(() => document!.ReadQuestJournal());
        Status = "";
    });

    /// <summary>What a recovery would change in the open save, for the confirmation; throws when it cannot run.</summary>
    public CheckpointPlan PreviewQuestCheckpoint(CheckpointAction action, uint quest, uint mission) => action switch
    {
        CheckpointAction.Restart => document!.PreviewRestartCheckpoint(quest, mission),
        CheckpointAction.Rollback => document!.PreviewRollbackToCheckpoint(quest, mission),
        _ => document!.PreviewSkipCheckpoint(quest, mission)
    };
    public Task RestartQuestCheckpointAsync(uint quest, uint mission) => RecoverQuestAsync(CheckpointAction.Restart, quest, mission);
    public Task RollbackQuestCheckpointAsync(uint quest, uint mission) => RecoverQuestAsync(CheckpointAction.Rollback, quest, mission);
    public Task SkipQuestCheckpointAsync(uint quest, uint mission) => RecoverQuestAsync(CheckpointAction.Skip, quest, mission);

    private async Task RecoverQuestAsync(CheckpointAction action, uint quest, uint mission)
    {
        if (!CanSave() || QuestJournal is null) return;
        string key = QuestActionKey(action);
        bool allowed = QuestRecoveryUnlocked;
        int position = document!.Position;
        await EditAsync(Tr.Text("quest.recovering"), () => Tr.Text(key), () => QuestText.Mission(mission), async () =>
        {
            QuestJournal = await Task.Run(() => action switch
            {
                CheckpointAction.Restart => document!.RestartMissionCheckpoint(quest, mission, allowed),
                CheckpointAction.Rollback => document!.RollbackToCheckpoint(quest, mission, allowed),
                _ => document!.SkipMissionCheckpoint(quest, mission, allowed)
            });
            await ReadQuestProgressAsync(journal: false);
            Refresh();
            Status = document!.Position == position ? Tr.Text("quest.no_changes")
                : Tr.Format("quest.recovered", ("action", Tr.Text(key)), ("name", QuestText.Mission(mission)));
        });
    }
    internal static string QuestActionKey(CheckpointAction action) => action switch
    {
        CheckpointAction.Restart or CheckpointAction.Rollback => "quest.reset_progress", _ => "quest.complete"
    };

    // Every page that reads QuestSaveData, after an edit or Undo changed it.
    private async Task ReadQuestProgressAsync(bool journal = true)
    {
        if (document is null) return;
        if (journal && QuestJournal is not null) QuestJournal = await Task.Run(() => document.ReadQuestJournal());
        if (Challenges is null && Map is null) return;
        var progress = await Task.Run(() => document.ReadChallenges());
        if (Challenges is not null) Challenges = progress;
        if (Map is not null) Map = Map with { Progress = progress };
    }
}
