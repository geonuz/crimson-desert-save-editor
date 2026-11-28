using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed class FurnitureRow(FurnitureState state)
{
    public FurnitureState Record { get; } = state;
    public FurnitureEntry Entry => Record.Entry;
    public ushort Key => Entry.Key;
    public string Name { get; } = ItemCatalog.Shared.Name(state.Entry.Item);
    public string Group { get; } = FurnitureText.GroupName(state.Entry.Group);
    public string Path { get; } = FurnitureText.GroupPath(state.Entry.Group);
    public System.Windows.Media.ImageSource? Icon => ItemImages.Get(Entry.Item, 32);
    public bool Done => Record.Registered;
    public bool Dim => !Record.Registered;
    public string State => Tr.Text(Done ? "furniture.state.registered" : "furniture.state.unregistered");
    public string CostText { get; } = FurnitureText.Cost(state.Entry);
    // Sorted by the sum of its currencies.
    public ulong CostOrder => Entry.Cost.Aggregate(0UL, (sum, c) => sum + c[1]);
    // One value per catalog stat, in the catalog's order; empty where the part brings none.
    public uint Value0 => Value(0); public uint Value1 => Value(1); public uint Value2 => Value(2); public uint Value3 => Value(3);
    public uint Value4 => Value(4); public uint Value5 => Value(5); public uint Value6 => Value(6);
    public string Text0 => Text(0); public string Text1 => Text(1); public string Text2 => Text(2); public string Text3 => Text(3);
    public string Text4 => Text(4); public string Text5 => Text(5); public string Text6 => Text(6);
    private uint Value(int index) => index < FurnitureCatalog.Shared.Stats.Length ? Entry.Stat(FurnitureCatalog.Shared.Stats[index].Key) : 0;
    private string Text(int index) => Value(index) is > 0 and var v ? v.ToString("N0") : "";
}

public static class FurnitureText
{
    public static string GroupName(ushort key) => FurnitureCatalog.Shared.Group(key) is { } g ? FurnitureCatalog.Name(g.Names, Tr.Language) : key.ToString();
    // The top tab and the sub tab, as the game's housing book shows them.
    public static string GroupPath(ushort key) => FurnitureCatalog.Shared.Group(key) is { Parent: > 0 } g ? $"{GroupName(g.Parent)} › {GroupName(key)}" : GroupName(key);
    public static string StatName(FurnitureStat stat) => FurnitureCatalog.Name(stat.Names, Tr.Language);
    public static string Cost(FurnitureEntry entry) => string.Join(" · ", entry.Cost.Select(c => $"{ItemCatalog.Shared.Name((uint)c[0])} {c[1]:N0}"));
    public static string Stats(FurnitureEntry entry) => string.Join(" · ", FurnitureCatalog.Shared.Stats.Where(s => entry.Stat(s.Key) > 0).Select(s => $"{StatName(s)} {entry.Stat(s.Key):N0}"));
}

