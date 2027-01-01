using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CDSE.App.Preview;
using CDSE.Core.Catalogs;
using CDSE.Core.Characters;
using CDSE.Core.Saves;

namespace CDSE.App;

// Seen: there is a model of the item for this character.
public sealed class DressingRow(DressingSlot worn, bool seen)
{
    public DressingSlot Worn { get; } = worn;
    public bool Seen { get; } = seen;
    public string Place => Tr.Text("dressing.slot." + Worn.Slot);
    public string Name => Worn.Now is { } item ? ItemCatalog.Shared.Name(item.Item) : Tr.Text(Worn.Changed ? "dressing.state.off" : "dressing.state.empty");
    public string Hint => Seen ? Name : $"{Name}\n{Tr.Text("dressing.unseen")}";
    public string ChangeHint => $"{Tr.Text("dressing.change")}: {Place}";
    public ImageSource? Icon => Worn.Now is { } item ? ItemImages.Get(item.Item, 64) : null;
    public bool CanHide => Seen && Worn.Now is not null;
    public string HideGlyph => Worn.Hidden ? "eye_off" : "eye";
    public string HideHint => Tr.Format(Worn.Hidden ? "dressing.unhide" : "dressing.hide", ("slot", Place));
}

public partial class DressingRoomPage : UserControl
{
    // Coming back soon finds everything as it was; after that the memory is worth more.
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(1), Settled = TimeSpan.FromSeconds(3);
    private static readonly int[] Order = [WearSlots.Helmet, WearSlots.Cloak, WearSlots.Armour, WearSlots.Gloves, WearSlots.Boots, WearSlots.Necklace, WearSlots.MainHand, WearSlots.OffHand, WearSlots.TwoHanded, WearSlots.Ranged, WearSlots.Lantern];
    private const int ArmourSlots = 5;
    // Less height than this is for the figure alone.
    private const double LowFrame = 330;
    private readonly DispatcherTimer release = new() { Interval = Kept }, tidy = new() { Interval = Settled };
    private Task<Wardrobe>? opening;
    private FigureView? view;
    private FigureRequest? shown;
    private FigureShot shot;
    private int turn, picked;
    private (uint Character, uint Item, DyeChoices Choices)? dyeable;
    private bool updating;
    private Dictionary<string, ImageSource?>? materials;
    private MainViewModel Model => (MainViewModel)DataContext;
    private RadioButton[] ViewButtons => [Whole, Bust, Face, Back];
    private DressingRow[] Shown => Rows.ItemsSource as DressingRow[] ?? [];

    public DressingRoomPage()
    {
        InitializeComponent();
        Appearance.BindIconColumn(PictureColumn);
        Ui.Follow(this, nameof(MainViewModel.ItemsView), Refresh, everyShow: true);
        release.Tick += (_, _) => Release();
        // Making a figure leaves far more behind than the editor needs otherwise.
        tidy.Tick += (_, _) => Tidy();
        IsVisibleChanged += (_, _) => { release.Stop(); if (!IsVisible && (view ?? (object?)opening) is not null) release.Start(); };
        Unloaded += (_, _) => Release();
        Dyes.Changed += OnDyes;
        Select();
    }

