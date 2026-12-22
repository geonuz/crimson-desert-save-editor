using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CDSE.App;

internal static class Ui
{
    /// <summary>Replaces a table's rows and keeps the order the user picked by clicking a header.</summary>
    public static void SetRows(DataGrid grid, System.Collections.IEnumerable rows)
    {
        var sorts = grid.Items.SortDescriptions.ToArray();
        grid.ItemsSource = rows;
        foreach (var sort in sorts) grid.Items.SortDescriptions.Add(sort);
    }
    /// <summary>Selects every item whose key is in <paramref name="keys"/>; pair with a re-entry guard around SelectionChanged.</summary>
    public static void SelectByKey<T, TKey>(DataGrid grid, IEnumerable<T> items, IReadOnlySet<TKey> keys, Func<T, TKey> key)
    {
        if (keys.Count == 0) return;
        foreach (var item in items)
            if (keys.Contains(key(item))) grid.SelectedItems.Add(item);
    }
    /// <summary>Remeasures a table's Auto columns. They keep their first measurement, taken while the page was hidden or
    /// before a row's text changed in place (a house imported into a plot), so a longer value would be cut off. The collapsed
    /// layout must run before widths are restored, or Auto columns keep shrinking and star columns stop sharing the space.</summary>
    public static void FitAutoColumns(DataGrid grid) => grid.Dispatcher.InvokeAsync(() =>
    {
        var widths = grid.Columns.Select(c => c.Width).ToArray();
        foreach (var column in grid.Columns.Where(c => c.Width.IsAuto)) column.Width = 0;
        grid.UpdateLayout();
        for (int i = 0; i < widths.Length; i++) grid.Columns[i].Width = widths[i];
    }, System.Windows.Threading.DispatcherPriority.Loaded);
    public static Button Button(string key, RoutedEventHandler action, string? style = null)
    {
        var button = new Button { Margin = new(0, 0, 6, 0) }; Tr.Bind(button, ContentControl.ContentProperty, key);
        if (style is not null) button.SetResourceReference(FrameworkElement.StyleProperty, style);
        button.Click += action; return button;
    }
    // A key gives a caption that follows a language switch; code that sets Text later replaces it.
    public static TextBlock Text(string key)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        if (key.Length > 0) Tr.Bind(text, TextBlock.TextProperty, key);
        return text;
    }
    /// <summary>
    /// Keeps a page on its model: runs changed when the page gets a model and whenever the model raises property. A hidden page
    /// waits until it is shown, then runs once; everyShow also runs it each time the page is shown. A page given another model
    /// stops listening to the old one.
    /// </summary>
    public static void Follow(FrameworkElement page, string property, Action changed, bool everyShow = false)
    {
        bool stale = false;
        void Update()
        {
            stale = !page.IsVisible;
            if (!stale) changed();
        }
        System.ComponentModel.PropertyChangedEventHandler handler = (_, e) => { if (e.PropertyName == property) Update(); };
        MainViewModel? current = null;
        void FollowModel(MainViewModel? model)
        {
            if (current == model) return;
            if (current is not null) current.PropertyChanged -= handler;
            current = model;
            if (model is not null) { model.PropertyChanged += handler; Update(); }
        }
        page.DataContextChanged += (_, e) => { if (page.IsLoaded) FollowModel(e.NewValue as MainViewModel); };
        page.Loaded += (_, _) => FollowModel(page.DataContext as MainViewModel);
        page.Unloaded += (_, _) => FollowModel(null);
        page.IsVisibleChanged += (_, _) => { if (page.IsVisible && current is not null && (stale || everyShow)) Update(); };
    }
    public static Window? Owner => Application.Current?.Dispatcher.CheckAccess() == true
        ? Application.Current.Windows.OfType<Window>().LastOrDefault(w => w.IsActive) : null;
    public static void Setup(Window window, string title, double width, double height)
    {
        window.SetResourceReference(FrameworkElement.StyleProperty, "DialogWindow");
        window.Title = Tr.Text(title); window.Width = width; window.Height = height;
        window.MinWidth = Math.Min(width, 640); window.MinHeight = Math.Min(height, 400);
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.Loaded += (_, _) => { if (window.Content is FrameworkElement content) content.SetResourceReference(FrameworkElement.LayoutTransformProperty, "UiTransform"); };
        if (window.Owner is null && Owner is { } owner && owner != window) window.Owner = owner;
    }
    /// <summary>Crimson Desert version this release was verified against.</summary>
    public static string GameVersion { get; } = typeof(Ui).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "GameVersion").Value!;
    /// <summary>Save slots (rows with a Group property) under the default, additional and manual headings, in that order.</summary>
    public static System.Windows.Data.ListCollectionView SlotGroups(System.Collections.IList rows)
    {
        var view = new System.Windows.Data.ListCollectionView(rows);
        var grouping = new System.Windows.Data.PropertyGroupDescription(nameof(SaveSlot.Group));
        foreach (string category in new[] { "default", "additional", "manual" }) grouping.GroupNames.Add(Tr.Text("ui.slots_" + category));
        view.GroupDescriptions.Add(grouping);
        return view;
    }
    public static string? PickSave(Window owner)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Tr.Text("Open Save File"), Filter = "Save Files (*.save)|*.save|All Files (*.*)|*.*", CheckFileExists = true };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }
    /// <summary>Puts text on the clipboard; another program may hold it for a moment, which is shown and returned, null on success.</summary>
    public static string? Copy(string text, string title = "CDSE")
    {
        try { Clipboard.SetText(text); return null; }
        catch (System.Runtime.InteropServices.COMException error)
        {
            string problem = Tr.Text("Operation failed: ") + error.Message;
            ThemedMessageBox.Show(problem, title, MessageBoxButton.OK, MessageBoxImage.Error);
            return problem;
        }
    }
    public static void OpenFolder(Window? owner, string path, string title = "CDSE", bool create = false, string? select = null)
    {
        if (!create && (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)))
        {
            ThemedMessageBox.Show(owner, Tr.Text("ui.path_not_found"), title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            if (create) Directory.CreateDirectory(path);
            Process.Start(select is null ? new ProcessStartInfo(path) { UseShellExecute = true }
                : new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select,", select }, UseShellExecute = true });
        }
        catch (Exception error) when (error.IsFileError() || error is System.ComponentModel.Win32Exception)
        {
            ThemedMessageBox.Show(owner, ErrorCodes.Describe(error), title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    public static ScrollViewer Scroll(UIElement content) => new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
}

internal static class TypingDelay
{
    public static void BindFilter(FrameworkElement page, TextBox search, Action filter) =>
        Bind(search, () => { if (page.DataContext is MainViewModel) filter(); });

    // Programmatic changes normally filter immediately. The database also batches changes made by code.
    public static Action Bind(TextBox search, Action filter, int milliseconds = 200, bool delayAll = false)
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); filter(); };
        search.Unloaded += (_, _) => timer.Stop();
        search.TextChanged += (_, _) =>
        {
            timer.Stop();
            if (delayAll || search.IsKeyboardFocusWithin) timer.Start();
            else filter();
        };
        return timer.Stop;
    }
}

