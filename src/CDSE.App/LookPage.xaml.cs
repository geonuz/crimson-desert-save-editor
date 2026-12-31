using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CDSE.App.Preview;
using CDSE.Core.Characters;

namespace CDSE.App;

// Seen: there is a model of the item for this character.
public sealed class LookRow(LookSlot worn, bool seen)
{
    public LookSlot Worn { get; } = worn;
    public bool Seen { get; } = seen;
    public string Place => Tr.Text("look.slot." + Worn.Slot);
    public string Name => Worn.Now is { } item ? ItemCatalog.Shared.Name(item.Item) : "";
    public ImageSource? Icon => Worn.Now is { } item ? ItemImages.Get(item.Item, 64) : null;
    public string State => Tr.Text("look.state." + (Worn.Now is null ? Worn is { Changed: true, Own: not null } ? "off" : "empty" : !Seen ? "unseen" : Worn.Changed ? "tried" : "own"));
}

public partial class LookPage : UserControl
{
    // Coming back soon finds everything as it was; after that the memory is worth more.
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(1), Settled = TimeSpan.FromSeconds(3);
    private static readonly int[] Order = [WearSlots.Helmet, WearSlots.Cloak, WearSlots.Armour, WearSlots.Gloves, WearSlots.Boots, WearSlots.Necklace, WearSlots.MainHand, WearSlots.OffHand, WearSlots.TwoHanded, WearSlots.Ranged, WearSlots.Lantern];
    private readonly DispatcherTimer release = new() { Interval = Kept }, tidy = new() { Interval = Settled };
    private Task<Wardrobe>? opening;
    private FigureView? view;
    private FigureRequest? shown;
    private FigureShot shot;
    private int turn;
    private bool updating;
    private MainViewModel Model => (MainViewModel)DataContext;
    private LookRow[] Shown => Rows.ItemsSource as LookRow[] ?? [];

    public LookPage()
    {
        InitializeComponent();
        Appearance.BindIconColumn(PictureColumn);
        Ui.Follow(this, nameof(MainViewModel.ItemsView), Refresh, everyShow: true);
        release.Tick += (_, _) => Release();
        // Making a figure leaves far more behind than the editor needs otherwise.
        tidy.Tick += (_, _) => Tidy();
        IsVisibleChanged += (_, _) => { release.Stop(); if (!IsVisible && (view ?? (object?)opening) is not null) release.Start(); };
        Unloaded += (_, _) => Release();
        Select();
    }

    private async void Refresh()
    {
        int mine = ++turn;
        updating = true;
        Characters.SelectedIndex = MainViewModel.LookCharacters.ToList().IndexOf(Model.LookCharacter);
        updating = false;
        if (!Model.HasGame) { Clear(Tr.Text("look.no_game")); return; }
        try
        {
            if (view is null) Message.Text = Tr.Text("look.loading");
            var wardrobe = await (opening = Model.OpenWardrobeAsync());
            if (mine != turn) return;
            uint character = Model.LookCharacter;
            var slots = Model.LookSlots(wardrobe.Slots.Of(character));
            var request = Model.LookOf(slots);
            var rows = await Task.Run(() => slots.OrderBy(s => Array.IndexOf(Order, s.Slot)).Select(s => new LookRow(s, s.Now is null || wardrobe.Shows(character, s.Now.Item))).ToArray());
            if (mine != turn) return;
            Fill(rows, request.Outfit);
            if (!IsVisible || shown?.LooksLike(request) == true) return;
            if (await Figure().ShowAsync(wardrobe, request, shown?.Character == character ? null : shot) && mine == turn)
            {
                shown = request;
                view!.Visibility = Visibility.Visible;
                Message.Text = "";
                tidy.Stop(); tidy.Start();
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { if (mine == turn) Fail(error); }
    }

    private void Fill(LookRow[] rows, bool outfit)
    {
        int? selected = (Rows.SelectedItem as LookRow)?.Worn.Slot;
        Ui.SetRows(Rows, rows);
        Rows.SelectedItem = rows.FirstOrDefault(r => r.Worn.Slot == selected);
        ResetAll.IsEnabled = rows.Any(r => r.Worn.Changed);
        OffAll.IsEnabled = outfit || rows.Any(r => r.Worn.Now is not null);
        Header.Notice.Show(!Model.HasDocument ? Tr.Text("look.no_save") : outfit ? Tr.Text("look.no_gear") : "", info: true);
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
        Header.Notice.Show(Tr.Format("look.failed", ("reason", ErrorCodes.Describe(error))));
        Message.Text = "";
    }

    private FigureView Figure()
    {
        if (view is null)
        {
            // Hidden until there is something to see: a window inside the window covers the message.
            view = new() { Visibility = Visibility.Hidden };
            view.Failed += Fail;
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

    private void Select()
    {
        var row = Rows.SelectedItem as LookRow;
        SelectedTitle.Text = row is null ? Tr.Text("look.select") : row.Name.Length == 0 ? row.Place : $"{row.Place} · {row.Name}";
        Change.IsEnabled = row is not null;
        Off.IsEnabled = row?.Worn.Now is not null;
        Reset.IsEnabled = row?.Worn.Changed == true;
        SlotNotice.Text = row is { Seen: false } ? Tr.Text("look.unseen") : "";
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e) => Select();
    private void OnCharacter(object sender, SelectionChangedEventArgs e)
    {
        if (updating || DataContext is not MainViewModel || Characters.SelectedIndex < 0) return;
        Model.LookCharacter = MainViewModel.LookCharacters[Characters.SelectedIndex];
        Refresh();
    }
    private void OnShot(object sender, RoutedEventArgs e)
    {
        shot = Enum.Parse<FigureShot>((string)((Button)sender).Tag);
        view?.Look(shot);
    }
    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Rows, source) is DataGridRow) OnChange(sender, e);
    }
    private async void OnChange(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not LookRow row || opening is null) return;
        try
        {
            var (wardrobe, character, slot) = (await opening, Model.LookCharacter, row.Worn.Slot);
            var known = ItemCatalog.Shared.Choices.Select(c => c.Key).ToHashSet();
            uint[] keys = await Task.Run(() => wardrobe.Slots.Items(character, slot).Where(known.Contains).AsParallel().Where(k => wardrobe.Shows(character, k)).ToArray());
            if (!IsVisible || Model.LookCharacter != character) return;
            var picker = new OutfitPickerWindow($"{Tr.Text("look.change")} · {row.Place}", "look.pick_hint", "look.put_on", keys, ItemCatalog.Shared.Category, Model.LookSources(), Model.DyesByItem()) { Owner = Window.GetWindow(this) };
            if (picker.ShowDialog() != true || picker.Picked is not var (key, source)) return;
            Model.TryOn(slot, new(key, source is null ? [] : Model.DyesByItem().GetValueOrDefault((source.Number, source.Key)) ?? []));
            Refresh();
        }
        catch (Exception error) when (error is not OutOfMemoryException) { Fail(error); }
    }
    private void OnOff(object sender, RoutedEventArgs e) { if (Rows.SelectedItem is LookRow row) { Model.TakeOff(row.Worn); Refresh(); } }
    private void OnReset(object sender, RoutedEventArgs e) { if (Rows.SelectedItem is LookRow row) { Model.ResetLook(row.Worn.Slot); Refresh(); } }
    private void OnOffAll(object sender, RoutedEventArgs e) { Model.TakeOffAll([.. Shown.Select(r => r.Worn)]); Refresh(); }
    private void OnResetAll(object sender, RoutedEventArgs e) { Model.ResetLook(); Refresh(); }
}
