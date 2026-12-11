using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed partial class SettingsWindow : Window
{
    private static readonly string[] PageKeys = ["general", "limits", "backups", "theme", "data"];
    private static readonly double[] ScalePresets = [0.8, 0.9, 1.0, 1.1, 1.25, 1.5];
    private static readonly int[] RetentionPresets = [5, 10, 20, 50, 0];

    private EditorSettings baseline;
    private readonly string? currentFile;
    private readonly Action<EditorSettings>? onApply;
    private readonly ComboBox language = new(), startup = new(), backupMode = new(), retention = new();
    private readonly ComboBox theme = new(), font = new(), scale = new();
    private readonly CheckBox autoSave = new(), autoGame = new(), compact = new(), showIcons = new();
    private readonly CheckBox unlockHousing = new(), mirrorBackups = new(), autoSync = new();
    private readonly TextBox saveRoot = new(), extraRoot = new(), gameRoot = new();
    private readonly Dictionary<string, TextBox> edits = [];
    private readonly Dictionary<string, Border> swatches = [];
    private Dictionary<string, string> custom;
    private readonly Border preview = new() { Padding = new(12), BorderThickness = new(1), CornerRadius = new(8) };
    private readonly Grid pages = new();
    private readonly NoticeBox housingWarning = new() { Margin = new(26, 8, 0, 0) };
    private readonly TextBlock systemThemeHint = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 10) };
    private readonly Button copyToCustomButton;
    private readonly Border customColorsCard;
    private readonly TextBlock recentSummary = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button cleanRecentButton, clearRecentButton;
    private readonly TextBlock syncStateText = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock dlcStateText = new() { FontWeight = FontWeights.SemiBold };
    private readonly Button clearCacheButton;
    private readonly TextBlock syncStatus = Ui.Text("");
    private readonly Button applyButton;
    private readonly TextBlock applyFeedback = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
    private string[] recentFiles;
    private bool resetLayoutRequested;
    private bool updating, synchronizing;

    public ListBox Navigation { get; } = new()
    {
        BorderThickness = new(0),
        Background = Brushes.Transparent
    };
    public EditorSettings? Result { get; private set; }

    public SettingsWindow(string? currentFile = null, string page = "general", EditorSettings? settings = null, Action<EditorSettings>? onApply = null)
    {
        baseline = settings ?? SettingsStore.Current;
        this.currentFile = currentFile;
        this.onApply = onApply;
        recentFiles = [.. baseline.RecentSaveFiles];
        custom = Appearance.Palette(baseline with { Theme = "custom" });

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
        applyButton = Ui.Button("settings.apply", (_, _) => TryApply(close: false));
        rightFooter.Children.Add(applyButton);
        var ok = Ui.Button("OK", (_, _) => TryApply(close: true), "AccentButton");
        ok.Margin = default;
        rightFooter.Children.Add(ok);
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
                pages.Children[i].Visibility = i == Navigation.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        };
        navRail.Child = Navigation;
        root.Children.Add(navRail);
        root.Children.Add(pages);

        var generalPage = Page("ui.general", "settings.general_subtitle");
        var langCard = Card(generalPage, "settings.language_group");
        foreach (var (code, name) in Tr.Languages) language.Items.Add(new Choice(code, name));
        language.DisplayMemberPath = nameof(Choice.Label);
        language.SelectionChanged += (_, _) => MarkDirty();
        Row(langCard, "ui.language", language);

        var startupCard = Card(generalPage, "settings.startup_group");
        startup.DisplayMemberPath = nameof(Choice.Label);
        startup.SelectionChanged += (_, _) => MarkDirty();
        Row(startupCard, "settings.startup_action", startup);
        Hint(startupCard, "settings.startup_hint", indent: false);
        AddUpdateCard(generalPage);

        var limitsPage = Page("settings.nav_limits", "settings.limits_subtitle");
        var limitsInfo = new NoticeBox { Banner = true, Info = true, Margin = new(0, 0, 0, 16) };
        Tr.Bind(limitsInfo, NoticeBox.TextProperty, "settings.limits_info");
        limitsPage.Children.Add(limitsInfo);

        var housingCard = Card(limitsPage, "settings.housing_limits_group");
        BindCheck(unlockHousing, "settings.unlock_housing_limits");
        unlockHousing.Click += (_, _) => { UpdateHousingWarning(); MarkDirty(); };
        housingCard.Children.Add(unlockHousing);
        Hint(housingCard, "settings.unlock_housing_limits_hint", indent: true);
        housingCard.Children.Add(housingWarning);

        var protectedCard = Card(limitsPage, "settings.protected_group");
        Hint(protectedCard, "settings.protected_hint", indent: false, bottomMargin: 0);

        var backupsPage = Page("settings.nav_backups", "settings.backups_subtitle");
        var savesCard = Card(backupsPage, "settings.saves_group");
        BindCheck(autoSave, "ui.auto_save_folder");
        autoSave.Margin = new(0, 0, 0, 12);
        autoSave.Click += (_, _) => { UpdatePaths(); MarkDirty(); };
        savesCard.Children.Add(autoSave);
        PathRow(savesCard, "ui.save_folder", saveRoot, () => MarkDirty());
        var currentBtn = Ui.Button("ui.use_current_folder", (_, _) =>
        {
            autoSave.IsChecked = false;
            UpdatePaths();
            saveRoot.Text = Path.GetDirectoryName(this.currentFile) ?? "";
            MarkDirty();
        });
        currentBtn.IsEnabled = currentFile is not null;
        Row(savesCard, null, WrapLeft(currentBtn));
        PathRow(savesCard, "ui.additional_save_folder", extraRoot, () => MarkDirty());

        var policyCard = Card(backupsPage, "settings.backup_policy_group");
        backupMode.DisplayMemberPath = nameof(Choice.Label);
        backupMode.SelectionChanged += (_, _) => MarkDirty();
        Row(policyCard, "settings.backup_before_save", backupMode);
        retention.DisplayMemberPath = nameof(Choice.Label);
        retention.SelectionChanged += (_, _) => MarkDirty();
        Row(policyCard, "settings.backup_retention", retention);
        Hint(policyCard, "settings.backup_retention_hint", indent: false);
        BindCheck(mirrorBackups, "settings.mirror_local_backups");
        mirrorBackups.Margin = new(0, 4, 0, 0);
        mirrorBackups.Click += (_, _) => MarkDirty();
        policyCard.Children.Add(mirrorBackups);
        Hint(policyCard, "settings.mirror_local_backups_hint", indent: true);
        var openBackupsBtn = Ui.Button("settings.open_local_backups", (_, _) => OpenFolder(Path.Combine(AppContext.BaseDirectory, "backups")));
        policyCard.Children.Add(WrapLeft(openBackupsBtn));

        var recentCard = Card(backupsPage, "settings.recent_group");
        recentSummary.SetResourceReference(StyleProperty, "SecondaryText");
        recentSummary.Margin = new(0, 0, 0, 12);
        recentCard.Children.Add(recentSummary);
        var recentButtons = new StackPanel { Orientation = Orientation.Horizontal };
        cleanRecentButton = Ui.Button("settings.clean_missing_recent", (_, _) =>
        {
            recentFiles = recentFiles.Where(File.Exists).ToArray();
            UpdateRecentSummary();
            MarkDirty();
        });
        clearRecentButton = Ui.Button("settings.clear_recent", (_, _) =>
        {
            recentFiles = [];
            UpdateRecentSummary();
            MarkDirty();
        });
        recentButtons.Children.Add(cleanRecentButton);
        recentButtons.Children.Add(clearRecentButton);
        recentCard.Children.Add(recentButtons);

        var themePage = Page("settings.nav_appearance", "settings.appearance_subtitle");
        var themeCard = Card(themePage, "ui.theme");
        theme.DisplayMemberPath = nameof(Choice.Label);
        theme.SelectionChanged += (_, _) => { UpdatePreview(); MarkDirty(); };
        Row(themeCard, "ui.theme", theme);
        systemThemeHint.SetResourceReference(StyleProperty, "SecondaryText");
        themeCard.Children.Add(systemThemeHint);
        preview.Margin = new(0, 4, 0, 12);
        themeCard.Children.Add(preview);
        copyToCustomButton = Ui.Button("theme.copy", (_, _) =>
        {
            custom = CurrentPalette();
            SelectChoice(theme, "custom");
            UpdatePreview();
            MarkDirty();
        });
        themeCard.Children.Add(WrapLeft(copyToCustomButton));

        var colorsBody = Card(themePage, "settings.colors_group", out customColorsCard);
        var seedRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 12) };
        seedRow.Children.Add(Ui.Button("theme.copy_dark", (_, _) => { custom = Appearance.Palette(baseline with { Theme = "dark" }); UpdatePreview(); MarkDirty(); }));
        seedRow.Children.Add(Ui.Button("theme.copy_light", (_, _) => { custom = Appearance.Palette(baseline with { Theme = "light" }); UpdatePreview(); MarkDirty(); }));
        colorsBody.Children.Add(seedRow);
        foreach (string key in new[] { "bg", "panel", "header", "accent", "text", "selected", "border" })
        {
            var swatch = new Border { Width = 28, Height = 28, CornerRadius = new(5), BorderThickness = new(1), Margin = new(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            swatch.SetResourceReference(BorderBrushProperty, "border");
            swatches[key] = swatch;
            var edit = new TextBox { MaxLength = 7 };
            edits.Add(key, edit);
            var row = new DockPanel();
            var pick = Ui.Button("theme.pick", (_, _) =>
            {
                var dialog = new ColorWindow(edit.Text) { Owner = this };
                if (dialog.ShowDialog() == true) { edit.Text = dialog.Color; EditColor(key); }
            });
            pick.Margin = new(8, 0, 0, 0);
            DockPanel.SetDock(swatch, Dock.Left);
            DockPanel.SetDock(pick, Dock.Right);
            row.Children.Add(swatch);
            row.Children.Add(pick);
            row.Children.Add(edit);
            edit.LostKeyboardFocus += (_, _) => EditColor(key);
            Row(colorsBody, "theme." + key, row);
        }
        Hint(colorsBody, "theme.draft_hint", indent: false, bottomMargin: 0);

        var displayCard = Card(themePage, "settings.display_group");
        font.SelectionChanged += (_, _) => MarkDirty();
        scale.SelectionChanged += (_, _) => MarkDirty();
        Row(displayCard, "Font Size", font);
        Row(displayCard, "UI Scale", scale);
        BindCheck(compact, "Compact Mode");
        compact.Margin = new(0, 4, 0, 0);
        compact.Click += (_, _) => MarkDirty();
        displayCard.Children.Add(compact);
        Hint(displayCard, "settings.compact_hint", indent: true);
        BindCheck(showIcons, "Show Local Icons");
        showIcons.Margin = new(0, 4, 0, 0);
        showIcons.Click += (_, _) => MarkDirty();
        displayCard.Children.Add(showIcons);
        Hint(displayCard, "settings.icons_hint", indent: true);
        var resetLayoutBtn = Ui.Button("settings.reset_layout", (_, _) =>
        {
            resetLayoutRequested = true;
            if (Owner is MainWindow main) main.ResetWindowLayout();
            MarkDirty();
        });
        displayCard.Children.Add(WrapLeft(resetLayoutBtn));

        var dataPage = Page("settings.nav_data", "settings.data_subtitle");
        var gameCard = Card(dataPage, "settings.game_group");
        BindCheck(autoGame, "ui.auto_game_folder");
        autoGame.Margin = new(0, 0, 0, 12);
        autoGame.Click += (_, _) => { UpdatePaths(); UpdateDataStatus(); MarkDirty(); };
        gameCard.Children.Add(autoGame);
        PathRow(gameCard, "ui.game_folder", gameRoot, () => { UpdateDataStatus(); MarkDirty(); });
        Hint(gameCard, "ui.game_hint", indent: false, bottomMargin: 0);

        var syncCard = Card(dataPage, "settings.sync_group");
        Row(syncCard, "settings.sync_state_label", syncStateText);
        Row(syncCard, "settings.dlc_state_label", dlcStateText);
        BindCheck(autoSync, "settings.auto_sync_game_data");
        autoSync.Margin = new(0, 4, 0, 0);
        autoSync.Click += (_, _) => MarkDirty();
        syncCard.Children.Add(autoSync);
        Hint(syncCard, "settings.auto_sync_hint", indent: true);
        var syncActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 4, 0, 8) };
        syncActions.Children.Add(Ui.Button("Sync Items Local", async (_, _) => await Synchronize(), "AccentButton"));
        clearCacheButton = Ui.Button("settings.clear_cache", (_, _) => ClearCache());
        syncActions.Children.Add(clearCacheButton);
        syncCard.Children.Add(syncActions);
        syncStatus.SetResourceReference(StyleProperty, "SecondaryText");
        syncCard.Children.Add(syncStatus);

        var diagCard = Card(dataPage, "settings.diagnostics_group");
        Hint(diagCard, "settings.diagnostics_hint", indent: false);
        diagCard.Children.Add(WrapLeft(Ui.Button("settings.open_app_folder", (_, _) => OpenFolder(AppContext.BaseDirectory))));

        Closing += (_, e) => e.Cancel = synchronizing;

        PopulateDynamicChoices();
        LoadFrom(baseline);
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
        Fill(theme, [
            ("dark", Tr.Text("theme.mode_dark")),
            ("light", Tr.Text("theme.mode_light")),
            ("system", Tr.Text("theme.mode_system")),
            ("custom", Tr.Text("theme.mode_custom"))
        ]);
    }

    private void LoadFrom(EditorSettings source)
    {
        updating = true;
        try
        {
            SelectChoice(language, source.Language);
            SelectChoice(startup, source.Startup.ToString());
            unlockHousing.IsChecked = source.UnlockHousingLimits;
            autoSave.IsChecked = source.SaveRoot.Length == 0;
            saveRoot.Text = source.SaveRoot;
            extraRoot.Text = source.AdditionalSaveRoot;
            SelectChoice(backupMode, source.BackupBeforeSave.ToString());
            EnsureRetention(source.BackupRetention);
            mirrorBackups.IsChecked = source.MirrorLocalBackups;
            recentFiles = [.. source.RecentSaveFiles];
            SelectChoice(theme, Appearance.NormalizeTheme(source.Theme));
            custom = Appearance.Palette(source with { Theme = "custom" });
            Scales(font, source.FontScale);
            Scales(scale, source.UiScale / 100d);
            compact.IsChecked = source.CompactMode;
            showIcons.IsChecked = source.ShowIcons;
            autoGame.IsChecked = source.AutoGameFolder;
            gameRoot.Text = source.GameInstallPath;
            autoSync.IsChecked = source.AutoSyncGameData;
            resetLayoutRequested = false;
            LoadUpdateSettings(source);
            UpdatePaths();
            UpdateHousingWarning();
            UpdateRecentSummary();
            UpdateDataStatus();
            UpdatePreview();
        }
        finally { updating = false; }
        applyButton.IsEnabled = false;
        applyFeedback.Text = "";
    }

    private void EnsureRetention(int value)
    {
        string key = Math.Max(0, value).ToString();
        if (!retention.Items.Cast<Choice>().Any(c => c.Key == key))
            retention.Items.Add(new Choice(key, Tr.Format("settings.retention_count", ("count", value))));
        SelectChoice(retention, key);
    }

    private static void SelectChoice(ComboBox combo, string key)
    {
        combo.SelectedItem = combo.Items.Cast<Choice>().FirstOrDefault(c => c.Key == key) ?? (combo.Items.Count > 0 ? combo.Items[0] : null);
    }

    private static void Scales(ComboBox combo, double value)
    {
        combo.Items.Clear();
        foreach (double n in ScalePresets.Append(value).Distinct().Order())
            combo.Items.Add(new ComboBoxItem { Content = $"{n:P0}", Tag = n });
        combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().First(i => Math.Abs((double)i.Tag - value) < 0.001);
    }

    private void MarkDirty()
    {
        if (updating) return;
        applyButton.IsEnabled = true;
        applyFeedback.Text = "";
    }

    private void UpdateHousingWarning()
    {
        housingWarning.Show(unlockHousing.IsChecked == true ? Tr.Text("settings.unlock_housing_warning") : "");
    }

    private void UpdatePaths()
    {
        bool prev = updating;
        updating = true;
        try
        {
            ((UIElement)saveRoot.Parent).IsEnabled = autoSave.IsChecked != true;
            if (autoSave.IsChecked == true)
                saveRoot.Text = string.Join("; ", SaveLocations.Roots(baseline with { SaveRoot = "" }).Select(r => r.Path).Distinct());
            else if (saveRoot.Text.Contains(';'))
                saveRoot.Text = baseline.SaveRoot;

            ((UIElement)gameRoot.Parent).IsEnabled = autoGame.IsChecked != true;
            if (autoGame.IsChecked == true)
                gameRoot.Text = SaveLocations.GameFolder(baseline with { AutoGameFolder = true });
            else if (string.Equals(gameRoot.Text, SaveLocations.GameFolder(baseline with { AutoGameFolder = true }), StringComparison.OrdinalIgnoreCase) && baseline.GameInstallPath.Length == 0)
                gameRoot.Text = "";
        }
        finally { updating = prev; }
    }

    private void UpdateRecentSummary()
    {
        int total = recentFiles.Length;
        int missing = recentFiles.Count(p => !File.Exists(p));
        recentSummary.Text = total == 0 ? Tr.Text("settings.recent_empty")
            : Tr.Format("settings.recent_summary", ("total", total), ("missing", missing));
        cleanRecentButton.IsEnabled = missing > 0;
        clearRecentButton.IsEnabled = total > 0;
    }

    private void UpdateDataStatus()
    {
        bool synced = CatalogFiles.Synced;
        syncStateText.Text = Tr.Text(synced ? "settings.sync_state_synced" : "settings.sync_state_bundled");
        syncStateText.SetResourceReference(TextBlock.ForegroundProperty, synced ? "success" : "text_dim");
        clearCacheButton.IsEnabled = synced;

        string folder = autoGame.IsChecked == true ? SaveLocations.GameFolder(baseline with { AutoGameFolder = true }) : gameRoot.Text.Trim();
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            dlcStateText.Text = Tr.Text("settings.dlc_unknown");
            dlcStateText.SetResourceReference(TextBlock.ForegroundProperty, "text_dim");
        }
        else if (Directory.Exists(Path.Combine(folder, "dlc", "dlc_01")))
        {
            dlcStateText.Text = Tr.Text("settings.dlc_detected");
            dlcStateText.SetResourceReference(TextBlock.ForegroundProperty, "success");
        }
        else
        {
            dlcStateText.Text = Tr.Text("settings.dlc_not_detected");
            dlcStateText.SetResourceReference(TextBlock.ForegroundProperty, "warning");
        }
    }

    private Dictionary<string, string> CurrentPalette()
    {
        string key = (theme.SelectedItem as Choice)?.Key ?? "dark";
        return Appearance.Palette(baseline with { Theme = key, CustomThemeColors = custom });
    }

    private void EditColor(string key)
    {
        if (updating) return;
        string value = edits[key].Text.Trim();
        var colors = CurrentPalette();
        if (!Appearance.ValidColor(value) || string.Equals(value, colors[key], StringComparison.OrdinalIgnoreCase)) { UpdatePreview(); return; }
        colors[key] = value;
        if (key == "bg") colors["input_bg"] = value;
        string? foreground = key switch { "panel" => "panel_text", "header" => "primary_text", "accent" => "accent_text", "selected" => "selection_text", _ => null };
        if (foreground is not null) colors[foreground] = Appearance.Contrast(value);
        custom = colors;
        SelectChoice(theme, "custom");
        UpdatePreview();
        MarkDirty();
    }

    private void UpdatePreview()
    {
        bool prev = updating;
        updating = true;
        try
        {
            string selectedKey = (theme.SelectedItem as Choice)?.Key ?? "dark";
            bool isCustom = selectedKey == "custom";
            customColorsCard.Visibility = isCustom ? Visibility.Visible : Visibility.Collapsed;
            copyToCustomButton.Visibility = isCustom ? Visibility.Collapsed : Visibility.Visible;
            if (selectedKey == "system")
            {
                string osMode = Tr.Text(Appearance.SystemIsLight() ? "theme.mode_light" : "theme.mode_dark");
                systemThemeHint.Text = Tr.Format("settings.system_theme_current", ("mode", osMode));
                systemThemeHint.Visibility = Visibility.Visible;
            }
            else systemThemeHint.Visibility = Visibility.Collapsed;

            var colors = CurrentPalette();
            SolidColorBrush Brush(string k) => new((Color)ColorConverter.ConvertFromString(colors[k]));
            foreach (var (k, edit) in edits)
            {
                edit.Text = colors[k];
                swatches[k].Background = Brush(k);
            }

            preview.Background = Brush("bg");
            preview.BorderBrush = Brush("border");

            var frame = new DockPanel();
            var header = new Border { Background = Brush("header"), Padding = new(10, 6, 10, 6), CornerRadius = new(4, 4, 0, 0), Margin = new(0, 0, 0, 8) };
            header.Child = new TextBlock { Text = "CDSE", Foreground = Brush("primary_text"), FontWeight = FontWeights.SemiBold, FontSize = 13 };
            DockPanel.SetDock(header, Dock.Top);
            frame.Children.Add(header);

            var sidebar = new Border { Background = Brush("panel"), BorderBrush = Brush("border"), BorderThickness = new(1), CornerRadius = new(5), Width = 120, Padding = new(6), Margin = new(0, 0, 10, 0) };
            var navStack = new StackPanel();
            var activeRow = new Grid();
            activeRow.Children.Add(new Border { Background = Brush("selected"), CornerRadius = new(4), Padding = new(10, 5, 6, 5), Child = new TextBlock { Text = Tr.Text("theme.selected"), Foreground = Brush("selection_text"), FontSize = 12, FontWeight = FontWeights.SemiBold } });
            activeRow.Children.Add(new Border { Background = Brush("brand"), Width = 3, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 4, 0, 4), CornerRadius = new(2) });
            navStack.Children.Add(activeRow);
            navStack.Children.Add(new TextBlock { Text = Tr.Text("theme.panel"), Foreground = Brush("text_dim"), FontSize = 12, Margin = new(10, 6, 6, 2) });
            sidebar.Child = navStack;
            DockPanel.SetDock(sidebar, Dock.Left);
            frame.Children.Add(sidebar);

            var card = new Border { Background = Brush("panel"), BorderBrush = Brush("border"), BorderThickness = new(1), CornerRadius = new(5), Padding = new(12, 10, 12, 10) };
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = Tr.Text("theme.preview"), Foreground = Brush("text"), TextWrapping = TextWrapping.Wrap, FontSize = 13 });
            var chips = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 10, 0, 0) };
            chips.Children.Add(new Border { Background = Brush("accent"), CornerRadius = new(4), Padding = new(10, 4, 10, 4), Margin = new(0, 0, 8, 0), Child = new TextBlock { Text = Tr.Text("theme.accent"), Foreground = Brush("accent_text"), FontSize = 12, FontWeight = FontWeights.SemiBold } });
            chips.Children.Add(new Border { Background = Brush("brand"), CornerRadius = new(4), Padding = new(10, 4, 10, 4), Child = new TextBlock { Text = Tr.Text("Save"), Foreground = Brush("brand_text"), FontSize = 12, FontWeight = FontWeights.SemiBold } });
            content.Children.Add(chips);
            card.Child = content;
            frame.Children.Add(card);
            preview.Child = frame;
        }
        finally { updating = prev; }
    }

    private async Task Synchronize()
    {
        string path = gameRoot.Text.Trim();
        if (!SaveLocations.ValidGame(path)) { ThemedMessageBox.Show(this, Tr.Text("ui.invalid_game"), Tr.Text("Settings")); return; }
        if (synchronizing) return;
        synchronizing = true;
        IsEnabled = false;
        var model = (Owner as MainWindow)?.DataContext as MainViewModel;
        if (model is not null) model.Busy = true;
        try
        {
            await MainViewModel.Sync(path, text => syncStatus.Text = text, model);
            UpdateDataStatus();
        }
        catch (Exception error)
        {
            syncStatus.Text = Tr.Text("sync.failed") + " " + ErrorCodes.Describe(error);
            ThemedMessageBox.Show(this, syncStatus.Text, Tr.Text("Sync Items Local"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (model is not null) model.Busy = false;
            IsEnabled = true;
            synchronizing = false;
        }
    }

    private void ClearCache()
    {
        if (!CatalogFiles.Synced) return;
        if (ThemedMessageBox.Show(this, Tr.Text("settings.clear_cache_confirm"), Tr.Text("settings.clear_cache"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            CatalogFiles.ClearCache();
            ((Owner as MainWindow)?.DataContext as MainViewModel)?.RefreshLanguage();
            syncStatus.Text = Tr.Text("settings.cache_cleared");
            UpdateDataStatus();
        }
        catch (Exception error) when (error.IsFileError())
        {
            ThemedMessageBox.Show(this, ErrorCodes.Describe(error), Tr.Text("settings.clear_cache"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenFolder(string path) => Ui.OpenFolder(this, path, Tr.Text("Settings"), create: true);

    private void ResetDefaults()
    {
        if (ThemedMessageBox.Show(this, Tr.Text("settings.reset_confirm"), Tr.Text("settings.reset_defaults"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var defaults = new EditorSettings { Language = baseline.Language, RecentSaveFiles = recentFiles };
        LoadFrom(defaults);
        resetLayoutRequested = true;
        MarkDirty();
    }

    private EditorSettings? BuildSettings()
    {
        foreach (var key in edits.Keys.ToArray()) EditColor(key);
        string root = autoSave.IsChecked == true ? "" : saveRoot.Text.Trim();
        string extra = extraRoot.Text.Trim();
        string game = autoGame.IsChecked == true ? "" : gameRoot.Text.Trim();
        foreach (string path in new[] { root, extra })
            if (path.Length > 0 && !Directory.Exists(path)) { ThemedMessageBox.Show(this, Tr.Format("ui.invalid_folder", ("path", path)), Tr.Text("Settings")); return null; }
        if (game.Length > 0 && !SaveLocations.ValidGame(game)) { ThemedMessageBox.Show(this, Tr.Text("ui.invalid_game"), Tr.Text("Settings")); return null; }

        var next = baseline with
        {
            Language = ((Choice)language.SelectedItem).Key,
            Startup = Enum.Parse<StartupAction>(((Choice)startup.SelectedItem).Key),
            UnlockHousingLimits = unlockHousing.IsChecked == true,
            SaveRoot = root,
            AdditionalSaveRoot = extra,
            BackupBeforeSave = Enum.Parse<BackupMode>(((Choice)backupMode.SelectedItem).Key),
            BackupRetention = int.Parse(((Choice)retention.SelectedItem).Key),
            MirrorLocalBackups = mirrorBackups.IsChecked == true,
            RecentSaveFiles = [.. recentFiles],
            Theme = ((Choice)theme.SelectedItem).Key,
            FontScale = (double)((ComboBoxItem)font.SelectedItem).Tag,
            UiScale = (int)Math.Round((double)((ComboBoxItem)scale.SelectedItem).Tag * 100),
            CompactMode = compact.IsChecked == true,
            ShowIcons = showIcons.IsChecked == true,
            CustomThemeColors = new(custom),
            AutoGameFolder = autoGame.IsChecked == true,
            GameInstallPath = game,
            AutoSyncGameData = autoSync.IsChecked == true,
            WindowWidth = resetLayoutRequested ? 0 : baseline.WindowWidth,
            WindowHeight = resetLayoutRequested ? 0 : baseline.WindowHeight,
            WindowMaximized = !resetLayoutRequested && baseline.WindowMaximized,
            NavigationCollapsed = resetLayoutRequested ? null : baseline.NavigationCollapsed
        };
        ApplyUpdateSettings(ref next);
        return next;
    }

    private void TryApply(bool close)
    {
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
        baseline = next;
        Result = next;
        resetLayoutRequested = false;
        if (close)
        {
            DialogResult = true;
            return;
        }
        // Refresh dynamic choice labels and preview so language/theme switches reflect inside Settings immediately.
        updating = true;
        try
        {
            PopulateDynamicChoices();
            SelectChoice(startup, next.Startup.ToString());
            SelectChoice(backupMode, next.BackupBeforeSave.ToString());
            EnsureRetention(next.BackupRetention);
            SelectChoice(theme, Appearance.NormalizeTheme(next.Theme));
            RefreshUpdateLabels();
            UpdateHousingWarning();
            UpdateRecentSummary();
            UpdateDataStatus();
            UpdatePreview();
        }
        finally { updating = false; }
        applyButton.IsEnabled = false;
        applyFeedback.Text = Tr.Text("settings.applied");
    }
}

internal sealed class ColorWindow : Window
{
    private readonly TextBox hex;
    public string Color => hex.Text;
    public ColorWindow(string value)
    {
        Ui.Setup(this, "theme.pick", 480, 380); var root = new StackPanel { Margin = new(20) }; Content = root;
        ActionGlyph.SetShow(this, false);
        hex = new TextBox { Text = value, MaxLength = 7, Margin = new(0, 8, 0, 12) }; root.Children.Add(Ui.Text("#RRGGBB")); root.Children.Add(hex);
        var swatch = new Border { Height = 35, Margin = new(0, 0, 0, 12), CornerRadius = new(6), BorderThickness = new(1) };
        swatch.SetResourceReference(BorderBrushProperty, "border");
        root.Children.Add(swatch);
        var sliders = new Slider[3]; bool updating = false;
        for (int i = 0; i < sliders.Length; i++)
        {
            var row = new DockPanel { Margin = new(0, 0, 0, 8) }; row.Children.Add(new TextBlock { Text = new[] { "R", "G", "B" }[i], Width = 30 });
            var slider = sliders[i] = new Slider { Minimum = 0, Maximum = 255, TickFrequency = 1, IsSnapToTickEnabled = true };
            row.Children.Add(slider); root.Children.Add(row);
            slider.ValueChanged += (_, _) => { if (!updating && sliders.All(s => s is not null)) hex.Text = $"#{(int)sliders[0].Value:X2}{(int)sliders[1].Value:X2}{(int)sliders[2].Value:X2}"; };
        }
        void Refresh()
        {
            if (!Appearance.ValidColor(hex.Text)) return;
            var color = (Color)ColorConverter.ConvertFromString(hex.Text);
            swatch.Background = new SolidColorBrush(color); updating = true;
            sliders[0].Value = color.R; sliders[1].Value = color.G; sliders[2].Value = color.B; updating = false;
        }
        hex.TextChanged += (_, _) => Refresh(); Refresh();
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; root.Children.Add(footer);
        footer.Children.Add(Ui.Button("OK", (_, _) => { if (Appearance.ValidColor(hex.Text)) DialogResult = true; }, "AccentButton"));
        var cancel = Ui.Button("Cancel", (_, _) => DialogResult = false); cancel.IsCancel = true; footer.Children.Add(cancel);
    }
}
