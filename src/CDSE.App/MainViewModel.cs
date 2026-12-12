using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed record ItemRow(InventoryItem Item, string Name, string Category = "", string InternalName = "")
{
    public (ItemSource, ulong, uint, ushort, ulong, ushort, ushort, string) Identity =>
        (Item.Source, Item.Number, Item.Key, Item.Bag, Item.OwnerNumber, Item.Slot, Item.StoreKey, Item.OwnerSlot);
    public string SocketText => Item.Sockets.Error is null && ItemRules.Sockets(Item.Key) > 0 ? $"{Item.Sockets.Slots.Count(s => s.Key != 0)} / {Item.Sockets.Unlocked} / {ItemRules.Sockets(Item.Key)}" : "—";
    public string EnchantText => Item.EnchantLevel is ushort level ? $"+{level} / {(Item.MaxEnchant < 0 ? "?" : Item.MaxEnchant.ToString())}" : "—";
    public string EnchantValue => Item.EnchantLevel is ushort level ? $"+{level}" : "-";
    public string OwnerText => ItemCatalog.Shared.Owner(Item);
    public string VendorName => ItemCatalog.Shared.Store(Item.StoreKey);
    public string CategoryHint => ItemCatalog.Shared.CategoryHint(Item.Key);
    public System.Windows.Media.Imaging.BitmapSource? Icon => ItemImages.Get(Item.Key, 32);
    public System.Windows.Media.Imaging.BitmapSource? DetailImage => ItemImages.Get(Item.Key, 180);
    public string Stats => ItemCatalog.Shared.Stats(Item);
    public string Description => ItemCatalog.Shared.Description(Item.Key);
    public string BagName => Item.Source == ItemSource.Equipment ? Tr.Text("Equipment Window")
        : Item.Source == ItemSource.Vendor ? Tr.Text("Vendor") + " · " + ItemCatalog.Shared.Store(Item.StoreKey) : Item.Source == ItemSource.Mercenary ? Tr.Text("Mercenary") : Item.Bag switch
    {
        1 => Tr.Text("Money"), 2 => Tr.Text("tab.inventory"), 4 => Tr.Text("Special Items"), 5 => Tr.Text("quest.type_quest"), 8 => Tr.Text("Personal Storage"), 9 => Tr.Text("Trade Storage"), 10 => Tr.Text("Bank"),
        13 => Tr.Text("Kuku Pot"), 14 => Tr.Text("Default Equipment"), 15 => Tr.Text("Wardrobe"), 16 => Tr.Text("Food Storage"), 18 => Tr.Text("Collectibles Storage"),
        19 => Tr.Text("Gathering Storage"), 20 => Tr.Text("Bird Feeder"), _ => Tr.Format("port.bag", ("id", Item.Bag))
    };
}

public partial class StorageFilter(string name, ushort? Bag = null, bool Other = false, ItemSource? Source = null, uint? Owner = null, bool Currency = false) : ObservableObject
{
    public string Name => Tr.Text(name);
    public void RefreshLanguage() => OnPropertyChanged(nameof(Label));
    public ushort? Bag { get; } = Bag;
    public bool Other { get; } = Other;
    public ItemSource? Source { get; } = Source;
    public uint? Owner { get; } = Owner;
    public bool Currency { get; } = Currency;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Label))] private int count;
    public string Label => $"{Name} ({Count:N0})";
}
public enum AppPage { Inventory, Repurchase, Equipment, Backups, Skills, Knowledge, Challenges, Fishing, Map, Companions, Friendship, Database, Pets, Management, FieldTime, Collection, MapFragments, MapEnvironment, Doctor, Housing, Dyes, Furniture, Pond, Insects, MainQuests, FactionQuests }
public static class AppPages
{
    /// <summary>Every page in View menu order: its title key, which is also its help topic, and the name of its help text.</summary>
    public static readonly (AppPage Page, string Title, string Help)[] All =
    [
        (AppPage.Inventory, "tab.inventory", "inventory"), (AppPage.Repurchase, "tab.repurchase", "repurchase"), (AppPage.Collection, "collection.title", "collection"), (AppPage.Database, "tab.database", "items_db"),
        (AppPage.Equipment, "tab.equipment", "equipment"), (AppPage.Skills, "skills.title", "skills"), (AppPage.Dyes, "dye.title", "dye"),
        (AppPage.Knowledge, "tab.knowledge", "knowledge"), (AppPage.MainQuests, "quest.main_title", "main_quests"), (AppPage.FactionQuests, "quest.faction_title", "faction_quests"),
        (AppPage.Challenges, "Challenges", "challenges"), (AppPage.Fishing, "tab.fishing", "fishing"),
        (AppPage.Map, "map.group_places", "maps"), (AppPage.MapFragments, "map.group_fragments", "maps_fragments"), (AppPage.MapEnvironment, "map.group_environment", "maps_environment"),
        (AppPage.Companions, "companion.title", "companions"), (AppPage.Friendship, "npc.title", "npc"),
        (AppPage.Pets, "companion.pets", "pets"), (AppPage.Housing, "housing.title", "housing"), (AppPage.Management, "management.title", "management"), (AppPage.Furniture, "furniture.title", "furniture"),
        (AppPage.Pond, "pond.title", "pond"), (AppPage.Insects, "insect.title", "insect"),
        (AppPage.FieldTime, "fieldtime.title", "fieldtime"), (AppPage.Doctor, "ui.doctor", "doctor"), (AppPage.Backups, "tab.backup", "backup")
    ];
}

