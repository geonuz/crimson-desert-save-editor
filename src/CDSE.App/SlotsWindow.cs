using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using CDSE.Core.Saves;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CDSE.App;

/// <summary>How a save's game version compares with the one this release was checked against.</summary>
public enum VersionFit { Reading, Unreadable, Match, Differs, Unsupported }

/// <summary>A save in the open window, with the game version read from the file after the list shows.</summary>
public sealed partial class SlotVersionRow(SaveSlot slot) : ObservableObject
{
    public SaveSlot Slot => slot;
    public string Path => slot.Path;
    public string Category => slot.Category;
    public string Group => slot.Group;
    public string Name => slot.Name;
    public string Folder => slot.Folder;
    public string SavedAt => slot.SavedAt;
    public string FileName => slot.FileName;
    public uint? GameVersion { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Fit), nameof(Version), nameof(Glyph), nameof(Tone), nameof(Notice))] private bool read;
    public void Show(uint? version) { GameVersion = version; Read = true; }
    public VersionFit Fit => !Read ? VersionFit.Reading : FitOf(GameVersion);
    /// <summary>0 (a save that does not record its version) cannot be told apart from another version, so it is a warning too.</summary>
    public static VersionFit FitOf(uint? version) => version switch
    {
        null => VersionFit.Unreadable,
        uint v when !SaveDocument.SupportedGameVersion(v) => VersionFit.Unsupported,
        uint v => v == SaveDocument.ParseGameVersion(Ui.GameVersion) ? VersionFit.Match : VersionFit.Differs
    };
    public string Version => Fit is VersionFit.Reading or VersionFit.Unreadable ? "" : GameVersion == 0 ? Tr.Text("ui.slot_version_unknown") : SaveDocument.FormatGameVersion(GameVersion!.Value);
    public string Glyph => Fit switch { VersionFit.Match => "status_ok", VersionFit.Differs => "status_suspect", VersionFit.Unsupported => "status_error", _ => "" };
    public string Tone => Fit switch { VersionFit.Match => "success", VersionFit.Differs => "warning", VersionFit.Unsupported => "error", _ => "" };
    /// <summary>What the version means for opening the save; also the warning asked before opening one that differs.</summary>
    public string Notice => Read ? NoticeOf(GameVersion) : "";
    public static string NoticeOf(uint? version) => FitOf(version) switch
    {
        VersionFit.Match => Tr.Format("ui.slot_version_ok", ("version", Ui.GameVersion)),
        VersionFit.Differs when version == 0 => Tr.Format("ui.slot_version_unrecorded", ("tested", Ui.GameVersion)),
        VersionFit.Differs => Tr.Format("ui.slot_version_differs", ("saved", SaveDocument.FormatGameVersion(version!.Value)), ("tested", Ui.GameVersion)),
        VersionFit.Unsupported => Tr.Text("ui.doctor_problem_game_version_old"),
        _ => ""
    };
}

