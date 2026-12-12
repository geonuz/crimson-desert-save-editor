using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CDSE.App;

public sealed class AboutWindow : Window
{
    /// <summary>A license file and the name the list shows for it.</summary>
    public sealed record LicenseEntry(string Label, string FullPath)
    {
        public override string ToString() => Label;
    }

    // The bundled notices by file name; any other file shows under its own name.
    private static readonly Dictionary<string, string> LicenseLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Upstream-MPL-2.0.txt"] = "Upstream MPL-2.0 (CrimsonSaveEditor)", ["crimson-rs-MIT.txt"] = "crimson-rs (MIT)",
        ["K4os-LZ4-MIT.txt"] = "K4os.Compression.LZ4 (MIT)", ["LZ4-native-BSD-2-Clause.txt"] = "LZ4 (BSD-2-Clause)",
        ["Pretendard-OFL.txt"] = "Pretendard (SIL OFL 1.1)", ["Rajdhani-OFL.txt"] = "Rajdhani (SIL OFL 1.1)"
    };

    /// <summary>CDSE's own license first, then every other notice by name. LICENSES.md, the index of them, is left out.</summary>
    public static LicenseEntry[] Licenses(string folder)
    {
        string own = Path.Combine(folder, "LICENSE");
        if (!File.Exists(own)) own = Path.Combine(AppContext.BaseDirectory, "LICENSE");
        IEnumerable<LicenseEntry> others = Directory.Exists(folder)
            ? new DirectoryInfo(folder).GetFiles().Where(f => !f.Name.Equals("LICENSE", StringComparison.OrdinalIgnoreCase) && !f.Name.Equals("LICENSES.md", StringComparison.OrdinalIgnoreCase))
                .Select(f => new LicenseEntry(LicenseLabels.GetValueOrDefault(f.Name, Path.GetFileNameWithoutExtension(f.Name)), f.FullName))
                .OrderBy(e => e.Label, StringComparer.OrdinalIgnoreCase)
            : [];
        return [new("CDSE (MIT)", own), .. others];
    }

    public AboutWindow()
    {
        Ui.Setup(this, "About", 800, 640);
        var root = new DockPanel { Margin = new(20) }; Content = root;

        // The brand lockup: the emblem, the logotype with the full name, and what this copy is.
        var header = new DockPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var mark = new Image { Source = (ImageSource)FindResource("BrandMark"), Width = 56, Height = 56, Margin = new(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(mark, Dock.Left); header.Children.Add(mark);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; header.Children.Add(titles);
        var name = new TextBlock { Text = "CDSE", FontSize = 26 }; name.SetResourceReference(StyleProperty, "BrandName"); titles.Children.Add(name);
        var subtitle = new TextBlock { Text = "Crimson Desert Save Editor" }; subtitle.SetResourceReference(StyleProperty, "SecondaryText"); titles.Children.Add(subtitle);
        var pills = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 6, 0, 0) }; titles.Children.Add(pills);
        foreach (string text in new[] { $"v{typeof(AboutWindow).Assembly.GetName().Version!.ToString(3)}", Tr.Format("ui.game_version", ("version", Ui.GameVersion)), "MIT License" })
            pills.Children.Add(Pill(text));
        var rule = new Border { Height = 2, Background = (Brush)FindResource("BrandRule"), Margin = new(0, 14, 0, 14) }; DockPanel.SetDock(rule, Dock.Top); root.Children.Add(rule);

        var close = Ui.Button("Close", (_, _) => Close()); close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new(0, 12, 0, 0); close.IsCancel = true;
        DockPanel.SetDock(close, Dock.Bottom); root.Children.Add(close);

        var tabs = new TabControl(); root.Children.Add(tabs);
        var credits = new Border { Margin = new(16, 12, 16, 16), Child = ReleaseNotes.View(Tr.Text("about.credits")) };
        tabs.Items.Add(new TabItem { Header = Tr.Text("Credits"), Content = Ui.Scroll(credits) });

        var licenses = new DockPanel();
        var selector = new ComboBox { Margin = new(0, 8, 0, 12), DisplayMemberPath = nameof(LicenseEntry.Label) }; DockPanel.SetDock(selector, Dock.Top); licenses.Children.Add(selector);
        var notice = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new("Consolas"), Padding = new(12) };
        notice.SetResourceReference(FontSizeProperty, "SmallSize");
        licenses.Children.Add(notice);
        selector.ItemsSource = Licenses(Path.Combine(AppContext.BaseDirectory, "licenses"));
        selector.SelectionChanged += (_, _) =>
        {
            if (selector.SelectedItem is not LicenseEntry entry) { notice.Text = ""; return; }
            try { notice.Text = File.ReadAllText(entry.FullPath); }
            catch (Exception e) when (e.IsFileError()) { notice.Text = Tr.Text("Notice file unavailable. Reinstall the complete application."); }
        };
        selector.SelectedIndex = 0;
        tabs.Items.Add(new TabItem { Header = Tr.Text("Licenses"), Content = licenses });
    }

    // A small rounded label, as the status bar shows the game version.
    private static Border Pill(string text)
    {
        var label = new TextBlock { Text = text, FontSize = 11 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "text_dim");
        var pill = new Border { Margin = new(0, 0, 6, 0), Padding = new(7, 1, 7, 2), CornerRadius = new(9), BorderThickness = new(1), VerticalAlignment = VerticalAlignment.Center, Child = label };
        pill.SetResourceReference(BorderBrushProperty, "border");
        pill.SetResourceReference(BackgroundProperty, "header");
        return pill;
    }
}
