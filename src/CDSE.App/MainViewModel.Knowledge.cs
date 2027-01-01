using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public bool IsKnowledge => CurrentPage == AppPage.Knowledge;
    [ObservableProperty] private IReadOnlyDictionary<uint, uint>? knowledge;
    public IReadOnlyDictionary<uint, uint> LearnRecords { get; private set; } = new Dictionary<uint, uint>();

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task LoadKnowledgeAsync() => await RunAsync(Tr.Text("Reading knowledge…"), async () =>
    {
        var (levels, records) = await Task.Run(() => (document!.ReadKnowledge(), document!.ReadLearnRecords()));
        LearnRecords = records;
        Knowledge = levels;
        Status = Tr.Text("Knowledge loaded.");
    });

    public async Task EditKnowledgeAsync(uint[] keys, KnowledgeAction action, uint level = 1)
    {
        if (!CanSave() || Knowledge is null && Fishing is null) return;
        Func<string> name = action switch
        {
            KnowledgeAction.Unlearn => () => Tr.Text("Unlearn Selected"),
            KnowledgeAction.Level => () => Join(Tr.Text("Apply Knowledge Level"), level.ToString()),
            KnowledgeAction.Maximum => () => Tr.Text("Apply Maximum Level"),
            KnowledgeAction.AllMaximum => () => Tr.Text("Learn All Knowledge && Apply Maximum Levels").Replace("&&", "&"),
            _ => () => Tr.Text("Learn Selected")
        };
        await EditPageAsync(Tr.Text("Validating knowledge changes…"), name, () => KnowledgeNames(keys), doc => doc.EditKnowledge(keys, action, level), result =>
        {
            UpdateKnowledgeViews(result.Levels);
            if (Skills is not null) Skills = result.Skills;
        }, Tr.Text("Knowledge changed. Save the file to apply."));
    }

    private void UpdateKnowledgeViews(IReadOnlyDictionary<uint, uint> levels)
    {
        // Edits that teach knowledge also write its learn-from record.
        if (Knowledge is not null) { LearnRecords = document!.ReadLearnRecords(); Knowledge = levels; }
        if (Fishing is not null) Fishing = Fishing.Select(r => r with { Level = levels.GetValueOrDefault(r.Fish.Key) }).ToArray();
        if (Map is not null) Map = Map with { Knowledge = levels };
    }
}