public partial class MainViewModel : ObservableObject
{
    public event Action? ViewChanging;
    public event Action? ViewChanged;
    public event Action? ViewReset;
    // After the pages took the new language; a page that builds its own text once listens for this.
    public event Action? LanguageChanged;
    private SaveDocument? document;
    private bool savedInSession, collectionStale;
    private string gameFolder = DetectDlc(SaveLocations.GameFolder(SettingsStore.Current));
    // Steam installs the DLC folder only for owners; without a known install folder every catalog entry stays visible.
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
    public string ItemHelpTopic => IsInventory ? "tab.inventory" : IsRepurchase ? "tab.repurchase" : "tab.equipment";
    private ItemRow[] selection = [];
    private bool changingView;
    private InventoryItem? socketTarget;
    [ObservableProperty] private SocketRow[] socketRows = [];
    [ObservableProperty] private int[] socketCounts = [];
    [ObservableProperty] private int unlockedSockets;
    public IEnumerable<UnlockChoice> SocketOptions => Enumerable.Range(0, SocketRows.Length + 1).Select(i => new UnlockChoice(i, SocketCounts.Contains(i)));
    public bool HasSocketEditor => SocketRows.Length > 0;
    partial void OnSocketRowsChanged(SocketRow[] value) { OnPropertyChanged(nameof(SocketOptions)); OnPropertyChanged(nameof(SocketPreview)); OnPropertyChanged(nameof(HasSocketEditor)); }
    partial void OnSocketCountsChanged(int[] value) => OnPropertyChanged(nameof(SocketOptions));
    [ObservableProperty] private AppPage currentPage;
    // The first tab is the navigation entry. Each window remembers its own selection.
    private sealed class Section(string property, params AppPage[] pages)
    {
        public string Property => property;
        public AppPage[] Pages => pages;
        public int Index;
    }

    private readonly Section itemTabs = new(nameof(ItemPageIndex), AppPage.Inventory, AppPage.Repurchase, AppPage.Collection, AppPage.Database);
    private readonly Section characterTabs = new(nameof(CharacterPageIndex), AppPage.Equipment, AppPage.Skills, AppPage.Dyes);
    private readonly Section journalTabs = new(nameof(JournalPageIndex), AppPage.Knowledge, AppPage.MainQuests, AppPage.FactionQuests, AppPage.Challenges, AppPage.Fishing);
    private readonly Section mapTabs = new(nameof(MapPageIndex), AppPage.Map, AppPage.MapFragments, AppPage.MapEnvironment);
    private readonly Section npcTabs = new(nameof(NpcPageIndex), AppPage.Companions, AppPage.Friendship);
    private readonly Section lifeTabs = new(nameof(LifePageIndex), AppPage.Housing, AppPage.Management, AppPage.Furniture, AppPage.Pond, AppPage.Insects);
    private readonly Section miscTabs = new(nameof(MiscPageIndex), AppPage.FieldTime, AppPage.Doctor);
    private readonly Section[] sections;

    public bool IsItems => itemTabs.Pages.Contains(CurrentPage);
    public bool IsCharacter => characterTabs.Pages.Contains(CurrentPage);
    public bool IsJournal => journalTabs.Pages.Contains(CurrentPage);
    public bool IsMap => mapTabs.Pages.Contains(CurrentPage);
    public bool IsNpc => npcTabs.Pages.Contains(CurrentPage);
    public bool IsLife => lifeTabs.Pages.Contains(CurrentPage);
    public bool IsMisc => miscTabs.Pages.Contains(CurrentPage);
    public int ItemPageIndex { get => itemTabs.Index; set => SelectTab(itemTabs, value); }
    public int CharacterPageIndex { get => characterTabs.Index; set => SelectTab(characterTabs, value); }
    public int JournalPageIndex { get => journalTabs.Index; set => SelectTab(journalTabs, value); }
    public int MapPageIndex { get => mapTabs.Index; set => SelectTab(mapTabs, value); }
    public int NpcPageIndex { get => npcTabs.Index; set => SelectTab(npcTabs, value); }
    public int LifePageIndex { get => lifeTabs.Index; set => SelectTab(lifeTabs, value); }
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

