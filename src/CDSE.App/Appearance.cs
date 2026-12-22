using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace CDSE.App;

public enum BackupMode { Ask, Always, Never }
public enum StartupAction { Empty, OpenSlots, OpenLastSave }

public sealed record EditorSettings
{
    public string Language { get; init; } = "en";
    public string Theme { get; init; } = "dark";
    public double FontScale { get; init; } = 1;
    public int UiScale { get; init; } = 100;
    public bool CompactMode { get; init; }
    public bool ShowIcons { get; init; } = true;
    public string SaveRoot { get; init; } = "";
    public string AdditionalSaveRoot { get; init; } = "";
    public string GameInstallPath { get; init; } = "";
    public bool AutoGameFolder { get; init; } = true;
    public Dictionary<string, string> CustomThemeColors { get; init; } = [];
    public string[] RecentSaveFiles { get; init; } = [];
    // Limit Unlock: the master switch, then one switch per feature it unlocks. Turning the master off keeps the features' own choices.
    public bool UnlockLimits { get; init; }
    public bool UnlockHousingLimits { get; init; }
    public bool UnlockQuestRecovery { get; init; }
    public bool UnlockWorkerLimit { get; init; }
    public bool UnlockUniqueCompanions { get; init; }
    public bool UnlockResidentLimits { get; init; }
    public bool UnlockBagLimits { get; init; }
    [JsonIgnore] public bool HousingLimitsUnlocked => UnlockLimits && UnlockHousingLimits;
    [JsonIgnore] public bool QuestRecoveryUnlocked => UnlockLimits && UnlockQuestRecovery;
    [JsonIgnore] public bool WorkerLimitUnlocked => UnlockLimits && UnlockWorkerLimit;
    [JsonIgnore] public bool UniqueCompanionsUnlocked => UnlockLimits && UnlockUniqueCompanions;
    [JsonIgnore] public bool ResidentLimitsUnlocked => UnlockLimits && UnlockResidentLimits;
    [JsonIgnore] public bool BagLimitsUnlocked => UnlockLimits && UnlockBagLimits;
    [JsonIgnore] public bool AnyLimitUnlocked => HousingLimitsUnlocked || QuestRecoveryUnlocked || WorkerLimitUnlocked || UniqueCompanionsUnlocked || ResidentLimitsUnlocked || BagLimitsUnlocked;
    public BackupMode BackupBeforeSave { get; init; } = BackupMode.Ask;
    public int BackupRetention { get; init; } = 10;
    public bool MirrorLocalBackups { get; init; } = true;
    public StartupAction Startup { get; init; } = StartupAction.Empty;
    public bool AutoCheckUpdates { get; init; } = true;
    public bool AutoSyncGameData { get; init; } = true;
    public double WindowWidth { get; init; }
    public double WindowHeight { get; init; }
    public bool WindowMaximized { get; init; }
    public bool? NavigationCollapsed { get; init; }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
    };
    public static string FilePath { get; set; } = Path.Combine(AppContext.BaseDirectory, "editor_config.json");
    public static EditorSettings Current { get; private set; } = Read(FilePath);
    public static EditorSettings Read(string path)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            var value = JsonSerializer.Deserialize<EditorSettings>(bytes, json) ?? new();
            // Settings from before Limit Unlock had only the housing switch, which then unlocked on its own.
            using var document = JsonDocument.Parse(bytes);
            bool legacy = value.UnlockHousingLimits && document.RootElement.ValueKind == JsonValueKind.Object && !document.RootElement.TryGetProperty("unlock_limits", out _);
            return value with
            {
                UnlockLimits = value.UnlockLimits || legacy,
                Language = value.Language ?? "en",
                Theme = Appearance.NormalizeTheme(value.Theme),
                SaveRoot = value.SaveRoot ?? "", AdditionalSaveRoot = value.AdditionalSaveRoot ?? "", GameInstallPath = value.GameInstallPath ?? "",
                CustomThemeColors = value.CustomThemeColors ?? [],
                RecentSaveFiles = (value.RecentSaveFiles ?? []).Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p)).ToArray(),
                FontScale = Math.Clamp(value.FontScale, .75, 2),
                UiScale = Math.Clamp(value.UiScale, 75, 200),
                BackupRetention = Math.Max(0, value.BackupRetention),
                WindowWidth = double.IsFinite(value.WindowWidth) ? Math.Max(0, value.WindowWidth) : 0,
                WindowHeight = double.IsFinite(value.WindowHeight) ? Math.Max(0, value.WindowHeight) : 0
            };
        }
        catch (Exception e) when (e.IsFileError() || e is JsonException) { return new(); }
    }
    public static void Save(EditorSettings settings)
    {
        string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(settings, json)); File.Move(temp, FilePath, true); Current = settings; }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception error) when (error.IsFileError()) { }
        }
    }
    public static void Remember(string path) => Save(Current with { RecentSaveFiles = Current.RecentSaveFiles.Prepend(Path.GetFullPath(path)).Distinct(StringComparer.OrdinalIgnoreCase).Take(30).ToArray() });
}

