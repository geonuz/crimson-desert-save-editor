using System.Globalization;
using System.IO;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows;
using Microsoft.Win32;

namespace CDSE.App;

public sealed partial class SettingsWindow : Window
{
    private static readonly string[] PageKeys = ["general", "limits", "backups", "theme", "data"];
    private static readonly double[] ScalePresets = [0.8, 0.9, 1.0, 1.1, 1.25, 1.5];
    private static readonly int[] RetentionPresets = [5, 10, 20, 50, 0];
    private static readonly string[] ThemeModes = ["dark", "light", "system", "custom"];

    private readonly EditorSettings initial;
    private EditorSettings Baseline => Result ?? initial;
    private readonly string? currentFile;
    private readonly Action<EditorSettings>? onApply;
    private readonly ComboBox language = new(), startup = new(), backupMode = new(), retention = new();
    private readonly ComboBox font = new(), scale = new(), preset = new();
    private readonly Dictionary<string, RadioButton> themeButtons = [];
    private string selectedTheme = "dark";
    private readonly CheckBox autoSave = new(), autoGame = new(), compact = new(), showIcons = new();
    private readonly CheckBox unlockLimits = new(), unlockHousing = new(), unlockQuestRecovery = new(), unlockWorkerLimit = new(), unlockUniqueCompanions = new(),
        unlockResidentLimits = new(), unlockBagLimits = new(), mirrorBackups = new(), autoSync = new();
    private (CheckBox Box, string Key)[] limitSwitches;
    private readonly TextBox saveRoot = new(), extraRoot = new(), gameRoot = new();
    private readonly Dictionary<string, TextBox> edits = [];
    private readonly Dictionary<string, Border> swatches = [];
    private Dictionary<string, string> custom;
    private readonly Border preview = new() { Padding = new(12), BorderThickness = new(1), CornerRadius = new(8) };
    private readonly Grid pages = new();
    private readonly TextBlock systemThemeHint = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 10) };
    private Border customColorsCard;
    private readonly TextBlock recentSummary = new() { TextWrapping = TextWrapping.Wrap };
    private Button cleanRecentButton, clearRecentButton;
    private readonly TextBlock syncStateText = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock dlcStateText = new() { FontWeight = FontWeights.SemiBold };
    private Button clearCacheButton;
    private readonly TextBlock syncStatus = Ui.Text("");
    private readonly Button applyButton;
    private readonly TextBlock applyFeedback = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
    private string[] recentFiles;
    private bool resetLayoutRequested;
    private bool updating, synchronizing;
    private string manualSave = "", manualGame = "";
    private bool previewed;

    public ListBox Navigation { get; } = new()
    {
        BorderThickness = new(0),
        Background = Brushes.Transparent
    };
    public EditorSettings? Result { get; private set; }

    public SettingsWindow(string? currentFile = null, string page = "general", EditorSettings? settings = null, Action<EditorSettings>? onApply = null)
    {
        initial = settings ?? SettingsStore.Current;
        this.currentFile = currentFile;
        this.onApply = onApply;
        recentFiles = [.. Baseline.RecentSaveFiles];
        custom = Appearance.Palette(Baseline with { Theme = "custom" });

        Ui.Setup(this, "Settings", 1040, 740);
        MinWidth = 780;
        MinHeight = 540;
        Tr.Bind(this, TitleProperty, "Settings");
        ActionGlyph.SetShow(this, false);

        var root = new DockPanel();
        root.SetResourceReference(LayoutTransformProperty, "UiTransform");
        Content = root;

        var footerFrame = new Border { BorderThickness = new(0, 1, 0, 0), Padding = new(20, 12, 20, 12) };
        footerFrame.SetResourceReference(BackgroundProperty, "panel");
        footerFrame.SetResourceReference(BorderBrushProperty, "border");
        DockPanel.SetDock(footerFrame, Dock.Bottom);
        var footer = new DockPanel();
        footerFrame.Child = footer;
        root.Children.Add(footerFrame);

        var leftFooter = new StackPanel { Orientation = Orientation.Horizontal };
        leftFooter.Children.Add(Ui.Button("About", (_, _) => new AboutWindow { Owner = this }.ShowDialog()));
        leftFooter.Children.Add(Ui.Button("settings.reset_defaults", (_, _) => ResetDefaults()));
        DockPanel.SetDock(leftFooter, Dock.Left);
        footer.Children.Add(leftFooter);

        var rightFooter = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        applyFeedback.SetResourceReference(StyleProperty, "SecondaryText");
        rightFooter.Children.Add(applyFeedback);
        var cancel = Ui.Button("Cancel", (_, _) => DialogResult = Result is not null);
        cancel.IsCancel = true;
        rightFooter.Children.Add(cancel);
        var applyActions = new StackPanel { Orientation = Orientation.Horizontal };
        rightFooter.Children.Add(applyActions);
        applyButton = Ui.Button("settings.apply", (_, _) => TryApply(close: false));
        applyActions.Children.Add(applyButton);
        var ok = Ui.Button("OK", (_, _) => TryApply(close: true), "AccentButton");
        ok.Margin = default;
        applyActions.Children.Add(ok);
        footer.Children.Add(rightFooter);

        var navRail = new Border { Width = 220, BorderThickness = new(0, 0, 1, 0), Padding = new(12, 16, 12, 16) };
        navRail.SetResourceReference(BackgroundProperty, "panel");
        navRail.SetResourceReference(BorderBrushProperty, "border");
        DockPanel.SetDock(navRail, Dock.Left);
        Navigation.ItemContainerStyle = (Style)FindResource("NavigationItem");
        ScrollViewer.SetHorizontalScrollBarVisibility(Navigation, ScrollBarVisibility.Disabled);
        AddNavItem("settings", "ui.general");
        AddNavItem("shield", "settings.nav_limits");
        AddNavItem("backup", "settings.nav_backups");
        AddNavItem("palette", "settings.nav_appearance");
        AddNavItem("database", "settings.nav_data");
        Navigation.SelectionChanged += (_, _) =>
        {
            for (int i = 0; i < pages.Children.Count; i++)
                Ui.Show(i == Navigation.SelectedIndex, pages.Children[i]);
        };
        navRail.Child = Navigation;
        root.Children.Add(navRail);
        root.Children.Add(pages);

        AddGeneralPage();
        AddLimitsPage();
        AddBackupsPage();
        AddThemePage();
        var syncActions = AddDataPage();

        // Gates the groups so each button keeps its own draft or cache state when the owner finishes.
        Loaded += (_, _) =>
        {
            if (Owner?.DataContext is not MainViewModel model) return;
            var available = new Binding(nameof(MainViewModel.CanEditSelection)) { Source = model };
            applyActions.SetBinding(IsEnabledProperty, available);
            syncActions.SetBinding(IsEnabledProperty, available);
        };
        Closing += (_, e) => e.Cancel = synchronizing;
        Closed += (_, _) => { if (previewed) Appearance.Apply(Baseline); };

        PopulateDynamicChoices();
        LoadFrom(Baseline);
        Navigation.SelectedIndex = Math.Max(0, Array.IndexOf(PageKeys, page));
    }

    private sealed record Choice(string Key, string Label);

    partial void AddUpdateCard(StackPanel page);
    partial void LoadUpdateSettings(EditorSettings source);
    partial void ApplyUpdateSettings(ref EditorSettings target);
    partial void RefreshUpdateLabels();

    private void AddNavItem(string glyph, string labelKey)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var icon = new ActionGlyph { Kind = glyph, Width = 18, Height = 18, Margin = new(0, 0, 10, 0) };
        ActionGlyph.SetShow(icon, true);
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        Tr.Bind(text, TextBlock.TextProperty, labelKey);
        panel.Children.Add(icon);
        panel.Children.Add(text);
        var item = new ListBoxItem { Content = panel, MinHeight = 42 };
        Tr.Bind(item, AutomationProperties.NameProperty, labelKey);
        Navigation.Items.Add(item);
    }

    private StackPanel Page(string titleKey, string subtitleKey)
    {
        var panel = new StackPanel { Margin = new(28, 22, 28, 24), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch };
        var title = new TextBlock();
        title.SetResourceReference(StyleProperty, "PageTitle");
        Tr.Bind(title, TextBlock.TextProperty, titleKey);
        panel.Children.Add(title);
        var subtitle = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 18) };
        subtitle.SetResourceReference(StyleProperty, "SecondaryText");
        Tr.Bind(subtitle, TextBlock.TextProperty, subtitleKey);
        panel.Children.Add(subtitle);
        var scroll = Ui.Scroll(panel);
        scroll.Visibility = Visibility.Collapsed;
        pages.Children.Add(scroll);
        return panel;
    }

    private static StackPanel Card(Panel parent, string headerKey) => Card(parent, headerKey, out _);

    private static StackPanel Card(Panel parent, string headerKey, out Border frame)
    {
        var body = new StackPanel();
        Grid.SetIsSharedSizeScope(body, true);
        var header = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 14) };
        Tr.Bind(header, TextBlock.TextProperty, headerKey);
        body.Children.Add(header);
        frame = new Border { BorderThickness = new(1), CornerRadius = new(8), Padding = new(20, 16, 20, 16), Margin = new(0, 0, 0, 16), Child = body };
        frame.SetResourceReference(BackgroundProperty, "panel");
        frame.SetResourceReference(BorderBrushProperty, "border");
        parent.Children.Add(frame);
        return body;
    }

    private static void BindCheck(CheckBox box, string key) => Tr.Bind(box, ContentControl.ContentProperty, key);

    private static void Switch(Panel parent, CheckBox box, string key, double bottomMargin)
    {
        box.SetResourceReference(StyleProperty, "ToggleSwitch");
        BindCheck(box, key);
        Tr.Bind(box, AutomationProperties.NameProperty, key);
        parent.Children.Add(box);
        Hint(parent, key + "_hint", indent: false, bottomMargin);
        ((FrameworkElement)parent.Children[^1]).Margin = new(0, 2, 54, bottomMargin);
    }

    private static void Hint(Panel parent, string key, bool indent, double bottomMargin = 12)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(indent ? 26 : 0, 4, 0, bottomMargin) };
        text.SetResourceReference(StyleProperty, "SecondaryText");
        Tr.Bind(text, TextBlock.TextProperty, key);
        parent.Children.Add(text);
    }

    private static StackPanel WrapLeft(UIElement child) => new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Children = { child } };

    private static void Row(Panel parent, string? label, UIElement control)
    {
        var grid = new Grid { Margin = new(0, 0, 0, 12) };
        grid.ColumnDefinitions.Add(new() { Width = label is null ? new(0) : GridLength.Auto, SharedSizeGroup = label is null ? null : "Labels" });
        grid.ColumnDefinitions.Add(new());
        if (label is not null)
        {
            var text = Ui.Text(label);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.MaxWidth = 190;
            text.Margin = new(0, 0, 16, 0);
            grid.Children.Add(text);
            Tr.Bind(control, AutomationProperties.NameProperty, label);
        }
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        parent.Children.Add(grid);
    }

    private static void PathRow(Panel parent, string label, TextBox field, Action onChanged)
    {
        var row = new DockPanel();
        var browse = Ui.Button("Browse...", (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = Tr.Text("Browse...") };
            if (dialog.ShowDialog() == true) { field.Text = dialog.FolderName; onChanged(); }
        });
        browse.Margin = new(8, 0, 0, 0);
        field.TextChanged += (_, _) => onChanged();
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        row.Children.Add(field);
        Row(parent, label, row);
    }

    private void PopulateDynamicChoices()
    {
        void Fill(ComboBox box, (string Key, string Label)[] items)
        {
            string? selected = (box.SelectedItem as Choice)?.Key;
            box.Items.Clear();
            foreach (var (key, label) in items) box.Items.Add(new Choice(key, label));
            if (selected is not null) SelectChoice(box, selected);
        }

        Fill(startup, [
            (nameof(StartupAction.Empty), Tr.Text("settings.startup_empty")),
            (nameof(StartupAction.OpenSlots), Tr.Text("settings.startup_slots")),
            (nameof(StartupAction.OpenLastSave), Tr.Text("settings.startup_last"))
        ]);
        Fill(backupMode, [
            (nameof(BackupMode.Ask), Tr.Text("settings.backup_ask")),
            (nameof(BackupMode.Always), Tr.Text("settings.backup_always")),
            (nameof(BackupMode.Never), Tr.Text("settings.backup_never"))
        ]);
        Fill(retention, RetentionPresets.Select(n => (n.ToString(), n == 0 ? Tr.Text("settings.retention_unlimited") : Tr.Format("settings.retention_count", ("count", n)))).ToArray());
    }

    private void LoadFrom(EditorSettings source)
    {
        updating = true;
        try
        {
            SelectChoice(language, source.Language);
            SelectChoice(startup, source.Startup.ToString());
            unlockLimits.IsChecked = source.UnlockLimits;
            unlockHousing.IsChecked = source.UnlockHousingLimits;
            unlockQuestRecovery.IsChecked = source.UnlockQuestRecovery;
            unlockWorkerLimit.IsChecked = source.UnlockWorkerLimit;
            unlockUniqueCompanions.IsChecked = source.UnlockUniqueCompanions;
            unlockResidentLimits.IsChecked = source.UnlockResidentLimits;
            unlockBagLimits.IsChecked = source.UnlockBagLimits;
            autoSave.IsChecked = source.SaveRoot.Length == 0;
            saveRoot.Text = manualSave = source.SaveRoot;
            extraRoot.Text = source.AdditionalSaveRoot;
            SelectChoice(backupMode, source.BackupBeforeSave.ToString());
            EnsureRetention(source.BackupRetention);
            mirrorBackups.IsChecked = source.MirrorLocalBackups;
            recentFiles = [.. source.RecentSaveFiles];
            SelectTheme(source.Theme);
            custom = Appearance.Palette(source with { Theme = "custom" });
            Scales(font, source.FontScale);
            Scales(scale, source.UiScale / 100d);
            compact.IsChecked = source.CompactMode;
            showIcons.IsChecked = source.ShowIcons;
            autoGame.IsChecked = source.AutoGameFolder;
            gameRoot.Text = manualGame = source.GameInstallPath;
            autoSync.IsChecked = source.AutoSyncGameData;
            resetLayoutRequested = false;
            LoadUpdateSettings(source);
            UpdatePaths(source);
            UpdateLimitSwitches();
            UpdateRecentSummary();
            UpdateDataStatus();
            UpdatePreview();
        }
        finally { updating = false; }
        applyButton.IsEnabled = false;
        applyFeedback.Text = "";
    }

    private static void SelectChoice(ComboBox combo, string key)
    {
        combo.SelectedItem = combo.Items.Cast<Choice>().FirstOrDefault(c => c.Key == key) ?? (combo.Items.Count > 0 ? combo.Items[0] : null);
    }

    private void MarkDirty()
    {
        if (updating) return;
        applyButton.IsEnabled = true;
        applyFeedback.Text = "";
    }

    private void UpdatePaths(EditorSettings? source = null)
    {
        source ??= Baseline;
        bool prev = updating;
        updating = true;
        try
        {
            ((UIElement)saveRoot.Parent).IsEnabled = autoSave.IsChecked != true;
            if (autoSave.IsChecked == true)
                saveRoot.Text = string.Join("; ", SaveLocations.Roots(source with { SaveRoot = "" }).Select(r => r.Path).Distinct());

            ((UIElement)gameRoot.Parent).IsEnabled = autoGame.IsChecked != true;
            if (autoGame.IsChecked == true)
                gameRoot.Text = SaveLocations.GameFolder(source with { AutoGameFolder = true });
        }
        finally { updating = prev; }
    }

    private void OpenFolder(string path) => Ui.OpenFolder(this, path, Tr.Text("Settings"), create: true);

    private void ResetDefaults()
    {
        if (ThemedMessageBox.Show(this, Tr.Text("settings.reset_confirm"), Tr.Text("settings.reset_defaults"),
            MessageBoxButton.YesNo, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var defaults = new EditorSettings { Language = Baseline.Language, RecentSaveFiles = recentFiles };
        LoadFrom(defaults);
        resetLayoutRequested = true;
        PreviewAppearance();
        MarkDirty();
    }

    private EditorSettings? BuildSettings()
    {
        string root = autoSave.IsChecked == true ? "" : saveRoot.Text.Trim();
        string extra = extraRoot.Text.Trim();
        string game = autoGame.IsChecked == true ? "" : gameRoot.Text.Trim();
        foreach (string path in new[] { root, extra })
            if (path.Length > 0 && !Directory.Exists(path)) { ThemedMessageBox.Show(this, Tr.Format("ui.invalid_folder", ("path", path)), Tr.Text("Settings")); return null; }
        if (game.Length > 0 && !SaveLocations.ValidGame(game)) { ThemedMessageBox.Show(this, Tr.Text("ui.invalid_game"), Tr.Text("Settings")); return null; }

        var next = AppearanceDraft() with
        {
            Language = ((Choice)language.SelectedItem).Key,
            Startup = Enum.Parse<StartupAction>(((Choice)startup.SelectedItem).Key),
            UnlockLimits = unlockLimits.IsChecked == true,
            UnlockHousingLimits = unlockHousing.IsChecked == true,
            UnlockQuestRecovery = unlockQuestRecovery.IsChecked == true,
            UnlockWorkerLimit = unlockWorkerLimit.IsChecked == true,
            UnlockUniqueCompanions = unlockUniqueCompanions.IsChecked == true,
            UnlockResidentLimits = unlockResidentLimits.IsChecked == true,
            UnlockBagLimits = unlockBagLimits.IsChecked == true,
            SaveRoot = root,
            AdditionalSaveRoot = extra,
            BackupBeforeSave = Enum.Parse<BackupMode>(((Choice)backupMode.SelectedItem).Key),
            BackupRetention = int.Parse(((Choice)retention.SelectedItem).Key, CultureInfo.InvariantCulture),
            MirrorLocalBackups = mirrorBackups.IsChecked == true,
            RecentSaveFiles = [.. recentFiles],
            AutoGameFolder = autoGame.IsChecked == true,
            GameInstallPath = game,
            AutoSyncGameData = autoSync.IsChecked == true,
            WindowWidth = resetLayoutRequested ? 0 : Baseline.WindowWidth,
            WindowHeight = resetLayoutRequested ? 0 : Baseline.WindowHeight,
            WindowMaximized = !resetLayoutRequested && Baseline.WindowMaximized,
            NavigationCollapsed = resetLayoutRequested ? null : Baseline.NavigationCollapsed
        };
        ApplyUpdateSettings(ref next);
        return next;
    }

    private void TryApply(bool close)
    {
        if (synchronizing || Owner?.DataContext is MainViewModel { Busy: true }) return;
        if (System.Windows.Input.Keyboard.FocusedElement is TextBox focused)
            foreach (var (key, edit) in edits)
                if (edit == focused) { EditColor(key); break; }
        if (close && !applyButton.IsEnabled)
        {
            DialogResult = Result is not null;
            return;
        }
        if (BuildSettings() is not { } next) return;
        try
        {
            onApply?.Invoke(next);
        }
        catch (Exception error) when (error.IsFileError())
        {
            ThemedMessageBox.Show(this, ErrorCodes.Describe(error), Tr.Text("Settings"));
            return;
        }
        if (resetLayoutRequested && Owner is MainWindow main) main.ResetWindowLayout();
        Result = next;
        previewed = false;
        resetLayoutRequested = false;
        if (close)
        {
            DialogResult = true;
            return;
        }
        RefreshAfterApply(next);
    }

    private void RefreshAfterApply(EditorSettings next)
    {
        updating = true;
        try
        {
            PopulateDynamicChoices();
            SelectChoice(startup, next.Startup.ToString());
            SelectChoice(backupMode, next.BackupBeforeSave.ToString());
            EnsureRetention(next.BackupRetention);
            SelectTheme(next.Theme);
            RefreshUpdateLabels();
            UpdateLimitSwitches();
            UpdateRecentSummary();
            UpdateDataStatus();
            UpdatePreview();
        }
        finally { updating = false; }
        applyButton.IsEnabled = false;
        applyFeedback.Text = Tr.Text("settings.applied");
    }
}