    // What a page switch changes: every IsX page test, so a new page needs no entry here, and the captions that follow the page.
    private static readonly string[] PageProperties = typeof(MainViewModel).GetProperties()
        .Where(p => p.PropertyType == typeof(bool) && p.Name.StartsWith("Is", StringComparison.Ordinal)).Select(p => p.Name)
        .Concat([nameof(HasQuantityEditor), nameof(CountText), nameof(Detail)]).ToArray();
    private readonly string[] pageSearches = Enumerable.Repeat("", AppPages.All.Length).ToArray();
    public bool IsDyes => CurrentPage == AppPage.Dyes;
    public bool IsDatabase => CurrentPage == AppPage.Database;
    public bool IsItemEditor => IsInventory || IsRepurchase || IsEquipment;
    public bool IsInventory => CurrentPage == AppPage.Inventory;
    public bool IsRepurchase => CurrentPage == AppPage.Repurchase;
    public bool IsEquipment => CurrentPage == AppPage.Equipment;
    public bool HasQuantityEditor => IsInventory || IsRepurchase;
    public ItemRow? Detail => HasQuantityEditor && selection.Length == 1 ? selection[0] : null;
    public string SocketPreview => string.Join(" ", Enumerable.Range(0, SocketRows.Length).Select(i => i < UnlockedSockets ? "●" : "○")) + $"  {UnlockedSockets} / {SocketRows.Length}";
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
        // Listing backups is a quick directory read; keep the progress window and status for the explicit refresh button.
        if (IsBackups) ReadBackups();
        ViewChanged?.Invoke();
        changingView = false;
        RefreshSockets();
        if (IsSkills && Skills is null && document is not null) _ = LoadSkillsAsync();
        if (IsCollection && collectionStale && document is not null) { Collection = document.ReadCollection(); collectionStale = false; }
    }
    [ObservableProperty] private string socketInfo = Tr.Text("Select one item to edit sockets.");
    public IReadOnlyList<StorageFilter> StorageFilters { get; } = [
        new("map.all"), new("Equipment Window", Source: ItemSource.Equipment), new("tab.inventory", 2), new("quest.type_quest", 5), new("Personal Storage", 8), new("Wardrobe", 15),
        new("Special Items", 4), new("Collectibles Storage", 18), new("Gathering Storage", 19), new("Food Storage", 16),
        new("Bank", 10), new("Money", 1, Currency: true), new("Mercenary", Source: ItemSource.Mercenary), new("Other", Other: true)];
    // Damiane and Oongka carry their gear as mercenaries 4 and 6.
    public IReadOnlyList<StorageFilter> OwnerFilters { get; } = [new("map.all"), new("skills.character.0", Source: ItemSource.Equipment),
        new("skills.character.1", Source: ItemSource.Mercenary, Owner: 6), new("skills.character.2", Source: ItemSource.Mercenary, Owner: 4),
        new("equipment.inventory_storage", Source: ItemSource.Inventory)];
    [ObservableProperty] private StorageFilter owner;
    [ObservableProperty] private StorageFilter storage;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string status = Tr.Text("Open a save file. Ctrl+O");
    [ObservableProperty] private string search = "";
    private string searchQuery = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(QuantityHint))] private string quantityText = "1";
    partial void OnQuantityTextChanged(string value) => ApplyCommand.NotifyCanExecuteChanged();
    internal static ulong? Quantity(string text) => ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ulong value) && value is > 0 and <= SaveDocument.MaxQuantity ? value : null;
    /// <summary>What the quantity typed does in the game, or why it cannot be set.</summary>
    public string QuantityHint
    {
        get
        {
            var items = SelectedItems();
            if (document is null || items.Length == 0) return "";
            if (Quantity(QuantityText) is not ulong value) return Tr.Text("Enter a whole quantity from 1 to 999,999,999.");
            var effects = items.ToLookup(i => SaveDocument.EffectOf(i, value));
            int split = effects[QuantityEffect.Split].Count();
            string space = split == 0 ? "" : "\n" + string.Join("\n", effects[QuantityEffect.Split].GroupBy(SaveDocument.CopyBag).Select(g => SpaceText(document.BagSpace(g.Key), g.Count() * (decimal)(value - 1), BagLimitsUnlocked)));
            if (items.Length > 1)
                return Tr.Format("quantity.several", ("set", effects[QuantityEffect.Set].Count().ToString("N0")), ("split", split.ToString("N0")), ("refused", effects[QuantityEffect.Refused].Count().ToString("N0"))) + space;
            var item = items[0];
            ulong stack = ItemRules.Stack(item.Key);
            return !item.CanEditQuantity ? Tr.Text("quantity.fixed") : effects[QuantityEffect.Refused].Any() ? Tr.Text("quantity.single")
                : split > 0 ? Tr.Format("quantity.split", ("count", value.ToString("N0"))) + (item.Source == ItemSource.Equipment ? " " + Tr.Text("quantity.split_worn") : "") + space
                : stack > 1 ? Tr.Format("quantity.stack", ("max", stack.ToString("N0")), ("slots", SaveDocument.SlotsFor(item.Key, value).ToString("N0"))) : "";
        }
    }
    /// <summary>The bag's free slots and what an edit takes; past the game's slots it says whether Limit Unlock lets it through.</summary>
    internal static string SpaceText((decimal Used, int Total) space, decimal more, bool allowOverLimit = false) => Tr.Format("quantity.space", ("free", Math.Max(0, space.Total - space.Used).ToString("N0")), ("more", more.ToString("N0")))
        + (space.Used + more > space.Total ? " " + Tr.Text(allowOverLimit && space.Used + more <= ushort.MaxValue ? "quantity.over_space" : "quantity.no_space") : "");
    // What the quantity can be set on. Copies that do not fit their bag hold back the whole edit, so the button stays off.
    private InventoryItem[] QuantityTargets()
    {
        if (document is null || Quantity(QuantityText) is not ulong value) return [];
        var targets = SelectedItems().Where(i => SaveDocument.EffectOf(i, value) != QuantityEffect.Refused).ToArray();
        return targets.Where(i => SaveDocument.EffectOf(i, value) == QuantityEffect.Split).GroupBy(SaveDocument.CopyBag)
            .All(g => document.BagSpace(g.Key) is var space && space.Used + (decimal)g.Count() * (value - 1) <= (BagLimitsUnlocked ? ushort.MaxValue : space.Total)) ? targets : [];
    }
    /// <summary>Limit Unlock and its switch for each limit are both on; Settings raises these when applied.</summary>
    public bool WorkerLimitUnlocked => SettingsStore.Current.WorkerLimitUnlocked;
    public bool UniqueCompanionsUnlocked => SettingsStore.Current.UniqueCompanionsUnlocked;
    public bool ResidentLimitsUnlocked => SettingsStore.Current.ResidentLimitsUnlocked;
    public bool BagLimitsUnlocked => SettingsStore.Current.BagLimitsUnlocked;
    [ObservableProperty] private ushort enchantLevel = 1;
    public IReadOnlyList<ushort> EnchantLevels { get; } = Enumerable.Range(1, 10).Select(i => (ushort)i).ToArray();
    [ObservableProperty] private ItemRow? selected;
    [ObservableProperty] private ICollectionView itemsView;
    private readonly HashSet<ushort> knownBags;
    public bool CanEditSelection => !Busy;
    public string CountText
    {
        get
        {
            if (document is null) return "";
            var items = document.Items.Where(MatchesPage).ToArray();
            string count = Tr.Count(items.Length, ItemsView.Cast<object>().Count());
            if (!IsInventory || Storage.Bag is null) return count;
            return count + Tr.Format("port.slots", ("count", items.Sum(SaveDocument.RowSlots).ToString("N0")));
        }
    }
    public string SelectionTitle => selection.Length == 1 ? selection[0].Name : selection.Length == 0 ? Tr.Text("ui.select_item") : SelectionText;
    // Shown only while some of the selection has no stored enchant value, which the editor cannot set.
    public string EnchantHint => selection.Count(r => r.Item.EnchantLevel.HasValue) is var eligible && eligible == selection.Length ? ""
        : Tr.Format("equipment.enchant_hint", ("eligible", eligible), ("total", selection.Length));
    public string SelectionText => Tr.Format("port.selected", ("count", selection.Length.ToString("N0"))) + (selection.Any(r => !r.Item.CanEditQuantity)
        ? Tr.Format("port.restricted", ("count", selection.Count(r => !r.Item.CanEditQuantity).ToString("N0"))) : "");

    public MainViewModel(SaveDocument? document = null)
    {
        sections = [itemTabs, characterTabs, journalTabs, mapTabs, npcTabs, lifeTabs, miscTabs];
        this.document = document;
        knownBags = StorageFilters.Where(f => f.Bag is not null).Select(f => f.Bag!.Value).ToHashSet();
        storage = StorageFilters[0];
        owner = OwnerFilters[0];
        itemsView = CollectionViewSource.GetDefaultView(Array.Empty<ItemRow>());
        if (document is not null) { Refresh(); Status = Tr.Format("port.inventory_loaded", ("count", document.Items.Count.ToString("N0"))); }
    }

    private bool CanWork() => !Busy;
    private bool CanSave() => !Busy && document is not null;
    private bool CanUndo() => !Busy && document?.CanUndo == true;
    private bool CanApply() => !Busy && HasQuantityEditor && QuantityTargets().Length > 0;
    private bool CanEnchant() => !Busy && IsEquipment && (selection.Length == 0 ? Selected?.Item.EnchantLevel.HasValue == true : selection.Any(r => r.Item.EnchantLevel.HasValue));
    private bool CanSockets() => !Busy && IsEquipment && socketTarget is not null && SocketRows.Any(r => r.IsEditable);
    private bool CanSwap() => !Busy && IsRepurchase && SelectedItems() is { Length: > 0 } items && items.All(i => i.Source == ItemSource.Vendor);
    private bool CanDelete() => !Busy && IsInventory && SelectedItems().Any(i => i.CanEditQuantity);
    // Collection documents stuck in the quest bag as important items (see SaveDocument.ReleaseQuestItems).
    // Read when a quest-bag item is first selected after an edit, not on every edit: it parses the whole inventory block.
    private IReadOnlySet<uint>? releasable;
    private InventoryItem[] Releasable()
    {
        var quest = SelectedItems().Where(SaveDocument.InQuestBag).ToArray();
        if (quest.Length == 0) return [];
        // CanExecute must not throw; an unreadable list only disables the button, and ReleaseQuestItems checks again.
        try { releasable ??= document?.ReleasableKeys() ?? new HashSet<uint>(); }
        catch (InvalidDataException) { releasable = new HashSet<uint>(); }
        return quest.Where(i => releasable.Contains(i.Key)).DistinctBy(i => i.Key).ToArray();
    }
    private bool CanRelease() => !Busy && IsInventory && Releasable().Length > 0;
    private bool CanUnlockSockets() => !Busy && IsEquipment && socketTarget is not null && SocketCounts.Contains(UnlockedSockets);
    partial void OnUnlockedSocketsChanged(int value) { UnlockSocketsCommand.NotifyCanExecuteChanged(); OnPropertyChanged(nameof(SocketPreview)); }
    partial void OnBusyChanged(bool value) { RefreshCommands(); OnPropertyChanged(nameof(CanEditSelection)); OnPropertyChanged(nameof(HasUnsavedChanges)); }
    partial void OnSelectedChanged(ItemRow? value)
    {
        if (value is not null) QuantityText = value.Item.Quantity.ToString(CultureInfo.InvariantCulture);
        if (value?.Item.EnchantLevel is ushort level) EnchantLevel = (ushort)Math.Clamp((int)level, 1, 10);
        EnchantCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(QuantityHint));
        ApplyCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged(); ReleaseCommand.NotifyCanExecuteChanged();
        RefreshSockets();
        SwapCommand.NotifyCanExecuteChanged();
    }
    partial void OnSearchChanged(string value) { searchQuery = value.Trim(); RefreshFilter(); }
    partial void OnStorageChanged(StorageFilter value) => RefreshFilter();
    partial void OnOwnerChanged(StorageFilter value) => RefreshFilter();
    private void RefreshFilter()
    {
        // A page switch refreshes the table once the page is set.
        bool switching = changingView;
        bool preserve = IsEquipment && !changingView;
        if (preserve) { changingView = true; ViewChanging?.Invoke(); }
        if (!changingView && !IsEquipment) { Selected = null; SetSelection([]); }
        if (!switching) RefreshItems();
        if (preserve) { ViewChanged?.Invoke(); changingView = false; RefreshSockets(); }
        OnPropertyChanged(nameof(CountText));
    }
    // Only the item pages show the table. WPF lays out a hidden table again with its last size, so a refresh there would rebuild
    // its rows on every page switch; the other pages leave it until an item page shows it.
    private void RefreshItems() { if (IsItemEditor) ItemsView.Refresh(); }
    public void SetSelection(IEnumerable<ItemRow> rows)
    {
        selection = rows.ToArray();
        OnPropertyChanged(nameof(SelectionText)); OnPropertyChanged(nameof(SelectionTitle));
        OnPropertyChanged(nameof(EnchantHint)); OnPropertyChanged(nameof(QuantityHint));
        OnPropertyChanged(nameof(Detail));
        ApplyCommand.NotifyCanExecuteChanged(); DeleteCommand.NotifyCanExecuteChanged(); ReleaseCommand.NotifyCanExecuteChanged();
        EnchantCommand.NotifyCanExecuteChanged();
        RefreshSockets();
        SwapCommand.NotifyCanExecuteChanged();
    }
    partial void RefreshUpdateCommands();
    private void RefreshCommands()
    {
        RefreshUpdateCommands();
        RevertCommand.NotifyCanExecuteChanged();
        LoadSkillsCommand.NotifyCanExecuteChanged();
        LoadKnowledgeCommand.NotifyCanExecuteChanged();
        LoadChallengesCommand.NotifyCanExecuteChanged(); LoadQuestJournalCommand.NotifyCanExecuteChanged();
        LoadFishingCommand.NotifyCanExecuteChanged();
        LoadMapCommand.NotifyCanExecuteChanged(); LoadCompanionsCommand.NotifyCanExecuteChanged(); LoadFriendshipCommand.NotifyCanExecuteChanged(); RevealMapCommand.NotifyCanExecuteChanged();
        LoadManagementCommand.NotifyCanExecuteChanged(); LoadHousingCommand.NotifyCanExecuteChanged(); LoadFurnitureCommand.NotifyCanExecuteChanged(); LoadClockCommand.NotifyCanExecuteChanged();
        LoadCollectionCommand.NotifyCanExecuteChanged();
        RefreshBackupCommands();
        OpenCommand.NotifyCanExecuteChanged(); SaveCommand.NotifyCanExecuteChanged(); ReloadCommand.NotifyCanExecuteChanged();
        SwapCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged(); RedoCommand.NotifyCanExecuteChanged(); ApplyCommand.NotifyCanExecuteChanged(); DeleteCommand.NotifyCanExecuteChanged(); ReleaseCommand.NotifyCanExecuteChanged();
        EnchantCommand.NotifyCanExecuteChanged();
        SocketsCommand.NotifyCanExecuteChanged();
        UnlockSocketsCommand.NotifyCanExecuteChanged();
        SyncGameDataCommand.NotifyCanExecuteChanged();
    }

    public async Task<bool> ConfirmLeaveAsync()
    {
        if (Busy) return false;
        if (document?.IsDirty != true) return true;
        var reply = ThemedMessageBox.Show(Tr.Text("ui.unsaved_prompt"), Tr.Text("ui.unsaved_title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question,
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
        if (ThemedMessageBox.Show(Tr.Text("ui.revert_prompt"), Tr.Text("ui.revert_changes"), MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel,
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
            Status = Tr.Format("port.inventory_loaded", ("count", document.Items.Count.ToString("N0"))) + await ReadPagesAsync(loaded);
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
            // A damaged slot can crash the game at the title screen even if it is never selected.
            if (loaded.DamagedRows > 0) ThemedMessageBox.Show(Tr.Format("ui.doctor_loaded", ("count", loaded.DamagedRows.ToString("N0"))), Tr.Text("ui.doctor"), MessageBoxButton.OK, MessageBoxImage.Warning);
        });
        return succeeded;
    }

    /// <summary>Reads every page of a newly opened or restored save, so no page is left showing "not loaded" next to ones
    /// that are. Like the original prepare_pages, one unreadable section does not block the rest; the result lists failures.</summary>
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
                Management: Page("management", () => loaded.ReadManagement(shared)), Housing: Page("housing", () => loaded.ReadHousing(shared)), Clock: Page("time", loaded.ReadFieldTime), Collection: Page("collection", loaded.ReadCollection),
                Furniture: Page("furniture", loaded.ReadFurniture));
        });
        // The knowledge page reads the learn-from records when Knowledge changes, so they are set first.
        LearnRecords = pages.Records ?? new Dictionary<uint, uint>();
        collectionStale = false;
        (Skills, Knowledge, Challenges, QuestJournal, Fishing, Map, Companions, Friendship, Management, Housing, Clock, Collection, Furniture) =
            (pages.Skills, pages.Knowledge, pages.Challenges, pages.Quests, pages.Fishing, pages.Map, pages.Companions, pages.Friendship, pages.Management, pages.Housing, pages.Clock, pages.Collection, pages.Furniture);
        return failed.Count > 0 ? " " + string.Join(" · ", failed) : "";
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (Quantity(QuantityText) is not ulong quantity) { Status = Tr.Text("Enter a whole quantity from 1 to 999,999,999."); return; }
        var selectedItems = QuantityTargets();
        int skipped = SelectedItems().Length - selectedItems.Length;
        if (selectedItems.Length == 0) { Status = QuantityHint; return; }
        decimal copies = selectedItems.Count(i => SaveDocument.EffectOf(i, quantity) == QuantityEffect.Split) * (decimal)(quantity - 1);
        uint[] keys = selectedItems.Select(i => i.Key).ToArray();
        await EditAsync(Tr.Text("Validating changes…"), () => Join(Tr.Text("Set Stack"), quantity.ToString("N0")), () => ItemNames(keys), async () =>
        {
            bool allowOverLimit = BagLimitsUnlocked;
            await Task.Run(() => document!.SetQuantity(selectedItems, quantity, allowOverLimit));
            Refresh();
            Status = Tr.Format("port.quantity_applied", ("count", selectedItems.Length.ToString("N0")), ("quantity", quantity.ToString("N0")), ("skipped", skipped.ToString("N0"))) +
                (copies > 0 ? " " + Tr.Format("quantity.copied", ("count", copies.ToString("N0"))) : "");
        });
    }

    private InventoryItem[] SelectedItems() => selection.Length == 0 ? Selected is null ? [] : [Selected.Item] : selection.Select(row => row.Item).ToArray();

    /// <summary>How many of each item the player holds or wears.</summary>
    public Dictionary<uint, ulong> OwnedCounts() => (document?.Items ?? []).Where(i => i.Source is ItemSource.Inventory or ItemSource.Equipment)
        .GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.Aggregate(0UL, (sum, i) => sum + i.Quantity));
    /// <summary>The inventory's slots and how many this addition takes; null without a save.</summary>
    public ((decimal Used, int Total) Space, decimal More)? SpaceToAdd(uint[] keys, ulong quantity) => document is null ? null : (document.BagSpace(), document.SlotsToAdd(keys, quantity));
    public async Task AddItemsAsync(uint[] keys, ulong quantity)
    {
        if (!CanSave() || keys.Length == 0) return;
        await EditAsync(Tr.Text("items.add"), () => Join(Tr.Text("items.add"), quantity.ToString("N0")), () => ItemNames(keys), async () =>
        {
            bool allowOverLimit = BagLimitsUnlocked;
            await Task.Run(() => document!.AddItems(keys, quantity, allowOverLimit));
            Refresh();
            Status = Tr.Format("items.added", ("count", keys.Length.ToString("N0")), ("quantity", quantity.ToString("N0")));
        });
    }

    [RelayCommand(CanExecute = nameof(CanSwap))]
    private async Task SwapAsync()
    {
        var item = SelectedItems()[0];
        var dialog = new ItemSearchWindow(item) { Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) };
        if (dialog.ShowDialog() != true || dialog.SelectedKey is not uint key) return;
        await EditAsync(Tr.Text("Validating items and linked references…"), () => Tr.Text("Swap Selected Item"),
            () => $"{ItemCatalog.Shared.Name(item.Key)} → {ItemCatalog.Shared.Name(key)}", async () =>
        {
            await Task.Run(() => document!.SwapVendorItem(item, key));
            Refresh(); Status = Tr.Text("Sold item replaced. Save the file, then repurchase it in the game.");
        });
    }

    private void RefreshSockets()
    {
        if (changingView || !IsEquipment) return;
        var items = SelectedItems();
        var target = document is not null && items.Length == 1 && document.Items.Contains(items[0])
            ? document.SocketTarget(items[0]) : null;
        if (target is not null && ReferenceEquals(target, socketTarget)) return;
        socketTarget = null; SocketRows = []; SocketCounts = [];
        SocketInfo = Tr.Text("Select one item to edit sockets.");
        if (target is not null)
        {
            var state = target.Sockets;
            int limit = ItemRules.Sockets(target.Key);
            SocketInfo = SocketText(target, !ReferenceEquals(target, items[0]));
            if (state.Error is null && limit > 0 && !state.Slots.Skip(limit).Any(s => s.HasGem))
            {
                SocketRows = Enumerable.Range(0, limit).Select(i => new SocketRow(target.Key, i,
                    i < state.Slots.Count ? state.Slots[i].Key : 0,
                    i < state.Unlocked && i < state.Slots.Count, i >= state.Unlocked)).ToArray();
                socketTarget = target;
                SocketCounts = Enumerable.Range(0, Math.Min(limit, state.Capacity) + 1).ToArray();
                UnlockedSockets = state.Unlocked;
                OnPropertyChanged(nameof(UnlockedSockets));
            }
            else if (state.Error is null) SocketInfo += Tr.Text("\nCannot edit: no supported limit or equipped sockets exceed the limit.");
        }
        SocketsCommand.NotifyCanExecuteChanged();
        UnlockSocketsCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanUnlockSockets))]
    private async Task UnlockSocketsAsync()
    {
        var target = socketTarget!;
        int count = UnlockedSockets;
        await EditAsync(Tr.Text("Validating unlocked sockets and structure…"), () => Join(Tr.Text("Unlocked sockets"), count.ToString()), () => ItemCatalog.Shared.Name(target.Key), async () =>
        {
            await Task.Run(() => document!.SetUnlockedSockets(target, count));
            Refresh(); Status = Tr.Text("Unlocked socket count changed. Save the file to apply.");
        });
    }

    [RelayCommand(CanExecute = nameof(CanSockets))]
    private async Task SocketsAsync()
    {
        var target = socketTarget!;
        uint[] keys = SocketRows.Where(row => row.IsEditable).Select(row => row.SelectedKey).ToArray();
        await EditAsync(Tr.Text("Validating socket structure and changes…"), () => Tr.Text("Apply sockets"), () => ItemCatalog.Shared.Name(target.Key), async () =>
        {
            await Task.Run(() => document!.SetSockets(target, keys));
            Refresh(); Status = Tr.Text("Socket changes validated. Save the file to apply.");
        });
    }

    [RelayCommand(CanExecute = nameof(CanEnchant))]
    private async Task EnchantAsync()
    {
        var selectedItems = SelectedItems();
        ushort level = EnchantLevel;
        int eligible = selectedItems.Count(i => i.EnchantLevel.HasValue);
        uint[] keys = selectedItems.Where(i => i.EnchantLevel.HasValue).Select(i => i.Key).ToArray();
        await EditAsync(Tr.Text("Validating enchant limits and changes…"), () => Join(Tr.Text("Set Enchant"), $"+{level}"), () => ItemNames(keys), async () =>
        {
            await Task.Run(() => document!.SetEnchant(selectedItems, level));
            Refresh();
            Status = Tr.Format("port.enchanted", ("count", eligible.ToString("N0")), ("level", level), ("skipped", (selectedItems.Length - eligible).ToString("N0")));
        });
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        var selectedItems = SelectedItems().Where(i => i.CanEditQuantity).ToArray();
        if (Busy || selectedItems.Length == 0) return;
        int skipped = SelectedItems().Length - selectedItems.Length;
        string names = string.Join("\n", (selection.Length == 0 ? [Selected!] : selection).Where(r => r.Item.CanEditQuantity).Take(10).Select(row => row.Name));
        if (ThemedMessageBox.Show(Tr.Format("port.delete_prompt", ("count", selectedItems.Length.ToString("N0")), ("skipped", skipped.ToString("N0")), ("names", names)),
            Tr.Text("Delete Items"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        uint[] keys = selectedItems.Select(i => i.Key).ToArray();
        await EditAsync(Tr.Text("Validating deletion…"), () => Tr.Text("Delete Item"), () => ItemNames(keys), async () =>
        {
            await Task.Run(() => document!.Delete(selectedItems));
            Refresh(); Status = Tr.Format("port.deleted", ("count", selectedItems.Length.ToString("N0")), ("skipped", skipped.ToString("N0")));
        });
    }

    [RelayCommand(CanExecute = nameof(CanRelease))]
    private async Task ReleaseAsync()
    {
        var items = Releasable();
        string names = string.Join("\n", items.Take(10).Select(i => ItemCatalog.Shared.Name(i.Key)));
        if (ThemedMessageBox.Show(Tr.Format("port.release_prompt", ("count", items.Length.ToString("N0")), ("names", names)),
            Tr.Text("port.release"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        uint[] keys = items.Select(i => i.Key).ToArray();
        await EditAsync("port.release", () => ItemNames(keys), async () =>
        {
            await Task.Run(() => document!.ReleaseQuestItems(items));
            Refresh(); Status = Tr.Format("port.released", ("count", items.Length.ToString("N0")));
        });
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync() => await SavePathAsync(document!.SourcePath);

    public bool CanSyncGameData() => !Busy && gameFolder.Length > 0;
    [RelayCommand(CanExecute = nameof(CanSyncGameData))]
    private Task SyncGameDataAsync() => SyncAsync(showFailure: true);
    private Task SyncAsync(bool showFailure) => RunAsync(Tr.Text("sync.metadata"), () => Sync(gameFolder, text => Status = text, this), showFailure);
    // Runs at startup because a new release or game patch can leave the synced data out of date.
    public async Task CheckGameDataAsync()
    {
        if (!CatalogFiles.Synced || !CanSyncGameData()) return;
        string game = gameFolder;
        bool current;
        try { current = await Task.Run(() => GameDataSync.IsCurrent(game, CatalogFiles.Resources, CatalogFiles.Cache)); }
        // A moved or uninstalled game keeps the data already synced.
        catch (Exception error) when (error is not OutOfMemoryException) { return; }
        // A game patch this release cannot read would otherwise stop every start with the same error.
        if (!current) await SyncAsync(showFailure: false);
    }
    // The Settings window syncs the folder typed there and reports in its own line, so the work itself is shared. Call on the UI thread.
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
            if (showFailure) ThemedMessageBox.Show(Status, "CDSE", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            try { progress?.Finish(); }
            finally { Busy = false; }
        }
    }

    private void Refresh(bool resetSelection = false, bool collectionChanged = true)
    {
        if (resetSelection) { Skills = null; Knowledge = null; Challenges = null; QuestJournal = null; Fishing = null; Map = null; Companions = null; Friendship = null; Management = null; Housing = null; Clock = null; Collection = null; Furniture = null; }
        if (resetSelection) collectionStale = false;
        else if (collectionChanged && Collection is not null && document is not null)
        {
            // Every item or knowledge edit and Undo can change what the box holds; defer reading while another page is shown.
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
        foreach (string property in new[] { nameof(LoadedPath), nameof(HasDocument), nameof(HasUnsavedChanges), nameof(FileName), nameof(TitleBarText), nameof(FileState), nameof(FileTone), nameof(SaveFolderText), nameof(GameFolderText), nameof(ItemHelpTopic),
            nameof(QuestRecoveryUnlocked), nameof(WorkerLimitUnlocked), nameof(UniqueCompanionsUnlocked), nameof(ResidentLimitsUnlocked), nameof(BagLimitsUnlocked) }) OnPropertyChanged(property);
        // A Limit Unlock switch changes what the quantity box allows on the open page.
        if (settingsChanged) { OnPropertyChanged(nameof(QuantityHint)); ApplyCommand.NotifyCanExecuteChanged(); }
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
        // Pages compose their counts and summaries in code, so each one rebuilds from its data in the new language.
        foreach (string property in new[] { nameof(Knowledge), nameof(Challenges), nameof(QuestJournal), nameof(Fishing), nameof(Collection), nameof(Map), nameof(Companions), nameof(Friendship), nameof(Skills), nameof(Management), nameof(Housing), nameof(Clock), nameof(Furniture) }) OnPropertyChanged(property);
        LanguageChanged?.Invoke();
    }
    private static string SocketText(InventoryItem target, bool owned) =>
        (target.Sockets.Error ?? Tr.Format("port.socket_info", ("unlocked", target.Sockets.Unlocked), ("capacity", target.Sockets.Capacity), ("limit", ItemRules.Sockets(target.Key)))) +
        (target.Sockets.Error is null && ItemRules.Sockets(target.Key) > 0 ? "\n" + Tr.Format("socket.fitting", ("count", ItemCatalog.Shared.Gems.Count(g => g.Key != 0 && ItemRules.Fits(target.Key, g.Key)))) : "") +
        (owned ? Tr.Text("\nApplies to the matching owned inventory item.") : "");

    private bool MatchesPage(InventoryItem item) => IsInventory ? MatchesStorage(item) : IsRepurchase ? item.Source == ItemSource.Vendor : IsGear(item) && MatchesStorage(item, Owner);
    private static bool IsGear(InventoryItem item) => item.EnchantLevel.HasValue || ItemRules.Sockets(item.Key) > 0;

    private bool MatchesStorage(InventoryItem item) => MatchesStorage(item, Storage);
    private bool MatchesStorage(InventoryItem item, StorageFilter filter, ItemCatalog? catalog = null) => filter.Source is not null ? filter.Source == item.Source && (filter.Owner is null || filter.Owner == item.OwnerCharacter)
        : filter.Other ? item.Source == ItemSource.Vendor || item.Source == ItemSource.Inventory && !knownBags.Contains(item.Bag)
        // Money also lists currencies the game keeps in the inventory, such as copper and the DLC's Ancient Relics.
        : filter.Bag is null || item.Source == ItemSource.Inventory && (filter.Bag == item.Bag || filter.Currency && (catalog ?? ItemCatalog.Shared).IsCurrency(item.Key));
}

