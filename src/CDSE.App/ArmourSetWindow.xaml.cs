using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CDSE.Core.Characters;

namespace CDSE.App;

public partial class ArmourSetWindow : Window
{
    public sealed record Picture(uint Item, bool IsOwned)
    {
        public ImageSource? Icon => ItemImages.Get(Item, 64);
        public string Name => ItemCatalog.Shared.Name(Item);
        public double Opacity => IsOwned ? 1 : 0.45;
    }
    public sealed class Row(IReadOnlyList<SetPiece> pieces, Func<uint, bool> owned)
    {
        public IReadOnlyList<SetPiece> Pieces { get; } = pieces;
        public string Name { get; } = ItemCatalog.Shared.Name((pieces.FirstOrDefault(p => p.Slot == WearSlots.Armour) ?? pieces[0]).Item);
        public Picture[] Pictures { get; } = [.. pieces.Select(p => new Picture(p.Item, owned(p.Item)))];
        public int Owned => Pictures.Count(p => p.IsOwned);
        public string OwnedText => $"{Owned} / {Pieces.Count}";
    }

    private readonly Row[] rows;
    public IReadOnlyList<SetPiece>? Picked => (Rows.SelectedItem as Row)?.Pieces;

    public ArmourSetWindow(string title, IReadOnlyList<IReadOnlyList<SetPiece>> sets, Func<uint, bool> owned)
    {
        InitializeComponent();
        Title = title;
        Appearance.BindIconColumn(PictureColumn);
        Loaded += (_, _) => { (Content as FrameworkElement)?.SetResourceReference(LayoutTransformProperty, "UiTransform"); SearchBox.Focus(); };
        rows = [.. sets.Select(s => new Row(s, owned)).OrderByDescending(r => r.Owned).ThenBy(r => r.Name, StringComparer.CurrentCulture)];
        OwnedOnly.IsEnabled = rows.Any(r => r.Owned > 0);
        Filter();
    }

    private void Filter()
    {
        string query = SearchBox.Text.Trim();
        var shown = rows.Where(r => (OwnedOnly.IsChecked != true || r.Owned > 0) && r.Pictures.Any(p => p.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) || p.Item.ToString().Contains(query) ||
            ItemCatalog.Shared.InternalName(p.Item).Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        Ui.SetRows(Rows, shown);
        Count.Text = Tr.Count(rows.Length, shown.Length);
        Accept.IsEnabled = false;
    }
    private void OnSearch(object sender, TextChangedEventArgs e) { if (Rows is not null) Filter(); }
    private void OnOwnedOnly(object sender, RoutedEventArgs e) => Filter();
    private void OnSelection(object sender, SelectionChangedEventArgs e) => Accept.IsEnabled = Rows.SelectedItem is Row;
    private void OnAccept(object sender, RoutedEventArgs e) { if (Rows.SelectedItem is Row) DialogResult = true; }
    private void OnDoubleClick(object sender, MouseButtonEventArgs e) { if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Rows, source) is DataGridRow) OnAccept(sender, e); }
}
