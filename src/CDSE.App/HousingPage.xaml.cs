using System.IO;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;
using CDSE.Core.Saves;

namespace CDSE.App;

public static class HousingText
{
    // The name the game gives the place: the plot's knowledge (a DLC plot), the island (an Ocean plot), or Kliff's house.
    public static string PlotName(HousingPlotInfo plot)
        => plot.NameKnowledge != 0 && KnowledgeText.Find(plot.NameKnowledge) is { } text ? text.Name
            : plot.Kliff ? Tr.Text("housing.kliff_house") : plot.Name;

    public static string RegionName(HousingPlotInfo plot)
        => plot.Region.Length > 0 ? ManagementCatalog.Shared.RegionName(plot.Region, Tr.Language) : plot.NameKnowledge != 0 ? Tr.Text("housing.ocean") : "";

    public static string KindName(HouseKind kind) => kind switch
    {
        HouseKind.Free => Tr.Text("housing.kind_free"), HouseKind.Large => Tr.Text("housing.kind_large"),
        HouseKind.Medium => Tr.Text("housing.kind_medium"), HouseKind.Small => Tr.Text("housing.kind_small"), _ => "",
    };

    // The part kinds a save may lack, named as the player builds them.
    public static string TypeName(string type) => type switch
    {
        "HousingObjectSaveData" => Tr.Text("housing.kind.parts"),
        "FenceHousingObjectSaveData" => Tr.Text("housing.kind.fences"),
        "RoofHousingObjectSaveData" => Tr.Text("housing.kind.roofs"),
        "StairHousingObjectSaveData" => Tr.Text("housing.kind.stairs"),
        "CustomHouseRoomSaveData" => Tr.Text("housing.kind.rooms"),
        "MoldingHousingObjectSaveData" => Tr.Text("housing.kind.moldings"),
        "HousingPlacedPathSubGridSaveData" => Tr.Text("housing.kind.paths"),
        "CustomHouseHoleAnchorSaveData" => Tr.Text("housing.kind.holes"),
        _ when type.StartsWith("CurvedWall", StringComparison.Ordinal) => Tr.Text("housing.kind.curved"),
        _ => type,
    };

    public static string Counts(HouseCounts c) => Tr.Format("housing.counts", ("placed", c.Placed.ToString("N0")), ("structures", c.Structures.ToString("N0")),
        ("decorations", c.Decorations.ToString("N0")), ("rooms", c.Rooms.ToString("N0")), ("paths", c.PathTiles.ToString("N0")));

    /// <summary>The structures of a house by kind: walls and the other build parts, then fences, roofs, stairs, curved walls and moldings.</summary>
    public static CountLine[] StructureLines(HouseCounts c) => new (string Key, int Count)[]
    {
        ("housing.part.walls", c.Parts - c.Decorations), ("housing.kind.fences", c.Fences), ("housing.kind.roofs", c.Roofs),
        ("housing.kind.stairs", c.Stairs), ("housing.kind.curved", c.CurvedWalls), ("housing.kind.moldings", c.Moldings),
    }.Where(l => l.Count > 0).Select(l => new CountLine(Capital(Tr.Text(l.Key)), l.Count)).ToArray();
    // The kind names are written for the middle of a sentence; a line starts with a capital.
    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], System.Globalization.CultureInfo.CurrentCulture) + text[1..];

    /// <summary>The decorations of a house by the housing book's tab.</summary>
    public static CountLine[] DecorationLines(HousingPlot plot) => plot.Tabs.Select(t => new CountLine(
        FurnitureCatalog.Shared.Group(t.Tab) is { } group ? FurnitureCatalog.Name(group.Names, Tr.Language) : Tr.Text("housing.part.other"), t.Count)).ToArray();
}

public sealed record CountLine(string Name, int Count);