public static class ThemedMessageBox
{
    public static MessageBoxResult Show(string message, string title = "CDSE", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None, Dictionary<MessageBoxResult, string>? labels = null,
        UIElement? details = null) => Show(Ui.Owner, message, title, buttons, image, defaultResult, labels, details);
    /// <summary>details, if any, shows under the message and scrolls with it, such as formatted release notes.</summary>
    public static MessageBoxResult Show(Window? owner, string message, string title, MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None, Dictionary<MessageBoxResult, string>? labels = null,
        UIElement? details = null)
    {
        var progress = owner as ProgressWindow;
        if (progress is not null) owner = progress.Owner;
        var dialog = new Window { SizeToContent = SizeToContent.Height, MaxHeight = 650, ResizeMode = ResizeMode.NoResize, Owner = owner };
        Ui.Setup(dialog, title, details is null ? 540 : 640, 230);
        var body = new DockPanel { Margin = new(20) };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 20, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom); body.Children.Add(footer);
        var text = Ui.Text(""); text.Text = message;
        if (details is null) body.Children.Add(Ui.Scroll(text));
        else
        {
            if (details is FrameworkElement element) element.Margin = new(0, 14, 0, 0);
            body.Children.Add(Ui.Scroll(new StackPanel { Children = { text, details } }));
        }
        dialog.Content = body;
        MessageBoxResult result = buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.Cancel;
        var choices = buttons switch { MessageBoxButton.YesNo => new[] { MessageBoxResult.Yes, MessageBoxResult.No },
            MessageBoxButton.YesNoCancel => [MessageBoxResult.Yes, MessageBoxResult.No, MessageBoxResult.Cancel],
            MessageBoxButton.OKCancel => [MessageBoxResult.OK, MessageBoxResult.Cancel], _ => [MessageBoxResult.OK] };
        foreach (var choice in choices)
        {
            var button = Ui.Button(labels?.GetValueOrDefault(choice) ?? choice.ToString(), (_, _) => { result = choice; dialog.DialogResult = true; });
            button.IsDefault = choice == (defaultResult == MessageBoxResult.None ? choices[^1] : defaultResult);
            button.IsCancel = choice == MessageBoxResult.Cancel || buttons == MessageBoxButton.YesNo && choice == MessageBoxResult.No;
            footer.Children.Add(button);
        }
        progress?.Hide();
        try { dialog.ShowDialog(); return result; }
        finally { progress?.Resume(); }
    }
}