public sealed record ThemeDefinition(string Name, string Description, Dictionary<string, string> Colors);
public static class Appearance
{
    public static readonly DependencyProperty RowNumbersProperty = DependencyProperty.RegisterAttached("RowNumbers", typeof(bool), typeof(Appearance),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is not DataGrid grid || !(bool)e.NewValue) return;
            grid.LoadingRow += (_, row) => row.Row.Header = row.Row.GetIndex() + 1;
            grid.Loaded += (_, _) => FitColumns(grid);
            grid.Unloaded += (_, _) => UnwatchAll(grid);
            grid.Columns.CollectionChanged += (_, change) =>
            {
                if (change.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset) { UnwatchDropped(grid); return; }
                foreach (var column in change.OldItems?.Cast<DataGridColumn>() ?? []) Unwatch(grid, column);
            };
        }));
    // Column widths are tuned for Korean: keep every header readable in the current language, and mark clipped cell text.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridColumn, object> designMinimum = new();
    // A header that changes (the language) is fitted again. The descriptor keeps what it watches until told to stop, so a table
    // is watched only while on screen, and a column it drops is let go at once; otherwise every closed window would stay in memory.
    private static readonly System.ComponentModel.DependencyPropertyDescriptor headerProperty =
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(DataGridColumn.HeaderProperty, typeof(DataGridColumn));
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridColumn, EventHandler> headerWatch = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGrid, HashSet<DataGridColumn>> watchedColumns = new();
    private static void Watch(DataGrid grid, DataGridColumn column)
    {
        if (headerWatch.TryGetValue(column, out _)) return;
        EventHandler refit = (_, _) => FitHeader(grid, column);
        headerWatch.Add(column, refit);
        watchedColumns.GetOrCreateValue(grid).Add(column);
        headerProperty.AddValueChanged(column, refit);
    }
    private static void Unwatch(DataGrid grid, DataGridColumn column)
    {
        if (!headerWatch.TryGetValue(column, out var refit)) return;
        headerProperty.RemoveValueChanged(column, refit);
        headerWatch.Remove(column);
        if (watchedColumns.TryGetValue(grid, out var set)) set.Remove(column);
    }
    private static void UnwatchDropped(DataGrid grid)
    {
        if (watchedColumns.TryGetValue(grid, out var set))
            foreach (var column in set.Where(c => !grid.Columns.Contains(c)).ToArray()) Unwatch(grid, column);
    }
    private static void UnwatchAll(DataGrid grid)
    {
        if (watchedColumns.TryGetValue(grid, out var set))
            foreach (var column in set.ToArray()) Unwatch(grid, column);
        foreach (var column in grid.Columns) Unwatch(grid, column);
    }
    private static void FitColumns(DataGrid grid)
    {
        foreach (var column in grid.Columns)
        {
            Watch(grid, column);
            if (!designMinimum.TryGetValue(column, out _))
            {
                // A fixed width is the narrowest its values read in; past that the grid scrolls instead of squeezing it.
                designMinimum.Add(column, column.Width.IsAbsolute ? Math.Max(column.MinWidth, column.Width.Value) : column.MinWidth);
                if (column is DataGridTextColumn text)
                {
                    var style = new Style(typeof(TextBlock), text.ElementStyle);
                    style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
                    if (!Setters(text.ElementStyle).Any(s => s.Property == FrameworkElement.ToolTipProperty))
                        style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { RelativeSource = System.Windows.Data.RelativeSource.Self }));
                    text.ElementStyle = style;
                }
            }
            FitHeader(grid, column);
        }
    }
    private static IEnumerable<Setter> Setters(Style? style) => style is null ? [] : style.Setters.OfType<Setter>().Concat(Setters(style.BasedOn));
    private static void FitHeader(DataGrid grid, DataGridColumn column)
    {
        double minimum = (double)designMinimum.GetValue(column, _ => 0d);
        if (column.Header is string { Length: > 0 } header)
            minimum = Math.Max(minimum, Math.Ceiling(new FormattedText(header, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(grid.FontFamily, grid.FontStyle, FontWeights.Normal, grid.FontStretch), grid.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(grid).PixelsPerDip).WidthIncludingTrailingWhitespace) + 33); // header padding 8+8, border, grip and the 13px sort arrow
        column.MinWidth = minimum;
        // Raising only MinWidth leaves an already measured fixed header at its old width.
        if (column.Width.IsAbsolute && column.Width.Value < minimum) column.Width = minimum;
    }
    public static bool GetRowNumbers(DependencyObject target) => (bool)target.GetValue(RowNumbersProperty);
    public static void SetRowNumbers(DependencyObject target, bool value) => target.SetValue(RowNumbersProperty, value);
    private static readonly JsonSerializerOptions PaletteJson = new() { PropertyNameCaseInsensitive = true };
    /// <summary>Every palette in ui_themes.json, in file order: the two CDSE themes, then the presets a custom theme can start from.</summary>
    public static readonly Dictionary<string, ThemeDefinition> Presets = JsonSerializer.Deserialize<Dictionary<string, ThemeDefinition>>(
        File.ReadAllBytes(Path.Combine(CatalogFiles.Resources, "data/ui_themes.json")), PaletteJson)!;
    /// <summary>The theme modes with a palette of their own; a custom theme starts from one of <see cref="Presets"/>.</summary>
    public static readonly Dictionary<string, ThemeDefinition> Themes = new() { ["dark"] = Presets["dark"], ["light"] = Presets["light"] };
    /// <summary>The settings last shown, which a Settings preview may differ from <see cref="SettingsStore.Current"/>.</summary>
    public static EditorSettings Applied { get; private set; } = SettingsStore.Current;
    // DataGridColumn has no inherited DataContext. A shared binding follows previews and cancellation even on hidden tabs.
    private sealed class IconColumns : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        public Visibility Visibility => Applied.ShowIcons ? Visibility.Visible : Visibility.Collapsed;
        public void Refresh() => OnPropertyChanged(nameof(Visibility));
    }

    private static readonly IconColumns icons = new();
    internal static void BindIconColumn(DataGridColumn column) =>
        System.Windows.Data.BindingOperations.SetBinding(column, DataGridColumn.VisibilityProperty,
            new System.Windows.Data.Binding(nameof(IconColumns.Visibility)) { Source = icons, Mode = System.Windows.Data.BindingMode.OneWay });

    public static event Action? Changed;
    private static bool watchingSystemTheme;
    public static string NormalizeTheme(string? theme) => theme is "dark" or "light" or "system" or "custom" ? theme : "dark";
    public static bool SystemIsLight()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is int value && value != 0;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { return false; }
    }
    public static string ResolveTheme(string? theme, bool? systemIsLight = null) => NormalizeTheme(theme) switch
    {
        "system" => (systemIsLight ?? SystemIsLight()) ? "light" : "dark",
        var known => known
    };
    public static void WatchSystemTheme()
    {
        if (watchingSystemTheme) return;
        watchingSystemTheme = true;
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        Application.Current.Exit += (_, _) =>
        {
            SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
            watchingSystemTheme = false;
        };
    }
    private static void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;
        if (Application.Current?.Dispatcher is { HasShutdownStarted: false } dispatcher)
            dispatcher.BeginInvoke(() => { if (Applied.Theme == "system") Apply(Applied); });
    }
    public static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
    public static string Contrast(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        return (c.R * 299 + c.G * 587 + c.B * 114) / 1000 >= 150 ? "#111111" : "#FFFFFF";
    }
    public static Dictionary<string, string> Palette(EditorSettings settings, bool? systemIsLight = null)
    {
        string resolved = ResolveTheme(settings.Theme, systemIsLight);
        var colors = new Dictionary<string, string>(Themes.GetValueOrDefault(resolved, Themes["dark"]).Colors);
        if (resolved == "custom")
        {
            var custom = settings.CustomThemeColors;
            // A custom accent without brand colors of its own carries the brand marks too, so they never clash with it.
            bool ownBrand = custom.TryGetValue("brand", out var brand) && ValidColor(brand);
            if (!ownBrand && custom.TryGetValue("accent", out var accent) && ValidColor(accent) && !accent.Equals(colors["accent"], StringComparison.OrdinalIgnoreCase))
                foreach (string key in new[] { "brand", "brand_end", "brand_text" }) colors.Remove(key);
            foreach (var (key, value) in custom)
                if ((colors.ContainsKey(key) || key is "brand" or "brand_end" or "brand_text" or "hover") && ValidColor(value)) colors[key] = value;
        }
        Complete(colors);
        return colors;
    }
    /// <summary>A preset's whole palette, as the custom colors editor starts from it.</summary>
    public static Dictionary<string, string> PresetPalette(string key)
    {
        var colors = new Dictionary<string, string>(Presets.GetValueOrDefault(key, Presets["dark"]).Colors);
        Complete(colors);
        return colors;
    }
    // Only the CDSE themes name brand colors and a hover surface; the others take them from their accent and selection.
    private static void Complete(Dictionary<string, string> colors)
    {
        if (colors.TryAdd("brand", colors["accent"])) { colors["brand_end"] = colors["accent"]; colors["brand_text"] = colors["accent_text"]; }
        colors.TryAdd("brand_end", colors["brand"]); colors.TryAdd("brand_text", colors["accent_text"]); colors.TryAdd("hover", colors["selected"]);
    }
    public static bool ValidColor(string text) => text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(Uri.IsHexDigit);
    public static void Apply(EditorSettings settings)
    {
        bool iconsChanged = Applied.ShowIcons != settings.ShowIcons;
        Applied = settings;
        var resources = Application.Current.Resources;
        var palette = Palette(settings);
        foreach (var (key, value) in palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)); brush.Freeze(); resources[key] = brush;
        }
        // The Save button's fill: the brand crimson deepening into its lighter end, as on the logo.
        var fill = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(palette["brand"]), (Color)ColorConverter.ConvertFromString(palette["brand_end"]), 0); fill.Freeze();
        resources["brand_fill"] = fill;
        foreach (var (key, color) in new[] { (SystemColors.WindowBrushKey, "panel"), (SystemColors.WindowTextBrushKey, "text"), (SystemColors.ControlBrushKey, "header"),
            (SystemColors.ControlLightBrushKey, "header"), (SystemColors.ControlLightLightBrushKey, "panel"), (SystemColors.ControlDarkBrushKey, "border"),
            (SystemColors.ControlTextBrushKey, "text"), (SystemColors.HighlightBrushKey, "selected"), (SystemColors.HighlightTextBrushKey, "selection_text"),
            (SystemColors.InactiveSelectionHighlightBrushKey, "selected"), (SystemColors.InactiveSelectionHighlightTextBrushKey, "selection_text") })
            resources[key] = resources[color];
        double font = Math.Clamp(settings.FontScale, .75, 2), scale = Math.Clamp(settings.UiScale, 75, 200) / 100d;
        resources["BodySize"] = 16d * font; resources["SmallSize"] = 14d * font;
        resources["TitleSize"] = 22d * font; resources["BrandSize"] = 30d * font;
        resources["TableRowHeight"] = (settings.CompactMode ? 32d : 40d) * font;
        // Tables whose pictures tell their rows apart (pets, mounts, fish).
        resources["PictureRowHeight"] = (settings.CompactMode ? 52d : 60d) * font; resources["PictureSize"] = (settings.CompactMode ? 44d : 52d) * font;
        resources["ButtonPadding"] = settings.CompactMode ? new Thickness(10, 3, 10, 3) : new Thickness(16, 6, 16, 6);
        resources["InputPadding"] = settings.CompactMode ? new Thickness(6, 3, 6, 3) : new Thickness(8, 5, 8, 5);
        var transform = new ScaleTransform(scale, scale); transform.Freeze(); resources["UiTransform"] = transform;
        Tr.SetLanguage(settings.Language);
        if (iconsChanged) icons.Refresh();
        Changed?.Invoke();
    }
}
