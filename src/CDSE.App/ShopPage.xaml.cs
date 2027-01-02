using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed class ShopRow(ShopState record) : ObservableObject
{
    public ShopState Record { get; private set; } = record;
    public ushort Key => Record.Shop.Key;
    public string Region => Record.Shop.Region.Length == 0 ? "" : ShopCatalog.Shared.RegionName(Record.Shop.Region, Tr.Language);
    public string Kind => Tr.Text("shop.kind." + Record.Shop.Kind);
    public string Place => KnowledgeText.Find(Record.Shop.PlaceKnowledge)?.Name ?? "";
    public string Name => Record.CustomName is { Length: > 0 } name ? name : $"{Region} {Kind}".Trim();
    public string Running => Tr.Text(!Record.InSave ? "shop.not_owned" : Record.Open ? "shop.open" : "shop.closed");
    public string Editing => Tr.Text(Record.Editable ? "shop.editable" : "shop.read_only");
    public bool Done => Record.Open;
    public bool Dim => !Record.InSave;
    public string Hint => Record.Editable ? "" : Tr.Text(!Record.InSave ? "shop.open_first" : !Record.Operating ? "shop.no_renown" : "shop.no_levels");
    public string Level => Record.Operating ? Record.Shop.MaxLevel > 0 ? $"{Record.Level} / {Record.Shop.MaxLevel}" : $"{Record.Level}" : "—";
    internal void Update(ShopState value) { Record = value; OnPropertyChanged(""); }
}

public partial class ShopPage : UserControl
{
    private MainViewModel Model => (MainViewModel)DataContext;
    private ShopRow? Selected => Rows.SelectedItem as ShopRow;
    public ShopPage()
    {
        InitializeComponent();
        Ui.Follow(this, nameof(MainViewModel.Shops), Refresh);
    }
    private void Refresh()
    {
        var records = Model.Shops ?? [];
        var old = Rows.Items.Cast<ShopRow>().ToDictionary(r => r.Key);
        if (old.Keys.ToHashSet().SetEquals(records.Select(r => r.Shop.Key)))
            foreach (var record in records) old[record.Shop.Key].Update(record);
        else Rows.ItemsSource = records.Select(r => new ShopRow(r)).ToArray();
        Count.Text = Model.Shops is null ? Tr.Text("ui.load_prompt")
            : Tr.Count(records.Length, records.Length, "shop.count", records.Count(r => r.Open));
        Select();
    }
    private void Select()
    {
        var row = Selected;
        SelectedTitle.Text = row?.Name ?? Tr.Text("ui.select_item");
        Summary.Text = row is { Record.Operating: true }
            ? Tr.Format("shop.summary", ("high", row.Record.HighLevel?.ToString() ?? "—"), ("rewarded", row.Record.RewardedLevel?.ToString() ?? "—"),
                ("customers", row.Record.Customers?.ToString("N0") ?? "0"))
            : "";
        Ui.HideEmpty(Summary);
        Hint.Text = row?.Hint ?? "";
        LevelInput.ItemsSource = row is { Record.Editable: true } ? Enumerable.Range(1, (int)row.Record.Shop.MaxLevel).Select(i => (uint)i).ToArray() : null;
        LevelInput.SelectedItem = row?.Record.Level;
        LevelInput.IsEnabled = row is { Record.Editable: true };
        UpdateApply();
        bool decorable = row is { Record.Shop.Trigger: > 0 };
        Export.IsEnabled = decorable && row!.Record.Decorations > 0;
        Import.IsEnabled = decorable;
        DecorHint.Show(row is null ? "" : !decorable ? Tr.Text("shop.no_decor") : row.Record.Decorations == 0 ? Tr.Text("shop.nothing_placed") : "", info: decorable);
    }
    private void UpdateApply() { Apply?.IsEnabled = Selected is { Record.Editable: true } row && LevelInput.SelectedItem is uint level && level != row.Record.Level; }
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => Select();
    private void OnLevelChanged(object sender, SelectionChangedEventArgs e) => UpdateApply();
    private async void OnExport(object sender, RoutedEventArgs e)
    {
        if (Selected is not { Record.Decorations: > 0 } row) return;
        var dialog = new SaveFileDialog { Filter = Tr.Text("shop.export_filter"), DefaultExt = CdseFiles.Extension, AddExtension = true, FileName = Ui.FileName(row.Name) + CdseFiles.Extension, OverwritePrompt = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await Model.ExportShopAsync(row.Key, dialog.FileName);
    }
    private async void OnImport(object sender, RoutedEventArgs e)
    {
        if (Selected is not { Record.Shop.Trigger: > 0 } row) return;
        var dialog = new OpenFileDialog { Filter = Tr.Text("shop.import_filter"), CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        var layout = MainViewModel.ReadShopFile(dialog.FileName, out string problem);
        if (layout is null || layout.Shop != row.Key)
        {
            ThemedMessageBox.Show(Window.GetWindow(this), layout is null ? problem : Tr.Format("shop.other_shop", ("shop", OtherShop(layout.Shop))), Tr.Text("shop.import"), MessageBoxButton.OK);
            return;
        }
        string prompt = Tr.Format("shop.import_confirm", ("shop", row.Name), ("now", row.Record.Decorations.ToString("N0")), ("count", layout.Decorations.ToString("N0"))) +
            (layout.Items > 0 ? "\n\n" + Tr.Format("shop.import_items", ("count", layout.Items.ToString("N0"))) : "");
        if (ThemedMessageBox.Show(Window.GetWindow(this), prompt, Tr.Text("shop.import"), MessageBoxButton.YesNo, MessageBoxResult.No) == MessageBoxResult.Yes)
            await Model.ImportShopAsync(row.Key, layout);
    }
    private string OtherShop(ushort key) => Rows.Items.Cast<ShopRow>().FirstOrDefault(r => r.Key == key)?.Name ?? key.ToString();
    private async void OnApply(object sender, RoutedEventArgs e)
    {
        if (Selected is { Record.Editable: true } row && LevelInput.SelectedItem is uint level) await Model.SetShopLevelAsync(row.Key, level);
    }
}
