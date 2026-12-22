using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed record EditNote(AppPage Page, Func<string> Action, Func<string>? Target)
{
    public string PageName => Tr.Text(AppPages.All.First(p => p.Page == Page).Title);
}

public sealed record HistoryRow(int Position, string Action, string Detail, string Time, bool Current, bool Undone, bool Saved)
{
    public string Badge => string.Join(" · ", new[] { Current ? Tr.Text("history.current") : "", Saved ? Tr.Text("history.saved") : "" }.Where(s => s.Length > 0));
    public string Label => string.Join(", ", new[] { Action, Detail, Badge }.Where(s => s.Length > 0));
}

public partial class MainViewModel
{
    public HistoryRow[] HistoryRows
    {
        get
        {
            if (document is null) return [];
            HistoryRow Row(int position, string action, string detail, string time) =>
                new(position, action, detail, time, position == document.Position, position > document.Position, position == document.SavedPosition);
            return document.History.Select((entry, i) => Row(i + 1, ActionName(entry), entry.Note is EditNote note ? Join(note.PageName, note.Target?.Invoke() ?? "") : "",
                entry.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)))
                .Prepend(Row(0, Tr.Text(document.HistoryTrimmed ? "history.oldest" : "history.opened"), "", "")).Reverse().ToArray();
        }
    }
    public string UndoHint => "Ctrl+Z" + (document?.CanUndo == true ? " · " + ActionName(document.History[document.Position - 1]) : "");
    public string RedoHint => "Ctrl+Y" + (document?.CanRedo == true ? " · " + ActionName(document.History[document.Position]) : "");
    private static string ActionName(HistoryEntry entry) => entry.Note is EditNote note ? note.Action() : Tr.Text("history.edit");
    private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => p.Length > 0));
    private void RefreshHistory()
    {
        foreach (string property in new[] { nameof(HistoryRows), nameof(UndoHint), nameof(RedoHint) }) OnPropertyChanged(property);
    }

    private Task EditAsync(string message, Func<string> action, Func<string>? target, Func<Task> edit) => RunAsync(message, async () =>
    {
        var page = CurrentPage;
        // An edit stands once recorded, even if reading a page afterwards fails.
        try { await edit(); }
        finally
        {
            foreach (var entry in document!.History.Where(e => e.Note is null)) entry.Note = new EditNote(page, action, target);
            RefreshHistory();
        }
    });
    private Task EditAsync(string key, Func<string>? target, Func<Task> edit) => EditAsync(Tr.Text(key), () => Tr.Text(key), target, edit);
    private Task EditPageAsync<T>(string message, Func<string> action, Func<string>? target, Func<SaveDocument, T> edit, Action<T> show, string done) =>
        EditAsync(message, action, target, async () =>
        {
            var doc = document!;
            show(await Task.Run(() => edit(doc)));
            Refresh(); Status = done;
        });
    private Task EditPageAsync<T>(string key, Func<string>? target, Func<SaveDocument, T> edit, Action<T> show, string done) =>
        EditPageAsync(Tr.Text(key), () => Tr.Text(key), target, edit, show, done);
    private Task EditItemsAsync(string message, Func<string> action, Func<string> target, Action<SaveDocument> edit, string done) =>
        EditPageAsync(message, action, target, doc => { edit(doc); return true; }, _ => { }, done);
    private static string Caption(string key) => Tr.Text(key).TrimEnd('…', '.');
    private static string Some(IEnumerable<string> names, int count) => names.FirstOrDefault() is { } first ? count > 1 ? $"{first} +{count - 1:N0}" : first : "";
    private static string ItemNames(uint[] keys) => Some(keys.Take(1).Select(ItemCatalog.Shared.Name), keys.Length);
    private static string KnowledgeNames(uint[] keys) => Some(keys.Take(1).Select(ItemCatalog.Shared.KnowledgeName), keys.Length);

    private bool CanRedo() => !Busy && document?.CanRedo == true;
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private Task UndoAsync() => MoveAsync(() => document!.Undo(), "Last edit undone.");
    [RelayCommand(CanExecute = nameof(CanRedo))]
    private Task RedoAsync() => MoveAsync(() => document!.Redo(), "history.redone");
    public async Task GoToHistoryAsync(int position)
    {
        if (!CanSave() || position == document!.Position) return;
        await MoveAsync(() => document!.MoveTo(position), "history.moved");
    }

    private Task MoveAsync(Func<string[]> move, string done) => RunAsync(Tr.Text("history.moving"), async () =>
    {
        var changed = await Task.Run(move);
        if (changed.Contains("KnowledgeSaveData"))
        {
            if (Skills is not null) Skills = await Task.Run(() => document!.ReadSkills());
            if (Knowledge is not null || Fishing is not null || Map is not null)
                UpdateKnowledgeViews(Skills?.Levels ?? await Task.Run(() => document!.ReadKnowledge()));
        }
        if (changed.Contains("QuestSaveData")) await ReadQuestProgressAsync();
        if (Fishing is not null && changed.Contains("ContentsMiscSaveData")) Fishing = await Task.Run(() => document!.ReadFishing());
        if (Map is not null && (changed.Contains("FogSaveData") || changed.Contains("DiscoveredLevelGimmickSceneObjectSaveData"))) Map = await Task.Run(() => document!.ReadMap());
        if (Companions is not null && changed.Contains("MercenaryClanSaveData")) Companions = await Task.Run(() => document!.ReadCompanions());
        // A trust edit that only synchronizes field NPC copies leaves FriendlySaveData as it was.
        if (Friendship is not null && (changed.Contains("FriendlySaveData") || changed.Contains("FieldNPCSaveData"))) Friendship = await Task.Run(() => document!.ReadFriendship());
        var current = document!;
        bool shops = Management is not null && (changed.Contains("FactionSaveData") || changed.Contains("FieldSaveData"));
        bool plots = Housing is not null && (changed.Contains("CustomHouseSaveData") || changed.Contains("ContentsMiscSaveData"));
        if (shops || plots)
        {
            var (management, housing) = await Task.Run(() =>
            {
                var shared = new SaveDocument.SharedReads();
                return (shops ? current.ReadManagement(shared) : null, plots ? current.ReadHousing(shared) : null);
            });
            if (document != current) return;
            if (management is not null) Management = management;
            if (housing is not null) Housing = housing;
        }
        if (Furniture is not null && changed.Contains("ContentsMiscSaveData")) Furniture = await Task.Run(() => document!.ReadFurniture());
        if (Clock is not null && changed.Contains("TransformSaveData")) Clock = await Task.Run(() => document!.ReadFieldTime());
        Refresh(); Status = Tr.Text(done);
    });
}