public sealed class SlotsWindow : Window
{
    private readonly MainViewModel model;
    public DataGrid Rows { get; } = new() { IsReadOnly = true, AutoGenerateColumns = false, SelectionMode = DataGridSelectionMode.Single };
    private readonly TextBlock path = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 12) };
    private readonly TextBlock heading = Ui.Text("ui.slots");
    public NoticeBox Notice { get; } = new() { Margin = new(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
    // Reading a version decodes the whole save, so a file is read again only once it changes.
    private static readonly ConcurrentDictionary<string, (DateTime Modified, long Length, uint Version)> versions = new(StringComparer.OrdinalIgnoreCase);
    private int reading;
    // Opening reads the file's version first, so a double click or a held Enter could start it twice; and the window can be
    // closed while a save loads, after which it takes no answer.
    private bool opening, closed;
    public Button OpenButton { get; }
    public Button RemoveButton { get; }
    public SlotsWindow(MainViewModel model)
    {
        this.model = model; Ui.Setup(this, "ui.slots", 1120, 600);
        var root = new DockPanel { Margin = new(20) }; root.SetResourceReference(LayoutTransformProperty, "UiTransform"); Content = root;
        var top = new DockPanel { Margin = new(0, 0, 0, 12) }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        var actions = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(actions, Dock.Right); top.Children.Add(actions);
        actions.Children.Add(Ui.Button("ui.folder_settings", (_, _) => { if (Owner is MainWindow main) main.ShowSettings("backups"); Refresh(); }));
        actions.Children.Add(Ui.Button("Refresh", (_, _) => Refresh())); top.Children.Add(heading);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer); footer.Children.Add(path);
        var buttons = new DockPanel(); footer.Children.Add(buttons);
        buttons.Children.Add(Ui.Button("ui.open_file", async (_, _) => await OpenDirect()));
        RemoveButton = Ui.Button("ui.remove_recent", (_, _) => RemoveRecent()); buttons.Children.Add(RemoveButton);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = Ui.Button("Cancel", (_, _) => DialogResult = false); cancel.IsCancel = true; right.Children.Add(cancel);
        OpenButton = Ui.Button("ui.open_slot", async (_, _) => await OpenSelected(), "AccentButton"); OpenButton.IsDefault = true; right.Children.Add(OpenButton); buttons.Children.Add(right);
        footer.Children.Add(Notice);
        foreach (var (key, property, width) in new[] { ("ui.slot", "Name", 140d), ("ui.path", "Folder", -1d), ("ui.saved_at", "SavedAt", 180d), ("ui.filename", "FileName", 140d) })
            Rows.Columns.Add(new DataGridTextColumn { Header = Tr.Text(key), Binding = new Binding(property), Width = width < 0 ? new(1, DataGridLengthUnitType.Star) : new(width) });
        Rows.Columns.Insert(1, VersionColumn());
        var template = new DataTemplate();
        var label = new FrameworkElementFactory(typeof(TextBlock)); label.SetBinding(TextBlock.TextProperty, new Binding("Name")); label.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold); template.VisualTree = label;
        var groupTemplate = new ControlTemplate(typeof(GroupItem));
        var expander = new FrameworkElementFactory(typeof(Expander)); expander.SetValue(Expander.IsExpandedProperty, true); expander.SetBinding(HeaderedContentControl.HeaderProperty, new Binding("Name"));
        expander.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter))); groupTemplate.VisualTree = expander;
        Rows.GroupStyle.Add(new GroupStyle { HeaderTemplate = template, ContainerStyle = new Style(typeof(GroupItem)) { Setters = { new Setter(Control.TemplateProperty, groupTemplate) } } });
        Rows.SelectionChanged += (_, _) => SelectionChanged();
        Rows.MouseDoubleClick += async (_, e) => { if (ItemsControl.ContainerFromElement(Rows, e.OriginalSource as DependencyObject) is DataGridRow) await OpenSelected(); };
        Rows.PreviewKeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await OpenSelected(); } };
        var menu = new ContextMenu();
        void Action(string key, RoutedEventHandler action) { var item = new MenuItem(); Tr.Bind(item, HeaderedItemsControl.HeaderProperty, key); item.Click += action; menu.Items.Add(item); }
        Action("ui.load_save", async (_, _) => await OpenSelected());
        Action("ui.open_file_location", (_, _) =>
        {
            if (Rows.SelectedItem is SlotVersionRow slot && Path.GetDirectoryName(slot.Path) is { } folder)
                Ui.OpenFolder(this, folder, select: slot.Path);
        });
        Action("ui.copy_file_path", (_, _) => { if (Rows.SelectedItem is SlotVersionRow slot) Ui.Copy(slot.Path); });
        Rows.ContextMenu = menu; root.Children.Add(Rows); Refresh();
        // A closed window stops reading versions, as a newer Refresh does.
        Closed += (_, _) => { closed = true; reading++; };
    }
    // A status icon and the game version: green for the version this release was checked against, yellow for another, red for 1.x.
    private static DataGridTemplateColumn VersionColumn()
    {
        var cell = new FrameworkElementFactory(typeof(StackPanel)); cell.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        cell.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center); cell.SetBinding(ToolTipProperty, new Binding(nameof(SlotVersionRow.Notice)));
        var glyph = new FrameworkElementFactory(typeof(ActionGlyph)); glyph.SetValue(WidthProperty, 16d); glyph.SetValue(HeightProperty, 16d);
        glyph.SetValue(MarginProperty, new Thickness(0, 0, 6, 0)); glyph.SetBinding(ActionGlyph.KindProperty, new Binding(nameof(SlotVersionRow.Glyph)));
        var tones = new Style(typeof(ActionGlyph), Application.Current.TryFindResource(typeof(ActionGlyph)) as Style);
        foreach (string tone in new[] { "success", "warning", "error" })
            tones.Triggers.Add(new DataTrigger { Binding = new Binding(nameof(SlotVersionRow.Tone)), Value = tone, Setters = { new Setter(ActionGlyph.ForegroundProperty, new DynamicResourceExtension(tone)) } });
        glyph.SetValue(StyleProperty, tones); cell.AppendChild(glyph);
        var text = new FrameworkElementFactory(typeof(TextBlock)); text.SetBinding(TextBlock.TextProperty, new Binding(nameof(SlotVersionRow.Version))); cell.AppendChild(text);
        return new DataGridTemplateColumn { Header = Tr.Text("ui.doctor_check_game_version"), Width = new(130), SortMemberPath = nameof(SlotVersionRow.GameVersion), CellTemplate = new DataTemplate { VisualTree = cell } };
    }
    public void Refresh()
    {
        var rows = SaveLocations.Find(SettingsStore.Current).Select(s => new SlotVersionRow(s)).ToArray();
        Rows.ItemsSource = Ui.SlotGroups(rows); Rows.SelectedItem = rows.FirstOrDefault(r => string.Equals(r.Path, model.LoadedPath, StringComparison.OrdinalIgnoreCase));
        heading.Text = Tr.Text(rows.Length == 0 ? "ui.no_slots" : "ui.slots"); SelectionChanged();
        VersionsRead = ReadVersions(++reading, rows);
    }
    /// <summary>Done once every row of the last <see cref="Refresh"/> shows its game version.</summary>
    public Task VersionsRead { get; private set; } = Task.CompletedTask;
    // One file at a time off the UI thread; a newer Refresh stops the older pass.
    private async Task ReadVersions(int run, SlotVersionRow[] rows)
    {
        foreach (var row in rows)
        {
            uint? version = await Task.Run(() => VersionOf(row.Path)).ConfigureAwait(false);
            // The window may be built before a synchronization context exists, so the rows change on its own thread.
            if (Dispatcher.HasShutdownStarted) return;
            var update = Dispatcher.InvokeAsync(() =>
            {
                if (run != reading) return false;
                row.Show(version);
                if (row == Rows.SelectedItem) SelectionChanged();
                return true;
            });
            try { if (!await update) return; }
            catch (OperationCanceledException) when (Dispatcher.HasShutdownStarted) { return; }
        }
    }
    private static uint? VersionOf(string file)
    {
        try
        {
            var info = new FileInfo(file);
            if (!info.Exists) return null;
            var modified = info.LastWriteTimeUtc;
            long length = info.Length;
            if (versions.TryGetValue(info.FullName, out var cached) && cached.Modified == modified && cached.Length == length)
                return cached.Version;
            // A lock may go away without changing the timestamp. Zero is a valid, unversioned save.
            if (SaveDocument.ReadGameVersion(file) is not uint version) return null;
            versions[info.FullName] = (modified, length, version);
            return version;
        }
        catch (Exception error) when (error.IsFileError()) { return null; }
    }
    private void SelectionChanged()
    {
        var row = Rows.SelectedItem as SlotVersionRow; path.Text = row?.Path ?? "";
        bool unsupported = row?.Fit == VersionFit.Unsupported;
        OpenButton.IsEnabled = row is not null && File.Exists(row.Path) && !unsupported; RemoveButton.IsEnabled = row?.Category == "manual";
        Notice.Show(unsupported ? row!.Notice : "");
    }
    public void RemoveRecent()
    {
        if (Rows.SelectedItem is not SlotVersionRow { Category: "manual" } row) return;
        try { SettingsStore.Save(SettingsStore.Current with { RecentSaveFiles = SettingsStore.Current.RecentSaveFiles.Where(p => !string.Equals(Path.GetFullPath(p), row.Path, StringComparison.OrdinalIgnoreCase)).ToArray() }); }
        catch (Exception error) when (error.IsFileError())
        { ThemedMessageBox.Show(this, ErrorCodes.Describe(error), Tr.Text("Settings"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        Refresh();
    }
    private async Task OpenSelected() { if (Rows.SelectedItem is SlotVersionRow row && File.Exists(row.Path) && row.Fit != VersionFit.Unsupported) await Open(row.Path); }
    private async Task OpenDirect()
    {
        if (Ui.PickSave(this) is { } file) await Open(file);
    }
    private async Task Open(string file)
    {
        if (opening) return;
        opening = true;
        try
        {
            // A replacement may have the same size and timestamp. Confirm against the file, not the list cache.
            uint? version = await Task.Run(() => SaveDocument.ReadGameVersion(file));
            // Saving first, if the user chooses to, also waits; the window may be closed by then.
            if (closed || !ConfirmVersion(version) || !await model.ConfirmLeaveAsync() || closed) return;
            IsEnabled = false;
            if (await model.TryLoadFileAsync(file))
            {
                try { SettingsStore.Remember(file); }
                catch (Exception error) when (error.IsFileError())
                { ThemedMessageBox.Show(closed ? Ui.Owner : this, ErrorCodes.Describe(error), Tr.Text("Settings"), MessageBoxButton.OK, MessageBoxImage.Warning); }
                if (!closed) DialogResult = true;
            }
        }
        finally { opening = false; IsEnabled = true; }
    }
    // A 1.x save is refused here as the loader would; another version opens only once the user agrees.
    private bool ConfirmVersion(uint? version)
    {
        string title = Tr.Text("ui.doctor_check_game_version");
        switch (SlotVersionRow.FitOf(version))
        {
            case VersionFit.Unsupported:
                ThemedMessageBox.Show(this, SlotVersionRow.NoticeOf(version), title, MessageBoxButton.OK, MessageBoxImage.Error); return false;
            case VersionFit.Differs:
                return ThemedMessageBox.Show(this, SlotVersionRow.NoticeOf(version), title, MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning, MessageBoxResult.Cancel, new() { [MessageBoxResult.OK] = "ui.slot_version_open" }) == MessageBoxResult.OK;
            default: return true;
        }
    }
}
