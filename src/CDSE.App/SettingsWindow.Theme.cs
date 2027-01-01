using System.Diagnostics.CodeAnalysis;
using System.Windows.Controls.Primitives;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows;

namespace CDSE.App;

public sealed partial class SettingsWindow
{
    [MemberNotNull(nameof(customColorsCard))]
    private void AddThemePage()
    {
        var themePage = Page("settings.nav_appearance", "settings.appearance_subtitle");
        var themeCard = Card(themePage, "ui.theme");
        var modes = new UniformGrid { Columns = ThemeModes.Length, Margin = new(0, 0, -8, 12) };
        foreach (string key in ThemeModes)
        {
            var mode = new RadioButton { GroupName = "ThemeMode", Tag = key };
            mode.SetResourceReference(StyleProperty, "ThemeModeButton");
            Tr.Bind(mode, ContentControl.ContentProperty, "theme.mode_" + key);
            mode.Checked += (_, _) =>
            {
                selectedTheme = key;
                if (updating) return;
                UpdatePreview();
                PreviewAppearance();
                MarkDirty();
            };
            themeButtons[key] = mode;
            modes.Children.Add(mode);
        }
        themeCard.Children.Add(modes);
        systemThemeHint.SetResourceReference(StyleProperty, "SecondaryText");
        themeCard.Children.Add(systemThemeHint);
        preview.Margin = new(0, 4, 0, 0);
        themeCard.Children.Add(preview);

        var colorsBody = Card(themePage, "settings.colors_group", out customColorsCard);
        preset.DisplayMemberPath = nameof(Choice.Label);
        foreach (var (key, definition) in Appearance.Presets) preset.Items.Add(new Choice(key, definition.Name));
        preset.SelectionChanged += (_, _) =>
        {
            if (updating || preset.SelectedItem is not Choice chosen) return;
            custom = Appearance.PresetPalette(chosen.Key);
            UpdatePreview();
            PreviewAppearance();
            MarkDirty();
        };
        Row(colorsBody, "settings.theme_preset", preset);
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
        font.SelectionChanged += (_, _) => { PreviewAppearance(); MarkDirty(); };
        scale.SelectionChanged += (_, _) => { PreviewAppearance(); MarkDirty(); };
        Row(displayCard, "Font Size", font);
        Row(displayCard, "UI Scale", scale);
        BindCheck(compact, "Compact Mode");
        compact.Margin = new(0, 4, 0, 0);
        compact.Click += (_, _) => { PreviewAppearance(); MarkDirty(); };
        displayCard.Children.Add(compact);
        Hint(displayCard, "settings.compact_hint", indent: true);
        BindCheck(showIcons, "Show Local Icons");
        showIcons.Margin = new(0, 4, 0, 0);
        showIcons.Click += (_, _) => { PreviewAppearance(); MarkDirty(); };
        displayCard.Children.Add(showIcons);
        Hint(displayCard, "settings.icons_hint", indent: true);
        var resetLayoutBtn = Ui.Button("settings.reset_layout", (_, _) =>
        {
            resetLayoutRequested = true;
            MarkDirty();
        });
        displayCard.Children.Add(WrapLeft(resetLayoutBtn));
    }

    private void SelectTheme(string key)
    {
        selectedTheme = Appearance.NormalizeTheme(key);
        bool prev = updating;
        updating = true;
        try { themeButtons[selectedTheme].IsChecked = true; }
        finally { updating = prev; }
    }

    private static void Scales(ComboBox combo, double value)
    {
        combo.Items.Clear();
        foreach (double n in ScalePresets.Append(value).Distinct().Order())
            combo.Items.Add(new ComboBoxItem { Content = $"{n:P0}", Tag = n });
        combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().First(i => Math.Abs((double)i.Tag - value) < 0.001);
    }

    private Dictionary<string, string> CurrentPalette() => Appearance.Palette(Baseline with { Theme = selectedTheme, CustomThemeColors = custom });

    private EditorSettings AppearanceDraft() => Baseline with
    {
        Theme = selectedTheme,
        CustomThemeColors = new(custom),
        FontScale = font.SelectedItem is ComboBoxItem { Tag: double f } ? f : Baseline.FontScale,
        UiScale = scale.SelectedItem is ComboBoxItem { Tag: double s } ? (int)Math.Round(s * 100) : Baseline.UiScale,
        CompactMode = compact.IsChecked == true,
        ShowIcons = showIcons.IsChecked == true
    };

    private void PreviewAppearance()
    {
        if (updating) return;
        previewed = true;
        Appearance.Apply(AppearanceDraft());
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
        if (key == "accent") { colors["brand"] = colors["brand_end"] = value; colors["brand_text"] = Appearance.Contrast(value); }
        if (key == "selected") colors["hover"] = value;
        custom = colors;
        SelectTheme("custom");
        UpdatePreview();
        PreviewAppearance();
        MarkDirty();
    }

    private void UpdatePreview()
    {
        bool prev = updating;
        updating = true;
        try
        {
            bool isCustom = selectedTheme == "custom";
            Ui.Show(isCustom, customColorsCard);
            preset.SelectedItem = preset.Items.Cast<Choice>().FirstOrDefault(c => Appearance.PresetPalette(c.Key) is var p && p.Count == custom.Count &&
                p.All(e => custom.TryGetValue(e.Key, out var v) && v.Equals(e.Value, StringComparison.OrdinalIgnoreCase)));
            if (selectedTheme == "system")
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
}
