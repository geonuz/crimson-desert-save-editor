using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace CDSE.App;

// In Updates/ because the Nexus Mods build may not hold the address of the repository.
public static class GitHub
{
    private const string Repository = "geonuz/crimson-desert-save-editor";
    public const string Page = "https://github.com/" + Repository;
    public static event Action? Changed;
    // Tests replace both: one acts on the account of whoever runs them, the other opens a browser.
    public static Func<Task<bool>> Send { get; set; } = () => RunAsync("api", "--method", "PUT", "--hostname", "github.com", "--silent", "user/starred/" + Repository);
    public static Action<Window?> Open { get; set; } = OpenPage;

    /// <summary>A browser does not tell whether its page was starred, so only a star given from here counts as given.</summary>
    public static async Task StarAsync(Window? owner)
    {
        bool given = SettingsStore.Current.Starred == true;
        if (!given)
        {
            given = await Send();
            try { SettingsStore.Save(SettingsStore.Current with { Starred = given }); }
            catch (Exception error) when (error.IsFileError()) { }
            Changed?.Invoke();
            if (given) return;
        }
        Open(owner);
    }

    /// <summary>Runs GitHub CLI with the account signed in to it. false: not installed, not signed in, offline or too slow.</summary>
    public static async Task<bool> RunAsync(params string[] arguments)
    {
        // Only from PATH: Windows would look in the current folder first.
        string? program = await Task.Run(() => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(Path.IsPathFullyQualified).Select(folder => Path.Combine(folder, "gh.exe")).FirstOrDefault(File.Exists));
        if (program is null) return false;
        var start = new ProcessStartInfo(program, arguments) { CreateNoWindow = true, UseShellExecute = false };
        start.Environment["GH_PROMPT_DISABLED"] = "1";
        try
        {
            using var process = Process.Start(start)!;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) { process.Kill(true); return false; }
            return process.ExitCode == 0;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    private static void OpenPage(Window? owner)
    {
        try { Process.Start(new ProcessStartInfo(Page) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception error) { ThemedMessageBox.Show(owner, ErrorCodes.Describe(error), "GitHub"); }
    }
}

/// <summary>GitHub | Star</summary>
public sealed class RepositoryBar : Border
{
    // The mark of GitHub, as drawn by Simple Icons (CC0).
    private static readonly Geometry mark = Geometry.Parse("M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.93 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12");
    private readonly TextBlock name = Label("GitHub");
    private readonly Border line = new() { Width = 1, Margin = new(0, 6, 0, 6) };
    private readonly ActionGlyph glyph = StarGlyph(16);

    public Button PageButton { get; }
    public Button StarButton { get; }

    public RepositoryBar()
    {
        var picture = new System.Windows.Shapes.Path { Data = mark, Stretch = Stretch.Uniform, Width = 17, Height = 17, VerticalAlignment = VerticalAlignment.Center };
        picture.SetResourceReference(Shape.FillProperty, "text");
        PageButton = Segment([picture, name], "github.page");
        PageButton.Click += (_, _) => GitHub.Open(Window.GetWindow(this));
        var star = Label(""); Tr.Bind(star, TextBlock.TextProperty, "github.star");
        StarButton = Segment([glyph, star], "github.star");
        StarButton.Click += async (_, _) =>
        {
            StarButton.IsEnabled = false;
            try { await GitHub.StarAsync(Window.GetWindow(this)); }
            finally { StarButton.IsEnabled = true; }
        };
        var row = new Grid { ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) } } };
        Grid.SetColumn(line, 1); Grid.SetColumn(StarButton, 2);
        row.Children.Add(PageButton); row.Children.Add(line); row.Children.Add(StarButton);
        Child = row; CornerRadius = new(6); BorderThickness = new(1);
        SetResourceReference(BorderBrushProperty, "border"); SetResourceReference(BackgroundProperty, "panel");
        line.SetResourceReference(BackgroundProperty, "border");
        IsVisibleChanged += (_, _) => { GitHub.Changed -= Refresh; if (IsVisible) { GitHub.Changed += Refresh; Refresh(); } };
        Refresh();
    }

    /// <summary>Only the mark, for the narrow sidebar.</summary>
    public void Collapse(bool collapsed)
    {
        Ui.Show(!collapsed, name, line, StarButton);
        Grid.SetColumnSpan(PageButton, collapsed ? 3 : 1);
    }

    private void Refresh()
    {
        bool given = SettingsStore.Current.Starred == true;
        glyph.Kind = given ? "starred" : "star";
        Tr.Bind(StarButton, ToolTipProperty, given ? "github.thanks" : "github.star_hint");
    }

    public static ActionGlyph StarGlyph(double size)
    {
        var glyph = new ActionGlyph { Kind = "star", Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        ActionGlyph.SetShow(glyph, true);
        glyph.SetResourceReference(ActionGlyph.ForegroundProperty, "warning");
        return glyph;
    }

    private static TextBlock Label(string text) => new() { Text = text, Margin = new(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private static Button Segment(UIElement[] parts, string key)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var part in parts) content.Children.Add(part);
        var button = new Button { Content = content, Padding = new(8, 4, 8, 4) };
        button.SetResourceReference(StyleProperty, "ToolButton");
        Tr.Bind(button, ToolTipProperty, key); Tr.Bind(button, AutomationProperties.NameProperty, key);
        return button;
    }
}

public sealed class StarCard : Border
{
    private readonly ActionGlyph glyph = RepositoryBar.StarGlyph(28);
    private readonly TextBlock title = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    public RepositoryBar Bar { get; } = new() { MinWidth = 190, Margin = new(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

    public StarCard()
    {
        var why = Ui.Text("github.ask_why"); why.SetResourceReference(StyleProperty, "SecondaryText"); why.TextWrapping = TextWrapping.Wrap; why.Margin = new(0, 2, 0, 0);
        glyph.Margin = new(0, 0, 14, 0);
        DockPanel.SetDock(glyph, Dock.Left); DockPanel.SetDock(Bar, Dock.Right);
        Child = new DockPanel { Children = { glyph, Bar, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, why } } } };
        Padding = new(16, 12, 12, 12); CornerRadius = new(8); BorderThickness = new(1);
        SetResourceReference(BorderBrushProperty, "border"); SetResourceReference(BackgroundProperty, "header");
        IsVisibleChanged += (_, _) => { GitHub.Changed -= Refresh; if (IsVisible) { GitHub.Changed += Refresh; Refresh(); } };
        Refresh();
    }

    private void Refresh()
    {
        bool given = SettingsStore.Current.Starred == true;
        glyph.Kind = given ? "starred" : "star";
        Tr.Bind(title, TextBlock.TextProperty, given ? "github.thanks" : "github.ask");
    }
}
