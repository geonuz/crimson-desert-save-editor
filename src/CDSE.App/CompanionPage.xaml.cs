using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed record CompanionRow(Companion Record, CompanionDetail? Detail = null)
{
    public string Role => Tr.Text("companion.role." + CompanionTypes.Shared.Characters.GetValueOrDefault(Record.Key));
    public string Skills => SkillText(Record.Key);
    // A higher tier implies the lower ones (Farming_III after _I and _II), so each skill family shows its last tier only.
    public static string SkillText(uint key) => string.Join(" · ", CompanionTypes.Shared.Skills.GetValueOrDefault(key, [])
        .Select(k => KnowledgeText.Find(k)).OfType<KnowledgeText>().GroupBy(t => Regex.Replace(t.InternalName, "_I+$", "")).Select(g => SkillLabel(g.Last())));
    // The game names a tier by a word (초급 낚시, Expert Fisherman, Рыбалка: эксперт); the label is the family and the tier in Roman numerals: 낚시(I).
    private static readonly Regex TierWord = new(@"^(초급|숙련|전문|初級|熟練|専門|Novice|Skilled|Expert|Базовое|Мастерское|Экспертное)\s*|:\s*(основы|мастер|эксперт|эсперт)$|\s+I+$");
    internal static string SkillLabel(KnowledgeText text)
    {
        var tier = Regex.Match(text.InternalName, "_(I+)$");
        string family = TierWord.Replace(text.Name, "");
        return !tier.Success || family.Length == 0 ? text.Name : $"{char.ToUpperInvariant(family[0])}{family[1..]}({tier.Groups[1].Value})";
    }
    public string Name => CharacterText.Get(Record.Key).Name;
    public string Custom => string.IsNullOrEmpty(Record.Name) ? Tr.Text("(unnamed)") : Record.Name;
    public string Category => Tr.Text("companion.group." + Record.Group);
    public ImageSource? Icon => CharacterText.Picture(Record.Key, 96);
}
/// <summary>One gear slot in the detail panel; CanChange is off when nothing can go in it. Look is a mercenary's outfit slot, which
/// copies the look of the player's item instead of making one.</summary>
public sealed record GearRow(GearSlot Slot, bool CanChange, bool Look = false)
{
    // A slot that takes several types (the A.T.A.G. arms) names them all.
    public string Label => string.Join(" / ", Slot.Types.Select(TypeName).Where(n => n.Length > 0).Distinct());
    public static string TypeName(uint type) => CDSE.Core.Catalogs.GearCatalog.Shared.EquipTypes.GetValueOrDefault(type)?.GetValueOrDefault(Tr.Language) ?? "";
    public string Name => Slot.Item is { } item ? ItemCatalog.Shared.Name(item.Key) : Tr.Text(Look ? "companion.outfit_default" : "companion.gear_none");
    public ImageSource? Icon => Slot.Item is { } item ? ItemImages.Get(item.Key, 96) : null;
    public bool CanTakeOff => Slot is { Item: not null, Required: false };
    public string OffHint => Tr.Text(Look ? "companion.outfit_off_hint" : Slot is { Item: not null, Required: true } ? "companion.gear_required" : "companion.gear_off_hint");
    public string ChangeHint => Tr.Text(Look ? CanChange ? "companion.outfit_change" : "companion.outfit_nothing" : CanChange ? "companion.gear_change" : "companion.gear_nothing");
    public string ChangeLabel => $"{Tr.Text(Look ? "companion.outfit_pick" : "companion.gear_change")} · {Label}";
    public string OffLabel => $"{Tr.Text(Look ? "companion.outfit_off" : "companion.gear_off")} · {Label}";
}
public partial class CompanionPage : UserControl
{
    // A tab reads its ToString as its automation name.
    private sealed record Choice(string Key, string Label) { public override string ToString() => Label; }
    private bool updating;
    private Dictionary<ulong, CompanionDetail> details = [];
    private HashSet<ulong> factionWorkers = [];
    private HashSet<ulong>? questLinked;
    private MainViewModel Model => (MainViewModel)DataContext;
    /// <summary>Pets and special mounts can be renamed; on the companion tab, workers are added and removed and mercenaries take outfits.</summary>
    public bool Pets { get; set; }
    // The companion tab lists mercenaries only; playable companions (Damiane, Oongka) have nothing to edit here and show in neither tab.
    private static readonly string[] CompanionGroups = ["mercenary"];
    // The kinds the game keeps apart. What is left (cattle, caught fish, internal records) has nothing to edit here.
    private static readonly string[] PetGroups = ["pet", "horse", "special", "dedicated", "wagon", "ship"];
    private string Tab => (GroupTabs.SelectedItem as Choice)?.Key ?? (Pets ? "pet" : "all");
    private static bool InGroup(Companion c, string group) => group == "all" || c.Group == group;
    // Shop staff are left out of the mercenary table: nothing about them is the player's to change.
    private bool InTab(Companion c) => (Pets ? PetGroups : CompanionGroups).Contains(c.Group) && (Pets || !CompanionTypes.Shared.ShopStaff(c.Key));
    public CompanionPage()
    {
        InitializeComponent();
        // Character pictures follow the same icon setting as item tables.
        IsVisibleChanged += (_, _) => { if (IsVisible) { Rows.Columns[0].Visibility = Appearance.Applied.ShowIcons ? Visibility.Visible : Visibility.Collapsed; SelectPet(); } };
        Ui.Follow(this, nameof(MainViewModel.Companions), Refresh);
        // What can be worn and removed depends on the inventory.
        Ui.Follow(this, nameof(MainViewModel.ItemsView), SelectPet);
        // Settings can lift the guest worker limit or the one-of-a-kind rule while the page is open.
        Ui.Follow(this, nameof(MainViewModel.WorkerLimitUnlocked), () => { if (!Pets) Filter(); });
        Ui.Follow(this, nameof(MainViewModel.UniqueCompanionsUnlocked), () => { if (Pets) Filter(); });
    }
    private void Refresh()
    {
        string selected = Tab;
        updating = true; Header.HelpTopic = Pets ? "companion.pets" : "companion.title";
        NameButtons.Visibility = More.Visibility = AddPet.Visibility = CustomColumn.Visibility = GroupTabs.Visibility = Pets ? Visibility.Visible : Visibility.Collapsed;
        // Only pets and mounts need a large picture to tell them apart.
        Rows.SetResourceReference(DataGrid.RowHeightProperty, Pets ? "PictureRowHeight" : "TableRowHeight");
        if (!Pets) Rows.Resources["PictureSize"] = 32d;
        // Pets and mounts show the game's order, which Move Up and Move Down change, so only the companion table sorts by header.
        Rows.CanUserSortColumns = !Pets;
        CompanionPanel.Visibility = AddRobot.Visibility = RoleColumn.Visibility = SkillsColumn.Visibility = SearchLabel.Visibility = Search.Visibility =
            Pets ? Visibility.Collapsed : Visibility.Visible;
        details = []; factionWorkers = []; questLinked = null;
        try { if (!Pets && Model.Companions is not null) { details = Model.CompanionDetails(); factionWorkers = Model.FactionWorkers(); } }
        catch (InvalidDataException) { }
        int Count(string g) => Model.Companions?.Count(c => InTab(c) && InGroup(c, g)) ?? 0;
        if (Pets)
        {
            GroupTabs.ItemsSource = PetGroups.Select(g => new Choice(g, $"{Tr.Text("companion.group." + g)} ({Count(g)})")).ToArray();
            GroupTabs.SelectedItem = GroupTabs.Items.Cast<Choice>().FirstOrDefault(c => c.Key == selected) ?? GroupTabs.Items[0];
        }
        updating = false; Filter();
    }
    private void Filter()
    {
        ulong? selected = (Rows.SelectedItem as CompanionRow)?.Record.Number;
        string group = Tab;
        string query = Pets ? "" : Search.Text.Trim();
        Ui.SetRows(Rows, (Model.Companions ?? []).Where(c => InTab(c) && InGroup(c, group)).Select(c => new CompanionRow(c, details.GetValueOrDefault(c.Number)))
            .Where(r => $"{r.Record.Key} {r.Record.Number} {r.Name} {r.Skills} {r.Role} {r.Category}".Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray());
        Rows.SelectedItem = Rows.Items.Cast<CompanionRow>().FirstOrDefault(r => r.Record.Number == selected);
        Count.Text = Model.Companions is null ? Tr.Text("ui.load_prompt") : Tr.Count(Model.Companions.Count(c => InTab(c) && InGroup(c, group)), Rows.Items.Count);
        // Festival recruits are DLC content: the count shows with the DLC, or when a save holds some anyway.
        int guests = SaveDocument.GuestWorkerCount(Model.Companions ?? []);
        if (!Pets && Model.Companions is not null && (!DlcContent.Hidden || guests > 0))
            Count.Text += " · " + Tr.Format("companion.guest_count", ("count", guests.ToString("N0")), ("limit", SaveDocument.GuestWorkerLimit.ToString("N0")));
        int named = Named().Length;
        ClearAll.IsEnabled = Pets && named > 0;
        ClearAll.Header = Tr.Text("Reset All to Default") + (named > 0 ? $" ({named})" : "");
        // The button keeps its place on the tabs that cannot add, disabled, as the move buttons do.
        string? block = !SaveDocument.AddableGroups.Contains(group) ? "companion.add_tab" : Model.Companions is null ? "ui.load_prompt" : !Model.CanAddTo(group) ? "companion.add_first"
            : SaveDocument.CompanionChoices(group, Model.Companions, SettingsStore.Current.UniqueCompanionsUnlocked).Length == 0 ? "companion.add_none" : null;
        AddPet.IsEnabled = Pets && block is null;
        AddPet.ToolTip = Tr.Text(block ?? "companion.add_hint");
        Header.Notice.Show(Pets && block is not null and not "ui.load_prompt" ? Tr.Text(block) : "", info: block == "companion.add_none");
        Select();
    }
    private void SelectPet() { if (Pets && IsVisible && DataContext is MainViewModel) Select(); }
    private void Select()
    {
        if (Rename is null) return;
        var row = Rows.SelectedItem as CompanionRow;
        SelectedTitle.Text = row?.Name ?? Tr.Text("ui.select_item");
        var (profile, picture) = row is null ? ("", null) : CharacterText.Profile(row.Record.Key);
        Picture.Source = picture;
        (Pets ? Profile : Intro).Text = profile;
        (Pets ? Intro : Profile).Text = "";
        Profile.Visibility = Profile.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Intro.Visibility = Intro.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Rename.IsEnabled = Pets && row is not null;
        Clear.IsEnabled = Pets && row?.Record.Name is not null;
        bool orderable = Pets && CompanionTypes.Orderable.Contains(Tab);
        // Groups the game orders elsewhere (horses, wagons) keep the buttons, disabled, as every tab does.
        OrderButtons.Visibility = Pets ? Visibility.Visible : Visibility.Collapsed;
        int index = Rows.SelectedIndex;
        MoveUp.IsEnabled = orderable && row is not null && index > 0;
        MoveDown.IsEnabled = orderable && row is not null && index < Rows.Items.Count - 1;
        if (Pets)
        {
            string? reason = row is null ? null : Model.ReleaseBlock(row.Record, questLinked ??= Model.QuestLinked());
            Release.IsEnabled = row is not null && reason is null;
            ReleaseReason.Text = reason is null ? "" : Tr.Text("companion.release_block." + reason);
            Gear.ItemsSource = row is null ? [] : Model.GearOf(row.Record).Select(s => new GearRow(s, Model.GearChoices(row.Record, s.Number).Length > 0)).ToArray();
            GearPanel.Visibility = Gear.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            return;
        }
        AddRobot.IsEnabled = Model.Companions is not null && Model.CanAddWorkers;
        bool guestsFull = Model.Companions is not null && Model.CanAddWorkers && !SettingsStore.Current.WorkerLimitUnlocked &&
            SaveDocument.GuestWorkerCount(Model.Companions) >= SaveDocument.GuestWorkerLimit;
        if (guestsFull) Header.Notice.Show(Tr.Format("companion.guest_limit_reached", ("limit", SaveDocument.GuestWorkerLimit.ToString("N0"))), info: true);
        else Header.Notice.Show(Model.Companions is not null && !Model.CanAddWorkers ? Tr.Text("companion.robot_first") : "");
        AddRobot.ToolTip = Header.Notice.Text.Length == 0 ? null : Header.Notice.Text;
        string? block = row is null ? null : SaveDocument.RemoveBlock(row.Record, row.Detail, factionWorkers);
        RemoveRobot.IsEnabled = row is not null && block is null;
        RemoveReason.Text = block is null ? "" : Tr.Text("companion.remove_block." + block);
        // What the mercenary looks like: the look of the player's armor in its outfit slots, as the game's Apply Appearance does.
        bool dresses = row is not null && SaveDocument.Dresses(row.Record);
        Outfit.ItemsSource = dresses ? Model.OutfitOf(row!.Record).Select(s => new GearRow(s, Model.OutfitChoices(row.Record, s.Number).Length > 0, Look: true)).ToArray() : [];
        OutfitPanel.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
        Outfit.Visibility = ResetOutfit.Visibility = dresses ? Visibility.Visible : Visibility.Collapsed;
        ResetOutfit.IsEnabled = dresses && Outfit.Items.Cast<GearRow>().Any(g => g.Slot.Item is not null);
        OutfitNote.Text = row is null || dresses ? "" : Tr.Text("companion.outfit_block");
    }
    public static ItemSearchWindow WorkerPicker(Companion[] roster, bool allowOverLimit = false) => new(SaveDocument.WorkerChoices(roster, allowOverLimit).Select(k =>
    {
        var text = CharacterText.Get(k);
        string skills = CompanionRow.SkillText(k);
        return new ItemSearchWindow.Choice(k, text.Name, skills, $"{text.Title} {text.Area} {skills}", key => CharacterText.Picture(key, 96));
    }).ToArray(), Tr.Text("companion.worker_pick"), Tr.Text("companion.worker_pick_hint"), Tr.Text("companion.skills"));
    // Many breeds share one game name, so the variant column tells them apart, as on the Knowledge page.
    public static ItemSearchWindow PetPicker(Companion[] roster, string group = "pet", bool allowOverLimit = false) => new(SaveDocument.CompanionChoices(group, roster, allowOverLimit).Select(k =>
    {
        var text = CharacterText.Get(k);
        string variant = text.InternalName.Replace("Animal_", "").Replace('_', ' ');
        return new ItemSearchWindow.Choice(k, text.Name, variant, text.InternalName, key => CharacterText.Picture(key, 96));
    }).OrderBy(c => c.Name, StringComparer.CurrentCulture).ToArray(), Tr.Text("companion.pick"), Tr.Text("companion.pick_hint"), Tr.Text("Internal Name"));
    private ItemSearchWindow GearPicker(CompanionRow row, GearRow gear) => new(Model.GearChoices(row.Record, gear.Slot.Number)
        .OrderBy(ItemCatalog.Shared.Name, StringComparer.CurrentCulture).Select(k => new ItemSearchWindow.Choice(k, ItemCatalog.Shared.Name(k),
            GearRow.TypeName(CDSE.Core.Catalogs.GearCatalog.Shared.Wearables[k][0]), ItemCatalog.Shared.InternalName(k), key => ItemImages.Get(key, 96))).ToArray(),
        gear.ChangeLabel, Tr.Text("companion.gear_hint"), Tr.Text("management.kind"), "ItemKey");
    private async void OnGear(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not CompanionRow row || (sender as FrameworkElement)?.DataContext is not GearRow gear) return;
        if (gear.Look)
        {
            // Every item the slot takes with its colors in one window: the default ones or the dye of one of the player's own.
            var dyes = Model.ReadDyes().DistinctBy(d => (d.Item.Number, d.Item.Key)).ToDictionary(d => (d.Item.Number, d.Item.Key), d => d.Parts);
            var picker = new OutfitPickerWindow(gear.ChangeLabel, Model.OutfitChoices(row.Record, gear.Slot.Number), Model.OutfitSources(), dyes) { Owner = Window.GetWindow(this) };
            if (picker.ShowDialog() == true && picker.Picked is var (look, source)) await Model.SetOutfitAsync(row.Record, gear.Slot.Number, look, source);
            return;
        }
        var dialog = GearPicker(row, gear); dialog.Owner = Window.GetWindow(this);
        if (dialog.ShowDialog() == true && dialog.SelectedKey is uint key) await Model.SetGearAsync(row.Record, gear.Slot.Number, key);
    }
    private async void OnGearOff(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not CompanionRow row || (sender as FrameworkElement)?.DataContext is not GearRow { CanTakeOff: true } gear) return;
        if (gear.Look) await Model.SetOutfitAsync(row.Record, gear.Slot.Number, 0);
        else await Model.SetGearAsync(row.Record, gear.Slot.Number, 0);
    }
    // Undo brings the looks back, so there is no question first.
    private async void OnResetOutfit(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is CompanionRow row) await Model.SetOutfitAsync(row.Record, 0, 0, reset: true);
    }
    private async void OnRelease(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not CompanionRow row) return;
        string[] worn = Model.GearOf(row.Record).Select(s => s.Item).OfType<InventoryItem>().Select(i => "• " + ItemCatalog.Shared.Name(i.Key)).ToArray();
        string prompt = Tr.Format("companion.remove_confirm", ("name", row.Name)) + (worn.Length == 0 ? "" : "\n\n" + Tr.Text("companion.remove_gear") + "\n" + string.Join("\n", worn));
        if (ThemedMessageBox.Show(Window.GetWindow(this), prompt, Tr.Text("companion.remove"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            await Model.RemoveCompanionAsync(row.Record);
    }
    private void OnMore(object sender, RoutedEventArgs e) { More.ContextMenu.PlacementTarget = More; More.ContextMenu.Placement = PlacementMode.Bottom; More.ContextMenu.IsOpen = true; }
    private async void OnAddPet(object sender, RoutedEventArgs e)
    {
        bool allowOverLimit = SettingsStore.Current.UniqueCompanionsUnlocked;
        var dialog = PetPicker(Model.Companions ?? [], Tab, allowOverLimit); dialog.Owner = Window.GetWindow(this);
        if (dialog.ShowDialog() != true || dialog.SelectedKey is not uint key) return;
        await Model.AddCompanionAsync(key, allowOverLimit);
        // Show the new one, which the game lists last.
        Rows.SelectedItem = Rows.Items.Cast<CompanionRow>().LastOrDefault(r => r.Record.Key == key);
        if (Rows.SelectedItem is { } row) Rows.ScrollIntoView(row);
    }
    private async void OnAddRobot(object sender, RoutedEventArgs e)
    {
        bool allowOverLimit = SettingsStore.Current.WorkerLimitUnlocked;
        var dialog = WorkerPicker(Model.Companions ?? [], allowOverLimit); dialog.Owner = Window.GetWindow(this);
        if (dialog.ShowDialog() == true && dialog.SelectedKey is uint key) await Model.EditWorkersAsync(key, null, allowOverLimit);
    }
    private async void OnRemoveRobot(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is CompanionRow row && SaveDocument.IsWorker(row.Record.Key) &&
            ThemedMessageBox.Show(Window.GetWindow(this), Tr.Text("companion.robot_remove_confirm"), Tr.Text("companion.robot_remove"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            await Model.EditWorkersAsync(0, row.Record);
    }
    private void OnGroup(object sender, SelectionChangedEventArgs e) { if (e.OriginalSource == sender && !updating && DataContext is MainViewModel) Filter(); }
    private TypingDelay? typing;
    private void OnSearch(object sender, TextChangedEventArgs e) => (typing ??= new(() => { if (DataContext is MainViewModel && !updating) Filter(); })).Restart(sender);
    private async void OnMove(object sender, RoutedEventArgs e)
    {
        int index = Rows.SelectedIndex, other = index + (sender == MoveUp ? -1 : 1);
        if (index < 0 || other < 0 || other >= Rows.Items.Count) return;
        var (row, neighbor) = ((CompanionRow)Rows.Items[index], (CompanionRow)Rows.Items[other]);
        await Model.SwapCompanionsAsync(row.Record, neighbor.Record);
        // The selected pet now sits in its neighbour's slot.
        Rows.SelectedItem = Rows.Items.Cast<CompanionRow>().FirstOrDefault(r => r.Record.Number == neighbor.Record.Number);
    }
    private void OnSelect(object sender, SelectionChangedEventArgs e) => Select();
    private async void OnRename(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not CompanionRow row) return;
        var dialog = new NameDialog(Tr.Format("merc.rename_prompt", ("index", Array.FindIndex(Model.Companions!, c => c.Number == row.Record.Number)), ("key", row.Record.Key), ("current", row.Record.Name ?? Tr.Text("merc.unnamed"))), row.Record.Name ?? "") { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true) await Model.RenameCompanionsAsync([row.Record], dialog.Value);
    }
    private async void OnClear(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not CompanionRow { Record.Name: not null } row) return;
        if (ThemedMessageBox.Show(Window.GetWindow(this), Tr.Format("merc.clear_confirm", ("name", row.Record.Name)), Tr.Text("merc.clear_name"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            await Model.RenameCompanionsAsync([row.Record], null);
    }
    private Companion[] Named() => Model.Companions?.Where(c => InTab(c) && InGroup(c, Tab) && c.Name is not null).ToArray() ?? [];
    private async void OnClearAll(object sender, RoutedEventArgs e)
    {
        var rows = Named();
        if (rows.Length > 0 && ThemedMessageBox.Show(Window.GetWindow(this), Tr.Format("merc.clear_all_confirm", ("count", rows.Length)), Tr.Text("merc.reset_all"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            await Model.RenameCompanionsAsync(rows, null);
    }
}
