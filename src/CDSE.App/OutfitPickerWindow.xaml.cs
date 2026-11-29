using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.App;

/// <summary>
/// Every item a mercenary's outfit slot takes, the player's own first, each with the colors its look comes in: the default ones,
/// or the dye of one of the player's dyed items of that kind, as in the dye import. A look of an item the player has copies that
/// item's row, as the game's Apply Appearance does.
/// </summary>
public partial class OutfitPickerWindow : Window
{
    /// <summary>Item is the row the look copies: a dyed one of the player's, an undyed one for the default colors, or null for a
    /// new item's row (default colors, the player has none).</summary>
    public sealed record Option(InventoryItem? Item, string Text, string Enchant, Brush[] Swatches);

    public sealed partial class Row(uint key, Option[] options) : ObservableObject
    {
        public uint Key { get; } = key;
        public string Name { get; } = ItemCatalog.Shared.Name(key);
        public string Kind { get; } = GearRow.TypeName(GearCatalog.Shared.Wearables[key][0]);
        public ImageSource? Icon => ItemImages.Get(Key, 64);
        public Option[] Options { get; } = options;
        /// <summary>The player has one of these; the look copies it.</summary>
        public bool IsOwned => Options.Any(o => o.Item is not null);
        public string Owned => IsOwned ? Tr.Text(Options.Length > 1 ? "companion.outfit_owned_dyed" : "companion.outfit_owned") : "";
        public bool HasChoice => Options.Length > 1;
        // The player's own colors are what the game would copy, so a dyed one starts picked.
        [ObservableProperty] private Option choice = options.Length > 1 ? options[1] : options[0];
    }

    private readonly Row[] rows;
    /// <summary>The kind picked and the player's item its look copies (null: a new item's row in default colors).</summary>
    public (uint Key, InventoryItem? Source)? Picked => Rows.SelectedItem is Row row ? (row.Key, row.Choice.Item) : null;

    public OutfitPickerWindow(string title, uint[] keys, ILookup<uint, InventoryItem> owned, IReadOnlyDictionary<(ulong, uint), DyePart[]> dyes)
    {
        InitializeComponent();
        Title = title;
        PictureColumn.Visibility = SettingsStore.Current.ShowIcons ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => (Content as FrameworkElement)?.SetResourceReference(LayoutTransformProperty, "UiTransform");
        DyePart[] Dye(InventoryItem i) => dyes.GetValueOrDefault((i.Number, i.Key)) ?? [];
        Option[] Options(uint key)
        {
            var own = owned[key].ToArray();
            var dyed = own.Where(i => Dye(i).Length > 0).ToArray();
            return [new(own.Except(dyed).FirstOrDefault(), Tr.Text("companion.outfit_color_default"), "", []),
                .. dyed.Select(i => new Option(i, DyeText.Where(i), i.EnchantLevel is ushort level ? $"+{level}" : "", DyeText.Swatches(Dye(i))))];
        }
        rows = keys.Select(k => new Row(k, Options(k))).OrderBy(r => !r.IsOwned).ThenBy(r => r.Name, StringComparer.CurrentCulture).ToArray();
        Filter();
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void Filter()
    {
        string query = SearchBox.Text.Trim();
        var shown = rows.Where(r => r.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) || r.Key.ToString().Contains(query) ||
            ItemCatalog.Shared.InternalName(r.Key).Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        Rows.ItemsSource = shown;
        Count.Text = Tr.Count(rows.Length, shown.Length);
        Accept.IsEnabled = false;
    }
    private void OnFilter(object sender, TextChangedEventArgs e) { if (Rows is not null) Filter(); }
    private void OnSelection(object sender, SelectionChangedEventArgs e) => Accept.IsEnabled = Rows.SelectedItem is Row;
    private void OnAccept(object sender, RoutedEventArgs e) { if (Rows.SelectedItem is Row) DialogResult = true; }
    // A double click on a row picks it; one on the colors list only opens the list.
    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Rows, source) is DataGridRow && FindParent<ComboBox>(source) is null) OnAccept(sender, e);
    }
    private static T? FindParent<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null and not T) element = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        return element as T;
    }
}
