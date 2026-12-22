using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed record ResidentRow(Companion Record)
{
    public string Name => CharacterText.Get(Record.Key).Name;
    public string Variant => CharacterText.Get(Record.Key).InternalName.Replace("Animal_", "").Replace('_', ' ');
    public ImageSource? Icon => Image(Record.Key, 96);
    public static ImageSource? Image(uint key, uint size) =>
        (CompanionTypes.Shared.Residents.GetValueOrDefault(key) is { } kind ? ItemImages.Get(kind.Item, size) : null) ?? CharacterText.Picture(key, size);
    public ResidentKind? Kind => CompanionTypes.Shared.Residents.GetValueOrDefault(Record.Key);
}

public partial class ResidentPage : UserControl
{
    public string Group { get; set; } = "fish";
    private string Keys => Group == "fish" ? "pond" : "insect";
    private MainViewModel Model => (MainViewModel)DataContext;
    private ResidentRow[] all = [];
    private HashSet<ulong>? questLinked;
    public ResidentPage()
    {
        InitializeComponent();
        TypingDelay.BindFilter(this, Search, Filter);
        Loaded += (_, _) => { Header.HelpTopic = Keys + ".title"; Tr.Bind(Add, ContentControl.ContentProperty, Keys + ".add"); Tr.Bind(Remove, ContentControl.ContentProperty, Keys + ".remove"); };
        Appearance.BindIconColumn(PictureColumn);
        IsVisibleChanged += (_, _) => { if (IsVisible) PictureColumn.MinWidth = (double)FindResource("PictureSize") + 8; };
        Ui.Follow(this, nameof(MainViewModel.Companions), Refresh, everyShow: true);
        Ui.Follow(this, nameof(MainViewModel.ResidentLimitsUnlocked), Refresh);
    }
    private void Refresh()
    {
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
        string? block = Model.Companions is null ? "ui.load_prompt" : !Model.CanAddTo(Group) ? Keys + ".first"
            : SaveDocument.CompanionChoices(Group, Model.Companions, SettingsStore.Current.ResidentLimitsUnlocked).Length == 0 ? Keys + ".full" : null;
        Add.IsEnabled = block is null;
        Add.ToolTip = Tr.Text(block ?? Keys + ".add_hint");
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
    private void OnSelect(object sender, SelectionChangedEventArgs e) => Select();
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
        Rows.SelectedItem = Rows.Items.Cast<ResidentRow>().LastOrDefault(r => r.Record.Key == key);
        if (Rows.SelectedItem is { } row) Rows.ScrollIntoView(row);
    }
    private async void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is ResidentRow row) await Model.RemoveCompanionAsync(row.Record);
    }
}