    private async void Refresh()
    {
        int mine = ++turn;
        updating = true;
        Characters.SelectedIndex = MainViewModel.DressingCharacters.ToList().IndexOf(Model.DressingCharacter);
        updating = false;
        if (!Model.HasGame) { Clear(Tr.Text("dressing.no_game")); return; }
        try
        {
            if (view is null) Message.Text = Tr.Text("dressing.loading");
            var wardrobe = await (opening = Model.OpenWardrobeAsync());
            if (mine != turn) return;
            uint character = Model.DressingCharacter;
            var slots = Model.DressingSlots(wardrobe.Slots.Of(character));
            var request = Model.FigureOf(slots);
            var rows = await Task.Run(() => slots.OrderBy(s => Array.IndexOf(Order, s.Slot)).Select(s => new DressingRow(s, s.Now is null || wardrobe.Shows(character, s.Now.Item))).ToArray());
            if (mine != turn) return;
            Fill(rows, request.Outfit);
            if (!IsVisible || shown?.LooksLike(request) == true) return;
            bool same = shown?.Character == character;
            if (await Figure().ShowAsync(wardrobe, request, same ? null : shot) && mine == turn)
            {
                if (!same) ViewButtons[(int)shot].IsChecked = true;
                shown = request;
                view!.Visibility = Visibility.Visible;
                Message.Text = "";
                tidy.Stop(); tidy.Start();
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { if (mine == turn) Fail(error); }
    }

    private void Fill(DressingRow[] rows, bool outfit)
    {
        int selected = (Rows.SelectedItem as DressingRow)?.Worn.Slot ?? WearSlots.Armour;
        updating = true;
        Ui.SetRows(Rows, rows);
        Rows.SelectedItem = rows.FirstOrDefault(r => r.Worn.Slot == selected);
        updating = false;
        ResetAll.IsEnabled = rows.Length > 0 && Model.CanResetClothes;
        Undo.IsEnabled = rows.Length > 0 && Model.CanUndoClothes;
        Redo.IsEnabled = rows.Length > 0 && Model.CanRedoClothes;
        Sets.IsEnabled = rows.Length > 0;
        OffAll.IsEnabled = outfit || rows.Any(r => r.Worn.Now is not null);
        var (entries, _, had) = Model.DressingChanges([.. rows.Select(r => r.Worn)]);
        bool undyed = !Model.CanDye && entries.Any(e => e.Parts.Length > 0);
        PutIn.IsEnabled = Model.HasDocument && entries.Length > 0 && !undyed;
        PutIn.ToolTip = Tr.Text(had > 0 && entries.Length == 0 ? "dressing.save_had_all" : "dressing.save_hint");
        if (Model.HasDocument && undyed) Header.Notice.Show(Tr.Text("dye.unknown"));
        else Header.Notice.Show(!Model.HasDocument ? Tr.Text("dressing.no_save") : outfit ? Tr.Text("dressing.no_gear") : "", info: true);
        Select(); Ui.FitAutoColumns(Rows);
    }

    private void Clear(string problem)
    {
        Fill([], false);
        Release();
        Header.Notice.Show(problem);
        Message.Text = "";
    }
    private void Fail(Exception error)
    {
        Release();
        Header.Notice.Show(Tr.Format("dressing.failed", ("reason", ErrorCodes.Describe(error))));
        Message.Text = "";
    }

    private FigureView Figure()
    {
        if (view is null)
        {
            // Hidden until there is something to see: a window inside the window covers the message.
            view = new() { Visibility = Visibility.Hidden };
            view.Failed += Fail;
            // Turned by hand it is none of the views any more.
            view.Moved += () => { foreach (var button in ViewButtons) button.IsChecked = false; };
            Stage.Children.Add(view);
        }
        return view;
    }
    private void Release()
    {
        release.Stop(); tidy.Stop();
        turn++;
        (opening, shown) = (null, null);
        if (view is null) return;
        Stage.Children.Remove(view);
        view.Dispose();
        view = null;
        Tidy();
    }
    private void Tidy()
    {
        tidy.Stop();
        _ = Task.Run(() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true));
    }

    private async void Select()
    {
        int mine = ++picked;
        var row = Rows.SelectedItem as DressingRow;
        SelectedTitle.Text = row is null ? "" : $"{row.Place} · {row.Name}";
        Off.IsEnabled = row?.Worn.Now is not null;
        Reset.IsEnabled = row?.Worn.Changed == true;
        foreach (var (button, hint) in ((Button, string)[])[(Off, "dressing.off"), (Reset, "dressing.reset")])
        {
            string text = Tr.Text(hint) + (row is null ? "" : $": {row.Place}");
            button.ToolTip = text;
            System.Windows.Automation.AutomationProperties.SetName(button, text);
        }
        bool dyes = row is { Seen: true, Worn.Now: not null } && GearCatalog.Shared.CanDye(row.Worn.Now.Item);
        SlotNotice.Text = row is { Seen: false } ? Tr.Text("dressing.unseen") : row?.Worn.Now is not null && !dyes ? Tr.Text("dressing.dye.none") : "";
        if (!dyes || opening is null) { Ui.Show(false, Dyes); return; }
        try
        {
            var (wardrobe, character, item) = (await opening, Model.DressingCharacter, row!.Worn.Now!);
            if (dyeable is not var (who, what, _) || (who, what) != (character, item.Item)) dyeable = (character, item.Item, await Task.Run(() => wardrobe.DyeChoices(character, item.Item)));
            if (mine != picked) return;
            materials ??= await Task.Run(() => wardrobe.MaterialPictures().ToDictionary(p => p.Key, p => (ImageSource?)ItemImages.Read(p.Value, 96)));
            if (mine != picked) return;
            Dyes.Show(item.Item, item.Dyes, dyeable.Value.Choices, wardrobe.Dyes, materials);
            Ui.Show(true, Dyes);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { if (mine == picked) Fail(error); }
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e) { if (!updating) Select(); }
    private void OnCharacter(object sender, SelectionChangedEventArgs e)
    {
        if (updating || DataContext is not MainViewModel || Characters.SelectedIndex < 0) return;
        Model.DressingCharacter = MainViewModel.DressingCharacters[Characters.SelectedIndex];
        Refresh();
    }
    private void OnFrameSize(object sender, SizeChangedEventArgs e)
    {
        bool low = e.NewSize.Height < LowFrame;
        var along = low ? Orientation.Horizontal : Orientation.Vertical;
        (One.Orientation, All.Orientation, Steps.Orientation) = (along, along, along);
        foreach (var part in new FrameworkElement[] { One, AllTitle, All }) DockPanel.SetDock(part, low ? Dock.Left : Dock.Top);
        DockPanel.SetDock(Steps, low ? Dock.Left : Dock.Bottom);
        AllTitle.Margin = low ? new(10, 0, 2, 0) : new(0, 12, 0, 2);
        Steps.Margin = low ? new(10, 0, 0, 0) : default;
        Tools.Margin = low ? new(6, 0, 0, 2) : new(6);
        Grid.SetRow(Tools, low ? 1 : 0);
        Grid.SetColumn(Stage, low ? 0 : 1); Grid.SetColumnSpan(Stage, low ? 2 : 1);
        Views.HorizontalAlignment = low ? HorizontalAlignment.Right : HorizontalAlignment.Center;
        Views.Margin = low ? new(8, 6, 8, 8) : new(0, 6, 0, 8);
        Ui.Show(!low, Mouse);
        Grid.SetColumn(Views, low ? 1 : 0); Grid.SetColumnSpan(Views, low ? 1 : 2);
    }
    private void OnShot(object sender, RoutedEventArgs e)
    {
        shot = Enum.Parse<FigureShot>((string)((RadioButton)sender).Tag);
        view?.Look(shot);
    }
    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Rows, source) is DataGridRow && Ui.FindParent<Button>(source) is null) OnChange(sender, e);
    }
    private async void OnChange(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is DressingRow pressed) Rows.SelectedItem = pressed;
        if (Rows.SelectedItem is not DressingRow row || opening is null) return;
        try
        {
            var (wardrobe, character, slot) = (await opening, Model.DressingCharacter, row.Worn.Slot);
            uint[] keys = await Task.Run(() => Seen(wardrobe, character, slot));
            if (!IsVisible || Model.DressingCharacter != character) return;
            var picker = new OutfitPickerWindow($"{Tr.Text("dressing.change")} · {row.Place}", "dressing.pick_hint", "dressing.put_on", keys, ItemCatalog.Shared.Category, Model.OwnedItems(), Model.DyesByItem()) { Owner = Window.GetWindow(this) };
            if (picker.ShowDialog() != true || picker.Picked is not var (key, source)) return;
            Model.TryOn(slot, new(key, source is null ? [] : Model.DyesByItem().GetValueOrDefault((source.Number, source.Key)) ?? []));
            Refresh();
        }
        catch (Exception error) when (error is not OutOfMemoryException) { Fail(error); }
    }
    private static uint[] Seen(Wardrobe wardrobe, uint character, int slot)
    {
        var known = ItemCatalog.Shared.Choices.Select(c => c.Key).ToHashSet();
        return [.. wardrobe.Slots.Items(character, slot).Where(known.Contains).AsParallel().Where(k => wardrobe.Shows(character, k))];
    }
    private async void OnSets(object sender, RoutedEventArgs e)
    {
        if (opening is null) return;
        try
        {
            var (wardrobe, character) = (await opening, Model.DressingCharacter);
            var sets = await Task.Run(() => ArmourSets.Of(Order.Take(ArmourSlots).SelectMany(slot => Seen(wardrobe, character, slot).Order().Select(k => (slot, k, ItemCatalog.Shared.InternalName(k))))));
            if (!IsVisible || Model.DressingCharacter != character) return;
            var (owned, dyes) = (Model.OwnedItems(), Model.DyesByItem());
            var picker = new ArmourSetWindow($"{Tr.Text("dressing.set").TrimEnd('…')} · {((ComboBoxItem)Characters.SelectedItem).Content}", sets, owned.Contains) { Owner = Window.GetWindow(this) };
            if (picker.ShowDialog() != true || picker.Picked is not { } pieces) return;
            // Of several that the player has, a dyed one.
            Model.TryOn(pieces.Select(p => (p.Slot, new WornItem(p.Item, owned[p.Item].Select(i => dyes.GetValueOrDefault((i.Number, i.Key)) ?? []).FirstOrDefault(d => d.Length > 0) ?? []))));
            Refresh();
        }
        catch (Exception error) when (error is not OutOfMemoryException) { Fail(error); }
    }
    private async void OnPutIn(object sender, RoutedEventArgs e)
    {
        var (entries, own, had) = Model.DressingChanges([.. Shown.Select(r => r.Worn)]);
        if (entries.Length == 0) return;
        string prompt = Tr.Text("dressing.save_prompt") + (had > 0 ? " " + Tr.Format("dressing.save_had", ("count", had)) : "");
        var window = new DyeImportWindow(Model, entries, "dressing.save", prompt, own) { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() == true) await Model.ApplyDyesAsync(window.Targets, "dressing.save");
    }
    private void OnDyes(DyePart[] dyes) { if (Rows.SelectedItem is DressingRow { Worn.Now: { } item } row) { Model.TryOn(row.Worn.Slot, item with { Dyes = dyes }); Refresh(); } }
    private void OnHide(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.DataContext is DressingRow row) { Model.Hide(row.Worn.Slot); Refresh(); } }
    private void OnOff(object sender, RoutedEventArgs e) { if (Rows.SelectedItem is DressingRow row) { Model.TakeOff(row.Worn); Refresh(); } }
    private void OnReset(object sender, RoutedEventArgs e) { if (Rows.SelectedItem is DressingRow row) { Model.ResetClothes(row.Worn.Slot); Refresh(); } }
    private void OnUndo(object sender, RoutedEventArgs e) { Model.UndoClothes(); Refresh(); }
    private void OnRedo(object sender, RoutedEventArgs e) { Model.RedoClothes(); Refresh(); }
    private void OnOffAll(object sender, RoutedEventArgs e) { Model.TakeOffAll([.. Shown.Select(r => r.Worn)]); Refresh(); }
    private void OnResetAll(object sender, RoutedEventArgs e) { Model.ResetClothes(); Refresh(); }
}
