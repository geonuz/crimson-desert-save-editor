using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed record ResidentRow(Companion Record)
{
    public string Name => CharacterText.Get(Record.Key).Name;
    // Several kinds share one game name (three Jellyfish); the internal name tells them apart, as in the picker.
    public string Variant => CharacterText.Get(Record.Key).InternalName.Replace("Animal_", "").Replace('_', ' ');
    public ImageSource? Icon => Image(Record.Key, 96);
    // The cut-out icon of the item the kind is caught as, as the fishing tab shows; the character art has none for most.
    public static ImageSource? Image(uint key, uint size) =>
        (CompanionTypes.Shared.Residents.GetValueOrDefault(key) is { } kind ? ItemImages.Get(kind.Item, size) : null) ?? CharacterText.Picture(key, size);
    public ResidentKind? Kind => CompanionTypes.Shared.Residents.GetValueOrDefault(Record.Key);
}

/// <summary>
/// The fish in the camp pond (Group "fish") or the insects in the insect storage ("insect"). Each is a companion record that
/// stands there; adding one copies where the last one stands, so the game has to have put one there first. Only kinds the game
/// takes in as items can be added: up to 30, plus one of each unique creature.
/// </summary>
public partial class ResidentPage : UserControl
{
    public string Group { get; set; } = "fish";
    // The text keys of this page: pond.* for the fish, insect.* for the insects.
    private string Keys => Group == "fish" ? "pond" : "insect";
    private MainViewModel Model => (MainViewModel)DataContext;
    private ResidentRow[] all = [];
    private TypingDelay? typing;
    // Read once per change of the companions, as the companion page does: selecting a row reads no quest block.
    private HashSet<ulong>? questLinked;
    public ResidentPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { Header.HelpTopic = Keys + ".title"; Tr.Bind(Add, ContentControl.ContentProperty, Keys + ".add"); Tr.Bind(Remove, ContentControl.ContentProperty, Keys + ".remove"); };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) return;
            PictureColumn.Visibility = Appearance.Applied.ShowIcons ? Visibility.Visible : Visibility.Collapsed;
            PictureColumn.MinWidth = (double)FindResource("PictureSize") + 8;
            Refresh();
        };
        Ui.Follow(this, nameof(MainViewModel.Companions), Refresh);
        Ui.Follow(this, nameof(MainViewModel.ResidentLimitsUnlocked), Refresh);
    }
    private void Refresh()
    {
        if (DataContext is not MainViewModel) return;
        questLinked = null;
        all = (Model.Companions ?? []).Where(c => c.Group == Group).Select(c => new ResidentRow(c)).ToArray();
        Filter();
    }
    private void Filter()
    {
        var selected = (Rows.SelectedItem as ResidentRow)?.Record;
        string query = Search.Text.Trim();
        var shown = all.Where(r => query.Length == 0 || $"{r.Name} {r.Variant} {r.Record.Key} {r.Record.Number}".Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        Ui.SetRows(Rows, shown);
        Rows.SelectedItem = shown.FirstOrDefault(r => r.Record == selected);
        var (counted, unique) = SaveDocument.ResidentCount(Group, Model.Companions ?? []);
        Count.Text = Model.Companions is null ? Tr.Text("ui.load_prompt") : Tr.Count(all.Length, shown.Length) + " · " +
            Tr.Format("resident.capacity", ("count", counted.ToString("N0")), ("limit", SaveDocument.ResidentLimit.ToString("N0")), ("unique", unique.ToString("N0")));
        // A new one stands where the last one does, so the game must have put one there first.
        string? block = Model.Companions is null ? "ui.load_prompt" : !Model.CanAddTo(Group) ? Keys + ".first"
            : SaveDocument.CompanionChoices(Group, Model.Companions, SettingsStore.Current.ResidentLimitsUnlocked).Length == 0 ? Keys + ".full" : null;
        Add.IsEnabled = block is null;
        Add.ToolTip = Tr.Text(block ?? Keys + ".add_hint");
        // Why nothing can be added holds for the whole tab: red when the game has to put one there first, blue when it is full.
        Header.Notice.Show(block is null or "ui.load_prompt" ? "" : Tr.Text(block), info: block == Keys + ".full");

        Ui.FitAutoColumns(Rows);
        Select();
    }
    private void Select()
    {
        var row = Rows.SelectedItem as ResidentRow;
        SelectedTitle.Text = row?.Name ?? Tr.Text("ui.select_item");
        string description = row is null ? "" : CharacterText.Description(row.Record.Key);
        var picture = row is null ? null : ResidentRow.Image(row.Record.Key, 280);
        Picture.Source = picture;
        Picture.Visibility = picture is null ? Visibility.Collapsed : Visibility.Visible;
        Description.Text = description;
        Description.Visibility = description.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        string? block = row is null ? null : Model.ReleaseBlock(row.Record, questLinked ??= Model.QuestLinked());
        Remove.IsEnabled = row is not null && block is null;
        Hint.Text = block is null ? "" : Tr.Text("companion.release_block." + block);

        Note.Text = row?.Kind is { Unique: true } ? Tr.Text("resident.unique") : "";
        Note.Visibility = Note.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
    private void OnSearch(object sender, TextChangedEventArgs e) => (typing ??= new(() => { if (DataContext is MainViewModel) Filter(); })).Restart(sender);
    private void OnSelect(object sender, SelectionChangedEventArgs e) => Select();
    // The kinds the game takes in as items (a unique one once); the internal name tells apart kinds that share a name.
    private ItemSearchWindow Picker(bool allowOverLimit) => new(SaveDocument.CompanionChoices(Group, Model.Companions ?? [], allowOverLimit).Select(k =>
    {
        var text = CharacterText.Get(k);
        return new ItemSearchWindow.Choice(k, text.Name, text.InternalName.Replace("Animal_", "").Replace('_', ' '), text.InternalName, key => ResidentRow.Image(key, 96));
    }).OrderBy(c => c.Name, StringComparer.CurrentCulture).ToArray(), Tr.Text(Keys + ".pick"), Tr.Text(Keys + ".pick_hint"), Tr.Text("Internal Name"));
    private async void OnAdd(object sender, RoutedEventArgs e)
    {
        bool allowOverLimit = SettingsStore.Current.ResidentLimitsUnlocked;
        var dialog = Picker(allowOverLimit); dialog.Owner = Window.GetWindow(this);
        if (dialog.ShowDialog() != true || dialog.SelectedKey is not uint key) return;
        await Model.AddCompanionAsync(key, allowOverLimit);
        // Show the new one, which the game lists last.
        Rows.SelectedItem = Rows.Items.Cast<ResidentRow>().LastOrDefault(r => r.Record.Key == key);
        if (Rows.SelectedItem is { } row) Rows.ScrollIntoView(row);
    }
    // Undo brings it back, so there is no question first.
    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is ResidentRow row) await Model.RemoveCompanionAsync(row.Record);
    }
}