public sealed class HousingRow(HousingPlot record) : ObservableObject
{
    public HousingPlot Record { get; private set; } = record;
    public uint Key => Record.Key;
    public string Name => HousingText.PlotName(Record.Info);
    public string Region => HousingText.RegionName(Record.Info);
    public string Kind => HousingText.KindName(Record.Kind);
    public string State => Tr.Text(Record.Active ? "housing.active" : "housing.inactive");
    // A free construction house counts what its row holds. A ready-built house has no row: the save keeps only the furniture
    // placed on its plot, so its structures stay blank. An inactive plot shows neither.
    public int? Structures => Record.FreeBuild ? Record.Counts.Structures : null;
    public int? Furnishings => Record.FreeBuild ? Record.Counts.Decorations : Record.Owned ? Record.Placed : null;
    // The game's placed count: structures and decorations, the two columns before it.
    public int? PlacedCount => Record.FreeBuild ? Record.Counts.Placed : Furnishings;
    // Active plots show green, the others grey.
    public bool Done => Record.Active;
    public bool Dim => !Record.Active;
    internal void Update(HousingPlot value) { Record = value; OnPropertyChanged(""); }
}

/// <summary>The house plots: activated singly, by selection or all at once; a house exported from one and imported into another.</summary>
public partial class HousingPage : UserControl
{
    private MainViewModel Model => (MainViewModel)DataContext;
    private HousingRow[] Selected => Rows.SelectedItems.Cast<HousingRow>().ToArray();
    private HousingRow? Single => Selected is [var row] ? row : null;
    public HousingPage()
    {
        InitializeComponent();
        Ui.Follow(this, nameof(MainViewModel.Housing), Refresh);
        IsVisibleChanged += (_, e) => { if ((bool)e.NewValue) Ui.FitAutoColumns(Rows); };
    }

    private void Refresh()
    {
        var records = Model.Housing ?? [];
        var old = Rows.Items.Cast<HousingRow>().ToDictionary(r => r.Key);
        if (old.Keys.ToHashSet().SetEquals(records.Select(r => r.Key)))
            foreach (var record in records) old[record.Key].Update(record);
        else Rows.ItemsSource = records.Select(r => new HousingRow(r)).ToArray();
        Ui.FitAutoColumns(Rows);
        Count.Text = Model.Housing is null ? Tr.Text("ui.load_prompt")
            : Tr.Count(records.Length, records.Length, "housing.count", records.Count(r => r.Active));
        ActivateAll.IsEnabled = records.Any(r => r.CanActivate);
        if (Rows.SelectedItem is null && Rows.Items.Count > 0) Rows.SelectedItem = Rows.Items.Cast<HousingRow>().FirstOrDefault(r => r.Record.FreeBuild);
        Select();
    }

    private void Select()
    {
        var rows = Selected;
        var row = Single;
        SelectedTitle.Text = rows.Length switch { 0 => Tr.Text("ui.select_item"), 1 => rows[0].Name, _ => Tr.Format("housing.selected", ("count", rows.Length)) };
        string about = row?.Record.Info.NameKnowledge is uint key and not 0 ? KnowledgeText.Find(key)?.Description ?? "" : "";
        Summary.Text = about;
        Summary.Visibility = Summary.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        // Why the selected plot cannot take a house, or its house cannot turn.
        string? block = row is { Record.FreeBuild: true } ? SaveDocument.RotationBlock(row.Record) : null;
        // An inactive plot is the editor's own button away, so that one is blue.
        bool activate = block is null && row is { Record.CanImport: false, Record.Active: false };
        Hint.Show(row is null ? "" : block is not null ? Tr.Text("housing.rotate_block." + block) : row.Record.CanImport ? "" : activate ? Tr.Text("housing.activate_first")
            : Tr.Format("housing.furnished", ("count", row.Record.Placed.ToString("N0"))), info: activate);
        ActivateSelected.IsEnabled = rows.Any(r => r.Record.CanActivate);
        // A page is disabled while an edit runs, and its buttons then read as disabled whatever they were set to.
        bool built = row is { Record.FreeBuild: true } && row.Record.Counts.Total > 0;
        ShowCounts(row is { Record.FreeBuild: true } ? row.Record : null);
        Export.IsEnabled = built;
        Import.IsEnabled = row is { Record.CanImport: true };
        Rotate.IsEnabled = built && block is null;
    }