public partial class FurniturePage : UserControl
{
    private sealed record GroupChoice(string Text, ushort[] Groups) { public override string ToString() => Text; }
    private MainViewModel Model => (MainViewModel)DataContext;
    private FurnitureRow[] all = [], shown = [];
    private TypingDelay? typing;
    private bool filling;
    public FurniturePage()
    {
        InitializeComponent();
        Choices();
        StatColumns();
        Ui.Follow(this, nameof(MainViewModel.Furniture), Refresh);
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) return;
            PictureColumn.Visibility = SettingsStore.Current.ShowIcons ? Visibility.Visible : Visibility.Collapsed;
            Ui.FitAutoColumns(Rows);
        };
    }
    // The tab and stat choices, rebuilt on refresh so they follow a language change. Top tabs take in their sub tabs.
    private void Choices()
    {
        filling = true;
        int group = Math.Max(0, GroupFilter.SelectedIndex), stat = Math.Max(0, StatFilter.SelectedIndex);
        var groups = FurnitureCatalog.Shared.Groups;
        var choices = new List<GroupChoice> { new(Tr.Text("All"), []) };
        foreach (var top in groups.Where(g => g.Parent == 0))
        {
            choices.Add(new(FurnitureText.GroupName(top.Key), [top.Key, .. groups.Where(g => g.Parent == top.Key).Select(g => g.Key)]));
            choices.AddRange(groups.Where(g => g.Parent == top.Key).Select(g => new GroupChoice(FurnitureText.GroupPath(g.Key), [g.Key])));
        }
        GroupFilter.ItemsSource = choices; GroupFilter.SelectedIndex = Math.Min(group, choices.Count - 1);
        StatFilter.ItemsSource = new[] { Tr.Text("All") }.Concat(FurnitureCatalog.Shared.Stats.Select(FurnitureText.StatName)).ToArray();
        StatFilter.SelectedIndex = stat;
        filling = false;
    }
    private void StatColumns()
    {
        foreach (var column in Rows.Columns.Where(c => c.SortMemberPath.StartsWith("Value", StringComparison.Ordinal)).ToArray()) Rows.Columns.Remove(column);
        // Numbers line up on the right, under a header that names the stat.
        var style = new Style(typeof(TextBlock), (Style)FindResource(typeof(TextBlock)));
        style.Setters.Add(new Setter(HorizontalAlignmentProperty, HorizontalAlignment.Right)); style.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 6, 0)));
        for (int i = 0; i < Math.Min(7, FurnitureCatalog.Shared.Stats.Length); i++)
        {
            string header = FurnitureText.StatName(FurnitureCatalog.Shared.Stats[i]);
            // When the table is wider than its side, the grid narrows the last columns down to their minimum: keep the whole
            // header (its 8 + 8 padding and the 13 of the sort arrow) so the table scrolls instead of cutting the names off.
            var measure = new TextBlock { Text = header, FontFamily = Rows.FontFamily, FontSize = Rows.FontSize };
            measure.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Rows.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding($"Text{i}"), SortMemberPath = $"Value{i}",
                Width = DataGridLength.Auto, MinWidth = Math.Max(48, Math.Ceiling(measure.DesiredSize.Width) + 30), ElementStyle = style
            });
        }
    }
    private void Refresh()
    {
        Choices();
        StatColumns();
        all = (Model.Furniture ?? []).Select(s => new FurnitureRow(s)).ToArray();
        Filter();
    }
    // The state filter's order: all, registered, not registered.
    private static readonly bool?[] States = [null, true, false];
    private void Filter()
    {
        // Keep the selection across a registration or a filter change; the rows are rebuilt every time.
        var keys = Selected.Select(r => r.Key).ToHashSet();
        var groups = (GroupFilter.SelectedItem as GroupChoice)?.Groups ?? [];
        var state = States[Math.Max(0, StateFilter.SelectedIndex)];
        int stat = StatFilter.SelectedIndex - 1;
        string query = Search.Text.Trim();
        shown = all.Where(r => (groups.Length == 0 || groups.Contains(r.Entry.Group)) && (state is null || r.Done == state) &&
            (stat < 0 || r.Entry.Stat(FurnitureCatalog.Shared.Stats[stat].Key) > 0) &&
            (query.Length == 0 || $"{r.Name} {r.Path} {r.Key} {r.Entry.Item}".Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        // A stat filter lists the parts that bring the most of it first.
        if (stat >= 0) shown = shown.OrderByDescending(r => r.Entry.Stat(FurnitureCatalog.Shared.Stats[stat].Key)).ToArray();
        Ui.SetRows(Rows, shown);
        foreach (var row in shown.Where(r => keys.Contains(r.Key))) Rows.SelectedItems.Add(row);
        Count.Text = Model.Furniture is null ? Tr.Text("ui.load_prompt") : Tr.Count(all.Length, shown.Length, "furniture.count", all.Count(r => r.Done));
        Ui.FitAutoColumns(Rows);
        Select();
    }
    private FurnitureRow[] Selected => Rows.SelectedItems.Cast<FurnitureRow>().ToArray();
    private void Select()
    {
        var rows = Selected;
        var row = rows.Length == 1 ? rows[0] : null;
        SelectedTitle.Text = rows.Length switch { 0 => Tr.Text("ui.select_item"), 1 => rows[0].Name, _ => Tr.Format("furniture.selected", ("count", rows.Length.ToString("N0"))) };
        Picture.Source = row is null ? null : ItemImages.Get(row.Entry.Item, 180);
        Picture.Visibility = Picture.Source is null ? Visibility.Collapsed : Visibility.Visible;
        Summary.Text = row is null ? "" : Tr.Format("furniture.summary", ("group", row.Path), ("state", row.State), ("cost", row.CostText), ("stats", FurnitureText.Stats(row.Entry)));
        Summary.Visibility = Summary.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Description.Text = row is null ? "" : ItemCatalog.Shared.Description(row.Entry.Item);
        Description.Visibility = Description.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        // A save from before 2.06 has no housing book; every other reason is that the selection is already registered.
        bool book = Model.HasFurnitureBook;
        RegisterSelected.IsEnabled = book && rows.Any(r => !r.Done);
        RegisterShown.IsEnabled = book && shown.Any(r => !r.Done);
        Hint.Text = Model.Furniture is null ? "" : !book ? Tr.Text("furniture.no_book") : rows.Length > 0 && rows.All(r => r.Done) ? Tr.Text("furniture.already") : "";
        Hint.Visibility = Hint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
    private void OnFilterChanged(object sender, SelectionChangedEventArgs e) { if (DataContext is MainViewModel && IsInitialized && !filling) Filter(); }
    private void OnSearchChanged(object sender, TextChangedEventArgs e) => (typing ??= new(() => { if (DataContext is MainViewModel) Filter(); })).Restart(sender);
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => Select();
    private async void OnRegisterSelected(object sender, RoutedEventArgs e) => await Model.RegisterFurnitureAsync(Selected.Where(r => !r.Done).Select(r => r.Entry).ToArray());
    // Every unregistered part the filters show.
    private async void OnRegisterShown(object sender, RoutedEventArgs e) => await Model.RegisterFurnitureAsync(shown.Where(r => !r.Done).Select(r => r.Entry).ToArray());
}
