using System.IO;
using System.Windows.Data;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel : ObservableObject
{
    public event Action? ViewChanging;
    public event Action? ViewChanged;
    public event Action? ViewReset;
    public event Action? LanguageChanged;
    private SaveDocument? document;
    private bool savedInSession, collectionStale;
    private string gameFolder = DetectDlc(SaveLocations.GameFolder(SettingsStore.Current));
    // Steam installs the DLC folder only for owners.
    private static string DetectDlc(string folder)
    {
        bool hidden = folder.Length > 0 && Directory.Exists(folder) && !Directory.Exists(Path.Combine(folder, "dlc", "dlc_01"));
        if (hidden != DlcContent.Hidden) { DlcContent.Hidden = hidden; ItemCatalog.Reset(); }
        return folder;
    }
    public string? LoadedPath => document?.SourcePath;
    public bool HasDocument => document is not null;
    public bool HasUnsavedChanges => !Busy && document?.IsDirty == true;
    public string FileName => LoadedPath is null ? Tr.Text("No file loaded") : SaveSlot.FriendlyName(Path.GetFileName(Path.GetDirectoryName(LoadedPath))!) + " · " + Path.GetFileName(LoadedPath);
    public string TitleBarText => LoadedPath is null ? "CDSE" : FileName;
    public string FileState => Tr.Text(document is null ? "ui.choose_save" : document.IsDirty ? "ui.unsaved" : savedInSession ? "ui.applied" : "ui.saved");
    public string FileTone => document is null ? "" : document.IsDirty ? "warning" : savedInSession ? "success" : "";
    public string SaveFolderText => Tr.Text("ui.save_folder") + ": " + (LoadedPath is null ? Tr.Text("ui.path_not_found") : Path.GetDirectoryName(LoadedPath));
    public string GameFolderText => Tr.Text("ui.game_folder") + ": " + (gameFolder.Length > 0 ? gameFolder : Tr.Text("ui.path_not_found")) + (DlcContent.Hidden ? " · " + Tr.Text("ui.no_dlc") : "");
    private bool changingView;
    [ObservableProperty] private AppPage currentPage;
    private sealed class Section(string property, params AppPage[] pages)
    {
        public string Property => property;
        public AppPage[] Pages => pages;
        public int Index;
    }

    private readonly Section itemTabs = new(nameof(ItemPageIndex), AppPage.Inventory, AppPage.Repurchase, AppPage.Collection, AppPage.Database);
    private readonly Section characterTabs = new(nameof(CharacterPageIndex), [AppPage.Equipment, AppPage.Skills, .. AppPages.HasDressingRoom ? new[] { AppPage.DressingRoom } : [], AppPage.DyeSharing]);
    private readonly Section journalTabs = new(nameof(JournalPageIndex), AppPage.Knowledge, AppPage.MainQuests, AppPage.FactionQuests, AppPage.Challenges, AppPage.Fishing);
    private readonly Section mapTabs = new(nameof(MapPageIndex), AppPage.MapPlaces, AppPage.MapFragments, AppPage.MapEnvironment);
    private readonly Section npcTabs = new(nameof(NpcPageIndex), AppPage.Companions, AppPage.Friendship);
    private readonly Section housingTabs = new(nameof(HousingPageIndex), AppPage.House, AppPage.Shops, AppPage.Furniture, AppPage.Pond, AppPage.Insects);
    private readonly Section miscTabs = new(nameof(MiscPageIndex), AppPage.FieldTime, AppPage.Doctor);
    private readonly Section[] sections;

    public bool IsItems => itemTabs.Pages.Contains(CurrentPage);
    public bool IsCharacter => characterTabs.Pages.Contains(CurrentPage);
    public bool IsJournal => journalTabs.Pages.Contains(CurrentPage);
    public bool IsMap => mapTabs.Pages.Contains(CurrentPage);
    public bool IsNpc => npcTabs.Pages.Contains(CurrentPage);
    public bool IsHousing => housingTabs.Pages.Contains(CurrentPage);
    public bool IsMisc => miscTabs.Pages.Contains(CurrentPage);
    public int ItemPageIndex { get => itemTabs.Index; set => SelectTab(itemTabs, value); }
    public int CharacterPageIndex { get => characterTabs.Index; set => SelectTab(characterTabs, value); }
    public int JournalPageIndex { get => journalTabs.Index; set => SelectTab(journalTabs, value); }
    public int MapPageIndex { get => mapTabs.Index; set => SelectTab(mapTabs, value); }
    public int NpcPageIndex { get => npcTabs.Index; set => SelectTab(npcTabs, value); }
    public int HousingPageIndex { get => housingTabs.Index; set => SelectTab(housingTabs, value); }
    public int MiscPageIndex { get => miscTabs.Index; set => SelectTab(miscTabs, value); }

    private void SelectTab(Section section, int index)
    {
        // A TabControl can clear its selection while it is being rebuilt.
        if ((uint)index >= section.Pages.Length || !SetProperty(ref section.Index, index, section.Property)) return;
        if (section.Pages.Contains(CurrentPage)) CurrentPage = section.Pages[index];
    }

    internal AppPage CurrentSection => sections.FirstOrDefault(s => s.Pages.Contains(CurrentPage))?.Pages[0] ?? CurrentPage;

    public AppPage SectionPage(AppPage page)
    {
        var section = sections.FirstOrDefault(s => s.Pages[0] == page);
        return section is null ? page : section.Pages[section.Index];
    }

    private static readonly string[] PageProperties = typeof(MainViewModel).GetProperties()
        .Where(p => p.PropertyType == typeof(bool) && p.Name.StartsWith("Is", StringComparison.Ordinal)).Select(p => p.Name)
        .Concat([nameof(HasQuantityEditor), nameof(CountText), nameof(Detail)]).ToArray();
    private readonly string[] pageSearches = Enumerable.Repeat("", AppPages.Count).ToArray();
    public bool IsDyeSharing => CurrentPage == AppPage.DyeSharing;
    public bool IsDoctor => CurrentPage == AppPage.Doctor;
    public bool IsDatabase => CurrentPage == AppPage.Database;
    partial void OnCurrentPageChanging(AppPage value)
    {
        changingView = true;
        ViewChanging?.Invoke();
        pageSearches[(int)CurrentPage] = Search;
    }
    partial void OnCurrentPageChanged(AppPage value)
    {
        foreach (var section in sections)
            if (Array.IndexOf(section.Pages, value) is >= 0 and var index)
            {
                SelectTab(section, index);
                break;
            }
        SetSelection([]); Selected = null;
        Search = pageSearches[(int)value];
        RefreshItems();
        foreach (string property in PageProperties) OnPropertyChanged(property);
        RefreshCommands();
        if (IsBackups) ReadBackups();
        ViewChanged?.Invoke();
        changingView = false;
        RefreshSockets();
        if (IsSkills && Skills is null && document is not null) _ = LoadSkillsAsync();
        if (IsCollection && collectionStale && document is not null) { Collection = document.ReadCollection(); collectionStale = false; }
    }
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string status = Tr.Text("Open a save file. Ctrl+O");
    [ObservableProperty] private string search = "";
    private string searchQuery = "";
    public bool WorkerLimitUnlocked => SettingsStore.Current.WorkerLimitUnlocked;
    public bool UniqueCompanionsUnlocked => SettingsStore.Current.UniqueCompanionsUnlocked;
    public bool ResidentLimitsUnlocked => SettingsStore.Current.ResidentLimitsUnlocked;
    public bool BagLimitsUnlocked => SettingsStore.Current.BagLimitsUnlocked;
    public bool CanEditSelection => !Busy;
    public MainViewModel(SaveDocument? document = null)
    {
        sections = [itemTabs, characterTabs, journalTabs, mapTabs, npcTabs, housingTabs, miscTabs];
        this.document = document;
        knownBags = StorageFilters.Where(f => f.Bag is not null).Select(f => f.Bag!.Value).ToHashSet();
        storage = StorageFilters[0];
        owner = OwnerFilters[0];
        itemsView = CollectionViewSource.GetDefaultView(Array.Empty<ItemRow>());
        if (document is not null) { Refresh(); Status = Tr.Format("items.loaded", ("count", document.Items.Count.ToString("N0"))); }
    }

    private bool CanWork() => !Busy;
    private bool CanSave() => !Busy && document is not null;
    private bool CanUndo() => !Busy && document?.CanUndo == true;
    partial void OnBusyChanged(bool value) { RefreshCommands(); OnPropertyChanged(nameof(CanEditSelection)); OnPropertyChanged(nameof(HasUnsavedChanges)); }
    private static void Notify(params ReadOnlySpan<IRelayCommand> commands)
    {
        foreach (var command in commands) command.NotifyCanExecuteChanged();
    }
    partial void RefreshUpdateCommands();
    private void RefreshCommands()
    {
        RefreshUpdateCommands();
        RefreshBackupCommands();
        NotifySelectionCommands();
        Notify(OpenCommand, SaveCommand, ReloadCommand, RevertCommand, UndoCommand, RedoCommand, SetSocketsCommand, UnlockSocketsCommand, SyncGameDataCommand,
            LoadSkillsCommand, LoadKnowledgeCommand, LoadChallengesCommand, LoadQuestJournalCommand, LoadFishingCommand, LoadMapCommand, RevealMapCommand,
            LoadCompanionsCommand, LoadFriendshipCommand, LoadShopsCommand, LoadHousingCommand, LoadFurnitureCommand, LoadClockCommand, LoadCollectionCommand);
    }

    public async Task<bool> ConfirmLeaveAsync()
    {
        if (Busy) return false;
        if (document?.IsDirty != true) return true;
        var reply = ThemedMessageBox.Show(Tr.Text("ui.unsaved_prompt"), Tr.Text("ui.unsaved_title"), MessageBoxButton.YesNoCancel,
            MessageBoxResult.Cancel, new() { [MessageBoxResult.Yes] = "Save", [MessageBoxResult.No] = "Discard", [MessageBoxResult.Cancel] = "Cancel" });
        if (reply == MessageBoxResult.Yes) { await SaveAsync(); return document?.IsDirty != true; }
        return reply == MessageBoxResult.No;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Reload() { socketTarget = null; Refresh(); ReadBackups(); }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private void Open() => new SlotsWindow(this).ShowDialog();
    [RelayCommand(CanExecute = nameof(CanRevert))]
    private async Task RevertAsync()
    {
        if (ThemedMessageBox.Show(Tr.Text("ui.revert_prompt"), Tr.Text("ui.revert_changes"), MessageBoxButton.OKCancel, MessageBoxResult.Cancel,
            new() { [MessageBoxResult.OK] = "Discard" }) == MessageBoxResult.OK)
            await LoadFileAsync(document!.SourcePath);
    }
    private bool CanRevert() => HasUnsavedChanges;
    public Task<bool> TryLoadFileAsync(string path) => LoadAsync(path, true);
    internal Task<bool> TryLoadFileAsync(SaveDocument.Preview preview) => LoadAsync(preview.SourcePath, true, preview);
    public Task LoadFileAsync(string path, bool createPristine = false) => LoadAsync(path, createPristine);

    private async Task<bool> LoadAsync(string path, bool createPristine, SaveDocument.Preview? preview = null)
    {
        bool succeeded = false;
        await RunAsync(Tr.Text("Validating the save and reading inventory…"), async () =>
        {
            var loaded = await Task.Run(() => preview?.Open() ?? SaveDocument.Open(path));
            document = loaded;
            savedInSession = false; succeeded = true;
            Search = "";
            Storage = StorageFilters[0]; Owner = OwnerFilters[0];
            Refresh(resetSelection: true);
            Status = Tr.Format("items.loaded", ("count", document.Items.Count.ToString("N0"))) + await ReadPagesAsync(loaded);
            if (createPristine)
            {
                try
                {
                    await Task.Run(() => SaveBackups.Pristine(path, appDirectory: AppContext.BaseDirectory));
                    if (SettingsStore.Current.MirrorLocalBackups)
                        Status += await Task.Run(() => SecondaryBackup(() => SaveBackups.MirrorPristine(path, AppContext.BaseDirectory)));
                }
                catch (Exception error) when (error.IsFileError()) { Status += Tr.Text(" PRISTINE backup failed: ") + ErrorCodes.Describe(error); }
            }
            ReadBackups();
            if (loaded.DamagedRows > 0) ThemedMessageBox.Show(Tr.Format("ui.doctor_loaded", ("count", loaded.DamagedRows.ToString("N0"))), Tr.Text("ui.doctor"), MessageBoxButton.OK);
        });
        return succeeded;
    }

    /// <summary>One unreadable section does not block the rest; the result lists the failures.</summary>
    private async Task<string> ReadPagesAsync(SaveDocument loaded)
    {
        var failed = new List<string>();
        T? Page<T>(string name, Func<T> read) where T : class
        {
            try { return read(); }
            catch (Exception error) when (error is not OutOfMemoryException) { failed.Add(name + ": " + ErrorCodes.Describe(error)); return null; }
        }
        var pages = await Task.Run(() =>
        {
            var shared = new SaveDocument.SharedReads();
            var challenges = Page("challenges", loaded.ReadChallenges);
            return (Skills: Page("skills", loaded.ReadSkills), Knowledge: Page("knowledge", loaded.ReadKnowledge), Records: Page("knowledge", loaded.ReadLearnRecords),
                Challenges: challenges, Quests: Page("quests", loaded.ReadQuestJournal), Fishing: Page("fishing", loaded.ReadFishing), Map: Page("map", () => loaded.ReadMap(challenges)),
                Companions: Page("companions", loaded.ReadCompanions), Friendship: Page("npc", loaded.ReadFriendship),
                Shops: Page("shops", () => loaded.ReadShops(shared)), Housing: Page("housing", () => loaded.ReadHousing(shared)), Clock: Page("time", loaded.ReadFieldTime), Collection: Page("collection", loaded.ReadCollection),
                Furniture: Page("furniture", loaded.ReadFurniture));
        });
        // The knowledge page reads the learn-from records when Knowledge changes, so they are set first.
        LearnRecords = pages.Records ?? new Dictionary<uint, uint>();
        collectionStale = false;
        (Skills, Knowledge, Challenges, QuestJournal, Fishing, Map, Companions, Friendship, Shops, Housing, Clock, Collection, Furniture) =
            (pages.Skills, pages.Knowledge, pages.Challenges, pages.Quests, pages.Fishing, pages.Map, pages.Companions, pages.Friendship, pages.Shops, pages.Housing, pages.Clock, pages.Collection, pages.Furniture);
        return failed.Count > 0 ? " " + string.Join(" · ", failed) : "";
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync() => await SavePathAsync(document!.SourcePath);

    public bool CanSyncGameData() => !Busy && gameFolder.Length > 0;
    [RelayCommand(CanExecute = nameof(CanSyncGameData))]
    private Task SyncGameDataAsync() => SyncAsync(showFailure: true);
    private Task SyncAsync(bool showFailure) => RunAsync(Tr.Text("sync.metadata"), () => Sync(gameFolder, text => Status = text, this), showFailure);
    public async Task CheckGameDataAsync()
    {
        if (!CatalogFiles.Synced || !CanSyncGameData()) return;
        string game = gameFolder;
        bool current;
        try { current = await Task.Run(() => GameDataSync.IsCurrent(game, CatalogFiles.Resources, CatalogFiles.Cache)); }
        catch (Exception error) when (error is not OutOfMemoryException) { return; }
        // A game patch this release cannot read would otherwise stop every start with the same error.
        if (!current) await SyncAsync(showFailure: false);
    }
    // Call on the UI thread.
    internal static async Task Sync(string folder, Action<string> report, MainViewModel? model)
    {
        var progress = new Progress<SyncProgress>(p => report(Tr.Format(p.Stage, ("current", p.Completed.ToString("N0")), ("total", p.Total.ToString("N0")))));
        var result = await Task.Run(() => GameDataSync.Run(folder, CatalogFiles.Resources, CatalogFiles.Cache, progress));
        try { CatalogFiles.Reload(); }
        finally { model?.RefreshLanguage(); }
        report(Tr.Format("sync.result", ("items", result.Items), ("images", result.Images), ("missing", result.Unresolved), ("seconds", result.Seconds.ToString("F1"))));
    }

    private Task LoadPageAsync<T>(Func<SaveDocument, T> read, Action<T> publish, string message = "ui.load_data") =>
        RunAsync(Tr.Text(message), async () =>
        {
            var current = document!;
            var result = await Task.Run(() => read(current));
            if (document != current) return;
            publish(result);
            Status = "";
        });

    private static T? ReadFile<T>(Func<string, T> read, string path, string unreadable, out string problem) where T : class
    {
        problem = "";
        try { return read(path); }
        catch (Exception error) when (error.IsFileError() || error is InvalidDataException)
        {
            problem = Tr.Format(unreadable, ("reason", error is InvalidDataException ? Tr.Text(error.Message) : ErrorCodes.Describe(error)));
            return null;
        }
    }

    private async Task RunAsync(string message, Func<Task> action, bool showFailure = true)
    {
        if (Busy) return;
        Busy = true; Status = message;
        var owner = Application.Current?.Dispatcher.CheckAccess() == true
            ? Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(w => w.DataContext == this && w.IsVisible && w.Left > -5000) : null;
        ProgressWindow? progress = null;
        try
        {
            if (owner is not null) { progress = new ProgressWindow(Ui.Owner ?? owner, this); progress.Show(); }
            await action();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            progress?.Finish();
            progress = null;
            Status = Tr.Text("Operation failed: ") + ErrorCodes.Describe(error);
            if (showFailure) ThemedMessageBox.Show(Status, "CDSE", MessageBoxButton.OK);
        }
        finally
        {
            try { progress?.Finish(); }
            finally { Busy = false; }
        }
    }

    private void Refresh(bool resetSelection = false, bool collectionChanged = true)
    {
        if (resetSelection) { Skills = null; Knowledge = null; Challenges = null; QuestJournal = null; Fishing = null; Map = null; Companions = null; Friendship = null; Shops = null; Housing = null; Clock = null; Collection = null; Furniture = null; }
        if (resetSelection) collectionStale = false;
        else if (collectionChanged && Collection is not null && document is not null)
        {
            if (IsCollection) { Collection = document.ReadCollection(); collectionStale = false; }
            else collectionStale = true;
        }
        changingView = true;
        if (resetSelection) socketTarget = null;
        if (resetSelection) ViewReset?.Invoke(); else ViewChanging?.Invoke();
        var selectedIdentity = resetSelection ? null : Selected;
        SetSelection([]);
        releasable = null;
        ItemRow[] rows = [];
        int[] storageCounts = new int[StorageFilters.Count], ownerCounts = new int[OwnerFilters.Count];
        if (document is not null)
        {
            var catalog = ItemCatalog.Shared;
            rows = document.Items.OrderBy(i => i.RecordOffset).Select(i => new ItemRow(i, catalog.Name(i.Key), catalog.Category(i.Key), catalog.InternalName(i.Key))).ToArray();
            foreach (var item in document.Items)
            {
                for (int i = 0; i < StorageFilters.Count; i++)
                    if (MatchesStorage(item, StorageFilters[i], catalog)) storageCounts[i]++;
                if (IsGear(item))
                    for (int i = 0; i < OwnerFilters.Count; i++)
                        if (MatchesStorage(item, OwnerFilters[i], catalog)) ownerCounts[i]++;
            }
        }
        for (int i = 0; i < StorageFilters.Count; i++) StorageFilters[i].Count = storageCounts[i];
        for (int i = 0; i < OwnerFilters.Count; i++) OwnerFilters[i].Count = ownerCounts[i];
        ItemsView = CollectionViewSource.GetDefaultView(rows);
        ItemsView.Filter = row => row is ItemRow item && MatchesPage(item.Item) &&
            (searchQuery.Length == 0 || item.Name.Contains(searchQuery, StringComparison.OrdinalIgnoreCase) || item.Item.Key.ToString().Contains(searchQuery) || item.Category.Contains(searchQuery, StringComparison.OrdinalIgnoreCase) || item.InternalName.Contains(searchQuery, StringComparison.OrdinalIgnoreCase) || (IsRepurchase ? "Sold to Vendor" : item.Item.Source == ItemSource.Vendor ? "" : item.OwnerText).Contains(searchQuery, StringComparison.OrdinalIgnoreCase));
        Selected = rows.FirstOrDefault(r => r.Identity == selectedIdentity?.Identity && ItemsView.Contains(r));
        OnPropertyChanged(nameof(CountText)); RefreshCommands();
        RefreshAppearance();
        RefreshHistory();
        ViewChanged?.Invoke();
        changingView = false;
        RefreshSockets();
    }
    public void RefreshAppearance(bool settingsChanged = false)
    {
        if (settingsChanged) { gameFolder = DetectDlc(SaveLocations.GameFolder(SettingsStore.Current)); SyncGameDataCommand.NotifyCanExecuteChanged(); }
        foreach (string property in new[] { nameof(LoadedPath), nameof(HasDocument), nameof(HasUnsavedChanges), nameof(FileName), nameof(TitleBarText), nameof(FileState), nameof(FileTone), nameof(SaveFolderText), nameof(GameFolderText), nameof(ItemHelpTopic) }) OnPropertyChanged(property);
        if (!settingsChanged) return;
        foreach (string limit in new[] { nameof(QuestRecoveryUnlocked), nameof(WorkerLimitUnlocked), nameof(UniqueCompanionsUnlocked), nameof(ResidentLimitsUnlocked), nameof(BagLimitsUnlocked), nameof(QuantityHint) }) OnPropertyChanged(limit);
        SetQuantityCommand.NotifyCanExecuteChanged();
    }
    public void RefreshLanguage()
    {
        foreach (var filter in StorageFilters.Concat(OwnerFilters)) filter.RefreshLanguage();
        foreach (var row in SocketRows) row.RefreshLanguage();
        SocketInfo = socketTarget is null ? Tr.Text("Select one item to edit sockets.") : SocketText(socketTarget, !ReferenceEquals(socketTarget, Selected?.Item));
        string? backupPath = SelectedBackup?.Path;
        Backups = Backups.Select(b => b with { }).ToArray();
        SelectedBackup = Backups.FirstOrDefault(b => b.Path == backupPath);
        OnPropertyChanged(nameof(BackupCount));
        Refresh(collectionChanged: false);
        if (!Busy) Status = FileState;
        foreach (string property in new[] { nameof(Knowledge), nameof(Challenges), nameof(QuestJournal), nameof(Fishing), nameof(Collection), nameof(Map), nameof(Companions), nameof(Friendship), nameof(Skills), nameof(Shops), nameof(Housing), nameof(Clock), nameof(Furniture) }) OnPropertyChanged(property);
        LanguageChanged?.Invoke();
    }
}