    // A free construction house's structures and decorations apart, each by kind.
    private void ShowCounts(HousingPlot? plot)
    {
        CountsPanel.Visibility = plot is null ? Visibility.Collapsed : Visibility.Visible;
        if (plot is null) return;
        var c = plot.Counts;
        StructureTitle.Text = $"{Tr.Text("housing.structures")} {c.Structures:N0}";
        StructureLines.ItemsSource = HousingText.StructureLines(c);
        DecorationTitle.Text = $"{Tr.Text("housing.furnishings")} {c.Decorations:N0}";
        DecorationLines.ItemsSource = HousingText.DecorationLines(plot);
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => Select();
    private async void OnActivateSelected(object sender, RoutedEventArgs e) => await Model.ActivatePlotsAsync(Selected.Where(r => r.Record.CanActivate).Select(r => r.Key).ToArray());
    private async void OnActivateAll(object sender, RoutedEventArgs e) => await Model.ActivatePlotsAsync((Model.Housing ?? []).Where(r => r.CanActivate).Select(r => r.Key).ToArray());

    private async void OnRotate(object sender, RoutedEventArgs e) { if (Single is { } row && Rotate.IsEnabled) await Model.RotateHouseAsync(row.Key, SettingsStore.Current.HousingLimitsUnlocked); }

    private static string FileName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    private async void OnExport(object sender, RoutedEventArgs e)
    {
        if (Single is not { Record.FreeBuild: true } row) return;
        var dialog = new SaveFileDialog { Filter = Tr.Text("housing.export_filter"), DefaultExt = CdseFiles.Extension, AddExtension = true,
            FileName = FileName(row.Name) + CdseFiles.Extension, OverwritePrompt = true };
        if (dialog.ShowDialog() == true) await Model.ExportHouseAsync(row.Key, dialog.FileName);
    }

    private async void OnImport(object sender, RoutedEventArgs e)
    {
        if (Single is not { Record.CanImport: true } row) return;
        var dialog = new OpenFileDialog { Filter = Tr.Text("housing.import_filter"), CheckFileExists = true };
        if (dialog.ShowDialog() != true) return;
        var layout = Model.ReadHouseFile(dialog.FileName, out string problem);
        if (layout is null || problem.Length > 0)
        {
            ThemedMessageBox.Show(problem, Tr.Text("housing.import"), MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        string source = layout.SourcePlot is uint plot ? HousingText.PlotName(HousingPlotInfo.Find(plot)) : Tr.Text("housing.unknown_plot");
        var warnings = new List<string>();
        int beyond = layout.BeyondBox;
        if (beyond > 0) warnings.Add(Tr.Format("housing.beyond_box", ("count", beyond.ToString("N0"))));
        if (layout.Counts.OverLimit) warnings.Add(Tr.Format("housing.over_limit", ("count", layout.Counts.Placed.ToString("N0")), ("limit", HouseCounts.PlacedLimit.ToString("N0"))));
        if (warnings.Count > 0 && !SettingsStore.Current.HousingLimitsUnlocked)
        {
            string blocked = Tr.Format("housing.limits_blocked", ("reasons", string.Join("\n", warnings.Select(w => "• " + w))));
            var labels = new Dictionary<MessageBoxResult, string> { [MessageBoxResult.OK] = Tr.Text("settings.open_limits"), [MessageBoxResult.Cancel] = Tr.Text("Close") };
            if (ThemedMessageBox.Show(Window.GetWindow(this), blocked, Tr.Text("housing.import"), MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel, labels) == MessageBoxResult.OK)
                (Window.GetWindow(this) as MainWindow)?.ShowSettings("limits");
            return;
        }
        var leftOut = new List<string>();
        if (layout.LeftOut is { CurvedWalls: > 0 } curved) leftOut.Add(Tr.Format("housing.left_out_curved", ("count", curved.CurvedWalls.ToString("N0"))));
        if (layout.LeftOut is { Holes: true }) leftOut.Add(Tr.Text("housing.left_out_holes"));
        static string Section(string heading, List<string> lines, string footer = "") => lines.Count == 0 ? ""
            : "\n\n" + Tr.Text(heading) + string.Concat(lines.Select(l => "\n• " + l)) + footer;
        string sections = Section("housing.import_warnings", warnings, "\n" + Tr.Text("housing.mod_built")) + Section("housing.import_left_out", leftOut);
        string prompt = Tr.Format("housing.import_prompt", ("file", Path.GetFileName(dialog.FileName)), ("plot", row.Name), ("source", source),
            ("counts", HousingText.Counts(layout.Counts)), ("sections", sections));
        if (ThemedMessageBox.Show(prompt, Tr.Text("housing.import"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await Model.ImportHouseAsync(row.Key, layout, allowOverLimit: SettingsStore.Current.HousingLimitsUnlocked);
    }
}
