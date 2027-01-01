using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CDSE.App;
using CDSE.Core.Saves;

// WPF windows and DlcContent.Hidden are process-wide, so tests using them carry [DoNotParallelize].
[assembly: Parallelize(Workers = 12, Scope = ExecutionScope.ClassLevel)]

namespace CDSE.Tests;

// A throwaway settings file: the user's own game folder could hide DLC content and change what catalog tests see.
[TestClass]
public sealed class TestRun
{
    private static string oldPath = "";
    private static EditorSettings old = new();
    private static readonly System.Collections.Concurrent.ConcurrentQueue<string> dialogs = new();

    [AssemblyInitialize]
    public static void Initialize(TestContext _)
    {
        old = SettingsStore.Current; oldPath = SettingsStore.FilePath;
        SettingsStore.FilePath = Path.Combine(Path.GetTempPath(), "save-tests-" + Guid.NewGuid().ToString("N") + ".json");
        SettingsStore.Save(new EditorSettings { Language = "ko", AutoGameFolder = false });
        Tr.SetLanguage("ko");
        DlcContent.Hidden = false;
        // A dialog a test opens by mistake would wait for a click on the real screen, and its Save button would write to the test's save.
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((sender, _) =>
        {
            // Not yet modal here: the first size comes before the thread enters its dialog loop.
            var window = (Window)sender;
            window.Dispatcher.BeginInvoke(() =>
            {
                if (!System.Windows.Interop.ComponentDispatcher.IsThreadModal || !window.IsVisible || window.Left == TestUi.OffScreen) return;
                dialogs.Enqueue(window.Title);
                window.Close();
            });
        }));
    }

    [AssemblyCleanup]
    public static void Cleanup()
    {
        string temporary = SettingsStore.FilePath;
        DlcContent.Hidden = false;
        SettingsStore.Save(old); SettingsStore.FilePath = oldPath; File.Delete(temporary);
        Assert.AreEqual("", string.Join(", ", dialogs), "Tests opened these dialogs.");
    }
}

internal sealed class TempFolder : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("CDSE-").FullName;
    public string Named(string name) => Path.Combine(Root, name);
    public void Dispose() => Directory.Delete(Root, true);
}

// A settings file of its own for one test; the settings and the look from before come back with it.
internal sealed class SettingsScope : IDisposable
{
    private readonly TempFolder temp = new();
    private readonly string path = SettingsStore.FilePath;
    private readonly EditorSettings settings = SettingsStore.Current, applied = Appearance.Applied;

    public SettingsScope(EditorSettings? start = null)
    {
        SettingsStore.FilePath = temp.Named("settings.json");
        SettingsStore.Save(start ?? settings);
    }

    // Applying needs the application's resources, which a test without a window does not have.
    public static void Apply(EditorSettings settings) { SettingsStore.Save(settings); Appearance.Apply(settings); }

    public void Dispose()
    {
        SettingsStore.FilePath = path;
        SettingsStore.Save(settings);
        if (!ReferenceEquals(Appearance.Applied, applied)) Appearance.Apply(applied);
        temp.Dispose();
    }
}

internal static class TestFiles
{
    internal static string Resources { get; } = Find(new DirectoryInfo(AppContext.BaseDirectory));
    private static string Find(DirectoryInfo folder) => File.Exists(Path.Combine(folder.FullName, "resources/data/knowledge_ui.json"))
        ? Path.Combine(folder.FullName, "resources")
        : Find(folder.Parent ?? throw new Microsoft.VisualStudio.TestTools.UnitTesting.AssertInconclusiveException("Repository resources not found."));
}

internal static class TestUi
{
    // App.App would run OnStartup on the first dispatcher pump and open a real main window that outlives its test thread.
    internal static void EnsureApp()
    {
        if (Application.Current is not null) return;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/CDSE;component/Theme.xaml", UriKind.Relative) });
        app.Resources["BooleanVisibility"] = new BooleanToVisibilityConverter();
        Appearance.Apply(SettingsStore.Current);
    }

    internal const double OffScreen = -10000;
    internal static T Hidden<T>(T window) where T : Window
    { window.Left = OffScreen; window.Top = OffScreen; window.WindowStartupLocation = WindowStartupLocation.Manual; window.ShowActivated = false; window.ShowInTaskbar = false; return window; }

    internal static IEnumerable<T> Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var nested in Find<T>(child)) yield return nested;
        }
    }

    internal static void Pump(Func<Task> action)
    {
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        var previous = System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));
        try
        {
            var task = action();
            var frame = new System.Windows.Threading.DispatcherFrame();
            _ = task.ContinueWith(_ => dispatcher.BeginInvoke(() => frame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
        }
        finally { System.Threading.SynchronizationContext.SetSynchronizationContext(previous); }
    }

    /// <summary>Make the target in a method of its own that is not inlined, so no local keeps it.</summary>
    internal static void AssertFreed(WeakReference target)
    {
        for (int i = 0; i < 5 && target.IsAlive; i++)
        {
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(target.IsAlive);
    }

    internal static void Capture(Window window, string page)
    {
        string? output = Environment.GetEnvironmentVariable("CDSE_UI_PREVIEW");
        if (output is null) return;
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string path = Path.Combine(Path.GetDirectoryName(output)!, Path.GetFileNameWithoutExtension(output) + "-" + page + ".png");
        using var stream = File.Create(path); encoder.Save(stream);
    }

    internal static void AssertSideBySide(FrameworkElement page, FrameworkElement left, FrameworkElement right)
    {
        page.UpdateLayout();
        double Top(FrameworkElement table) => table.TranslatePoint(new(), page).Y;
        Assert.AreEqual(Top(left), Top(right), 0.5, "Both tables start at the same height.");
        Assert.AreEqual(Top(left) + left.ActualHeight, Top(right) + right.ActualHeight, 0.5, "Both tables end at the same height.");
    }
}

// Dispose takes every edit back first, as a window closed over unsaved edits would ask to save them.
internal sealed class UiSession : IDisposable
{
    public SaveDocument? Document { get; }
    public MainViewModel Model { get; }
    public MainWindow Window { get; }

    public UiSession(SaveDocument? document = null)
    {
        TestUi.EnsureApp();
        Document = document;
        Model = new MainViewModel(document);
        Window = TestUi.Hidden(new MainWindow(Model));
        Window.Show();
    }

    public static UiSession Open(string path) => new(SaveDocument.Open(path));
    public void Deconstruct(out SaveDocument document, out MainViewModel model, out MainWindow window) => (document, model, window) = (Document!, Model, Window);
    public void Dispose()
    {
        if (Document is not null) while (Document.CanUndo) Document.Undo();
        Window.Close();
    }
}
