using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class MainViewModel
{
    public string ItemHelpTopic => IsInventory ? "tab.inventory" : IsRepurchase ? "tab.repurchase" : "tab.equipment";
    private ItemRow[] selection = [];
    private InventoryItem? socketTarget;
    [ObservableProperty] private SocketRow[] socketRows = [];
    [ObservableProperty] private int[] socketCounts = [];
    [ObservableProperty] private int unlockedSockets;
    public IEnumerable<UnlockChoice> SocketOptions => Enumerable.Range(0, SocketRows.Length + 1).Select(i => new UnlockChoice(i, SocketCounts.Contains(i)));
    public bool HasSocketEditor => SocketRows.Length > 0;
    partial void OnSocketRowsChanged(SocketRow[] value) { OnPropertyChanged(nameof(SocketOptions)); OnPropertyChanged(nameof(SocketPreview)); OnPropertyChanged(nameof(HasSocketEditor)); }
    partial void OnSocketCountsChanged(int[] value) => OnPropertyChanged(nameof(SocketOptions));
    public bool IsItemEditor => IsInventory || IsRepurchase || IsEquipment;
    public bool IsInventory => CurrentPage == AppPage.Inventory;
    public bool IsRepurchase => CurrentPage == AppPage.Repurchase;
    public bool IsEquipment => CurrentPage == AppPage.Equipment;
    public bool HasQuantityEditor => IsInventory || IsRepurchase;
    public ItemRow? Detail => HasQuantityEditor && selection.Length == 1 ? selection[0] : null;
    public string SocketPreview => string.Join(" ", Enumerable.Range(0, SocketRows.Length).Select(i => i < UnlockedSockets ? "●" : "○")) + $"  {UnlockedSockets} / {SocketRows.Length}";
    [ObservableProperty] private string socketInfo = Tr.Text("Select one item to edit sockets.");
    public IReadOnlyList<StorageFilter> StorageFilters { get; } = [
        new("map.all"), new("Equipment Window", Source: ItemSource.Equipment), new("tab.inventory", 2), new("quest.type_quest", 5), new("Personal Storage", 8), new("Wardrobe", 15),
        new("Special Items", 4), new("Collectibles Storage", 18), new("Gathering Storage", 19), new("Food Storage", 16),
        new("Bank", 10), new("Money", 1, Currency: true), new("Mercenary", Source: ItemSource.Mercenary), new("Other", Other: true)];
    public IReadOnlyList<StorageFilter> OwnerFilters { get; } = [new("map.all"), new("skills.character.0", Source: ItemSource.Equipment),
        new("skills.character.1", Source: ItemSource.Mercenary, Owner: Playable.Oongka), new("skills.character.2", Source: ItemSource.Mercenary, Owner: Playable.Damiane),
        new("equipment.inventory_storage", Source: ItemSource.Inventory)];
    [ObservableProperty] private StorageFilter owner;
    [ObservableProperty] private StorageFilter storage;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(QuantityHint))] private string quantityText = "1";
    partial void OnQuantityTextChanged(string value) => SetQuantityCommand.NotifyCanExecuteChanged();
    internal static ulong? Quantity(string text) => ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ulong value) && value is > 0 and <= SaveDocument.MaxQuantity ? value : null;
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
    internal static string SpaceText((decimal Used, int Total) space, decimal more, bool allowOverLimit = false) => Tr.Format("quantity.space", ("free", Math.Max(0, space.Total - space.Used).ToString("N0")), ("more", more.ToString("N0")))
        + (space.Used + more > space.Total ? " " + Tr.Text(allowOverLimit && space.Used + more <= ushort.MaxValue ? "quantity.over_space" : "quantity.no_space") : "");
    private InventoryItem[] QuantityTargets()
    {
        if (document is null || Quantity(QuantityText) is not ulong value) return [];
        var targets = SelectedItems().Where(i => SaveDocument.EffectOf(i, value) != QuantityEffect.Refused).ToArray();
        return targets.Where(i => SaveDocument.EffectOf(i, value) == QuantityEffect.Split).GroupBy(SaveDocument.CopyBag)
            .All(g => document.BagSpace(g.Key) is var space && space.Used + (decimal)g.Count() * (value - 1) <= (BagLimitsUnlocked ? ushort.MaxValue : space.Total)) ? targets : [];
    }
    [ObservableProperty] private ushort enchantLevel = 1;
    public IReadOnlyList<ushort> EnchantLevels { get; } = Enumerable.Range(1, 10).Select(i => (ushort)i).ToArray();
    [ObservableProperty] private ItemRow? selected;
    [ObservableProperty] private ICollectionView itemsView;
    private readonly HashSet<ushort> knownBags;
    public string CountText
    {
        get
        {
            if (document is null) return "";
            var items = document.Items.Where(MatchesPage).ToArray();
            string count = Tr.Count(items.Length, ItemsView.Cast<object>().Count());
            if (!IsInventory || Storage.Bag is null) return count;
            return count + Tr.Format("items.slots", ("count", items.Sum(SaveDocument.RowSlots).ToString("N0")));
        }
    }
    public string SelectionTitle => selection.Length == 1 ? selection[0].Name : selection.Length == 0 ? Tr.Text("ui.select_item") : SelectionText;
    public string EnchantHint => selection.Count(r => r.Item.EnchantLevel.HasValue) is var eligible && eligible == selection.Length ? ""
        : Tr.Format("equipment.enchant_hint", ("eligible", eligible), ("total", selection.Length));
    public string SelectionText => Tr.Format("ui.selected_count", ("count", selection.Length.ToString("N0"))) + (selection.Any(r => !r.Item.CanEditQuantity)
        ? Tr.Format("items.restricted", ("count", selection.Count(r => !r.Item.CanEditQuantity).ToString("N0"))) : "");

    private bool CanSetQuantity() => !Busy && HasQuantityEditor && QuantityTargets().Length > 0;
    private bool CanEnchant() => !Busy && IsEquipment && (selection.Length == 0 ? Selected?.Item.EnchantLevel.HasValue == true : selection.Any(r => r.Item.EnchantLevel.HasValue));
    private bool CanSetSockets() => !Busy && IsEquipment && socketTarget is not null && SocketRows.Any(r => r.IsEditable);
    private bool CanSwapVendorItem() => !Busy && IsRepurchase && SelectedItems() is { Length: > 0 } items && items.All(i => i.Source == ItemSource.Vendor);
    private bool CanDeleteItems() => !Busy && IsInventory && SelectedItems().Any(i => i.CanEditQuantity);
    // Read on the first selection after an edit, not on every edit: it parses the whole inventory block.
    private IReadOnlySet<uint>? releasable;
    private InventoryItem[] Releasable()
    {
        var quest = SelectedItems().Where(SaveDocument.InQuestBag).ToArray();
        if (quest.Length == 0) return [];
        // CanExecute must not throw. ReleaseQuestItems checks again.
        try { releasable ??= document?.ReleasableKeys() ?? new HashSet<uint>(); }
        catch (InvalidDataException) { releasable = new HashSet<uint>(); }
        return quest.Where(i => releasable.Contains(i.Key)).DistinctBy(i => i.Key).ToArray();
    }
    private bool CanReleaseQuestItems() => !Busy && IsInventory && Releasable().Length > 0;
    private bool CanUnlockSockets() => !Busy && IsEquipment && socketTarget is not null && SocketCounts.Contains(UnlockedSockets);
    partial void OnUnlockedSocketsChanged(int value) { UnlockSocketsCommand.NotifyCanExecuteChanged(); OnPropertyChanged(nameof(SocketPreview)); }
    partial void OnSelectedChanged(ItemRow? value)
    {
        if (value is not null) QuantityText = value.Item.Quantity.ToString(CultureInfo.InvariantCulture);
        if (value?.Item.EnchantLevel is ushort level) EnchantLevel = (ushort)Math.Clamp((int)level, 1, 10);
        OnPropertyChanged(nameof(QuantityHint));
        RefreshSockets();
        NotifySelectionCommands();
    }
    partial void OnSearchChanged(string value) { searchQuery = value.Trim(); RefreshFilter(); }
    partial void OnStorageChanged(StorageFilter value) => RefreshFilter();
    partial void OnOwnerChanged(StorageFilter value) => RefreshFilter();
    private void RefreshFilter()
    {
        bool switching = changingView;
        bool preserve = IsEquipment && !changingView;
        if (preserve) { changingView = true; ViewChanging?.Invoke(); }
        if (!changingView && !IsEquipment) { Selected = null; SetSelection([]); }
        if (!switching) RefreshItems();
        if (preserve) { ViewChanged?.Invoke(); changingView = false; RefreshSockets(); }
        OnPropertyChanged(nameof(CountText));
    }
    private void RefreshItems() { if (IsItemEditor) ItemsView.Refresh(); }
    public void SetSelection(IEnumerable<ItemRow> rows)
    {
        selection = rows.ToArray();
        OnPropertyChanged(nameof(SelectionText)); OnPropertyChanged(nameof(SelectionTitle));
        OnPropertyChanged(nameof(EnchantHint)); OnPropertyChanged(nameof(QuantityHint));
        OnPropertyChanged(nameof(Detail));
        RefreshSockets();
        NotifySelectionCommands();
    }
    private void NotifySelectionCommands() => Notify(SetQuantityCommand, DeleteItemsCommand, ReleaseQuestItemsCommand, EnchantCommand, SwapVendorItemCommand);
    [RelayCommand(CanExecute = nameof(CanSetQuantity))]
    private async Task SetQuantityAsync()
    {
        if (Quantity(QuantityText) is not ulong quantity) { Status = Tr.Text("Enter a whole quantity from 1 to 999,999,999."); return; }
        var selectedItems = QuantityTargets();
        int skipped = SelectedItems().Length - selectedItems.Length;
        if (selectedItems.Length == 0) { Status = QuantityHint; return; }
        decimal copies = selectedItems.Count(i => SaveDocument.EffectOf(i, quantity) == QuantityEffect.Split) * (decimal)(quantity - 1);
        uint[] keys = selectedItems.Select(i => i.Key).ToArray();
        bool allowOverLimit = BagLimitsUnlocked;
        await EditItemsAsync(Tr.Text("Validating changes…"), () => Join(Tr.Text("Set Stack"), quantity.ToString("N0")), () => ItemNames(keys),
            doc => doc.SetQuantity(selectedItems, quantity, allowOverLimit), Tr.Format("quantity.applied", ("count", selectedItems.Length.ToString("N0")), ("quantity", quantity.ToString("N0")), ("skipped", skipped.ToString("N0"))) +
                (copies > 0 ? " " + Tr.Format("quantity.copied", ("count", copies.ToString("N0"))) : ""));
    }

    private InventoryItem[] SelectedItems() => selection.Length == 0 ? Selected is null ? [] : [Selected.Item] : selection.Select(row => row.Item).ToArray();

    public Dictionary<uint, ulong> OwnedCounts() => (document?.Items ?? []).Where(i => i.Source is ItemSource.Inventory or ItemSource.Equipment)
        .GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.Aggregate(0UL, (sum, i) => sum + i.Quantity));
    public ((decimal Used, int Total) Space, decimal More)? SpaceToAdd(uint[] keys, ulong quantity) => document is null ? null : (document.BagSpace(), document.SlotsToAdd(keys, quantity));
    public async Task AddItemsAsync(uint[] keys, ulong quantity)
    {
        if (!CanSave() || keys.Length == 0) return;
        bool allowOverLimit = BagLimitsUnlocked;
        await EditItemsAsync(Tr.Text("items.add"), () => Join(Tr.Text("items.add"), quantity.ToString("N0")), () => ItemNames(keys),
            doc => doc.AddItems(keys, quantity, allowOverLimit), Tr.Format("items.added", ("count", keys.Length.ToString("N0")), ("quantity", quantity.ToString("N0"))));
    }

    [RelayCommand(CanExecute = nameof(CanSwapVendorItem))]
    private async Task SwapVendorItemAsync()
    {
        var item = SelectedItems()[0];
        var dialog = new ItemSearchWindow(item) { Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) };
        if (dialog.ShowDialog() != true || dialog.SelectedKey is not uint key) return;
        await EditItemsAsync(Tr.Text("Validating items and linked references…"), () => Tr.Text("Swap Selected Item"),
            () => $"{ItemCatalog.Shared.Name(item.Key)} → {ItemCatalog.Shared.Name(key)}",
            doc => doc.SwapVendorItem(item, key), Tr.Text("Sold item replaced. Save the file, then repurchase it in the game."));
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
        Notify(SetSocketsCommand, UnlockSocketsCommand);
    }

    [RelayCommand(CanExecute = nameof(CanUnlockSockets))]
    private async Task UnlockSocketsAsync()
    {
        var target = socketTarget!;
        int count = UnlockedSockets;
        await EditItemsAsync(Tr.Text("Validating unlocked sockets and structure…"), () => Join(Tr.Text("Unlocked sockets"), count.ToString()), () => ItemCatalog.Shared.Name(target.Key),
            doc => doc.SetUnlockedSockets(target, count), Tr.Text("Unlocked socket count changed. Save the file to apply."));
    }

    [RelayCommand(CanExecute = nameof(CanSetSockets))]
    private async Task SetSocketsAsync()
    {
        var target = socketTarget!;
        uint[] keys = SocketRows.Where(row => row.IsEditable).Select(row => row.SelectedKey).ToArray();
        await EditItemsAsync(Tr.Text("Validating socket structure and changes…"), () => Tr.Text("Apply sockets"), () => ItemCatalog.Shared.Name(target.Key),
            doc => doc.SetSockets(target, keys), Tr.Text("Socket changes validated. Save the file to apply."));
    }

    [RelayCommand(CanExecute = nameof(CanEnchant))]
    private async Task EnchantAsync()
    {
        var selectedItems = SelectedItems();
        ushort level = EnchantLevel;
        int eligible = selectedItems.Count(i => i.EnchantLevel.HasValue);
        uint[] keys = selectedItems.Where(i => i.EnchantLevel.HasValue).Select(i => i.Key).ToArray();
        await EditItemsAsync(Tr.Text("Validating enchant limits and changes…"), () => Join(Tr.Text("Set Enchant"), $"+{level}"), () => ItemNames(keys),
            doc => doc.SetEnchant(selectedItems, level), Tr.Format("equipment.enchanted", ("count", eligible.ToString("N0")), ("level", level), ("skipped", (selectedItems.Length - eligible).ToString("N0"))));
    }

    [RelayCommand(CanExecute = nameof(CanDeleteItems))]
    private async Task DeleteItemsAsync()
    {
        var selectedItems = SelectedItems().Where(i => i.CanEditQuantity).ToArray();
        if (Busy || selectedItems.Length == 0) return;
        int skipped = SelectedItems().Length - selectedItems.Length;
        string names = string.Join("\n", (selection.Length == 0 ? [Selected!] : selection).Where(r => r.Item.CanEditQuantity).Take(10).Select(row => row.Name));
        if (ThemedMessageBox.Show(Tr.Format("items.delete_prompt", ("count", selectedItems.Length.ToString("N0")), ("skipped", skipped.ToString("N0")), ("names", names)),
            Tr.Text("Delete Items"), MessageBoxButton.YesNo, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        uint[] keys = selectedItems.Select(i => i.Key).ToArray();
        await EditItemsAsync(Tr.Text("Validating deletion…"), () => Tr.Text("Delete Item"), () => ItemNames(keys),
            doc => doc.Delete(selectedItems), Tr.Format("items.deleted", ("count", selectedItems.Length.ToString("N0")), ("skipped", skipped.ToString("N0"))));
    }

    [RelayCommand(CanExecute = nameof(CanReleaseQuestItems))]
    private async Task ReleaseQuestItemsAsync()
    {
        var items = Releasable();
        string names = string.Join("\n", items.Take(10).Select(i => ItemCatalog.Shared.Name(i.Key)));
        if (ThemedMessageBox.Show(Tr.Format("items.release_prompt", ("count", items.Length.ToString("N0")), ("names", names)),
            Tr.Text("items.release"), MessageBoxButton.YesNo, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        uint[] keys = items.Select(i => i.Key).ToArray();
        await EditItemsAsync(Tr.Text("items.release"), () => Tr.Text("items.release"), () => ItemNames(keys),
            doc => doc.ReleaseQuestItems(items), Tr.Format("items.released", ("count", items.Length.ToString("N0"))));
    }

    private static string SocketText(InventoryItem target, bool owned) =>
        (target.Sockets.Error ?? Tr.Format("socket.info", ("unlocked", target.Sockets.Unlocked), ("capacity", target.Sockets.Capacity), ("limit", ItemRules.Sockets(target.Key)))) +
        (target.Sockets.Error is null && ItemRules.Sockets(target.Key) > 0 ? "\n" + Tr.Format("socket.fitting", ("count", ItemCatalog.Shared.Gems.Count(g => g.Key != 0 && ItemRules.Fits(target.Key, g.Key)))) : "") +
        (owned ? Tr.Text("\nApplies to the matching owned inventory item.") : "");

    private bool MatchesPage(InventoryItem item) => IsInventory ? MatchesStorage(item) : IsRepurchase ? item.Source == ItemSource.Vendor : IsGear(item) && MatchesStorage(item, Owner);
    private static bool IsGear(InventoryItem item) => item.EnchantLevel.HasValue || ItemRules.Sockets(item.Key) > 0;

    private bool MatchesStorage(InventoryItem item) => MatchesStorage(item, Storage);
    private bool MatchesStorage(InventoryItem item, StorageFilter filter, ItemCatalog? catalog = null) => filter.Source is not null ? filter.Source == item.Source && (filter.Owner is null || filter.Owner == item.OwnerCharacter)
        : filter.Other ? item.Source == ItemSource.Vendor || item.Source == ItemSource.Inventory && !knownBags.Contains(item.Bag)
        : filter.Bag is null || item.Source == ItemSource.Inventory && (filter.Bag == item.Bag || filter.Currency && (catalog ?? ItemCatalog.Shared).IsCurrency(item.Key));
}
