using System.Windows;

namespace CDSE.App;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        // The close button of a dialog's title bar; a running task's window closes itself.
        System.Windows.Input.CommandManager.RegisterClassCommandBinding(typeof(Window), new(SystemCommands.CloseWindowCommand,
            (window, _) => SystemCommands.CloseWindow((Window)window), (window, e) => e.CanExecute = window is not ProgressWindow));
        Appearance.Apply(SettingsStore.Current);
        Appearance.WatchSystemTheme();
        // The last stop for an error no handler caught: logged with its code and shown, rather than closing the editor and its edits.
        bool reporting = false;
        DispatcherUnhandledException += (_, e) =>
        {
            if (reporting || e.Exception is OutOfMemoryException) return;
            reporting = true;
            try
            {
                ThemedMessageBox.Show(Tr.Text("Operation failed: ") + ErrorCodes.Describe(e.Exception));
                e.Handled = true;
            }
            finally { reporting = false; }
        };
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool firstRun = !System.IO.File.Exists(SettingsStore.FilePath);
        string? cacheError = CatalogFiles.TryReload();
        var model = new MainViewModel();
        if (cacheError is not null) model.Status = Tr.Text("sync.cache_error") + " " + cacheError;
        var window = new MainWindow(model);
        MainWindow = window;
        window.Show();
        // Before RecommendSyncAsync: its dialog would hold back the signal an updating version waits for.
        StartUpdates(model);
        if (firstRun && !CatalogFiles.Synced) await window.RecommendSyncAsync();
        if (!window.IsVisible) return;
        if (e.Args.Length == 1) await model.LoadFileAsync(e.Args[0], createPristine: true);
        else await RunStartupActionAsync(model);
        if (window.IsVisible && SettingsStore.Current.AutoSyncGameData) await model.CheckGameDataAsync();
    }

    private async Task RunStartupActionAsync(MainViewModel model)
    {
        switch (SettingsStore.Current.Startup)
        {
            case StartupAction.OpenSlots:
                model.OpenCommand.Execute(null);
                break;
            case StartupAction.OpenLastSave:
                string? last = SettingsStore.Current.RecentSaveFiles.FirstOrDefault(System.IO.File.Exists);
                if (last is null) break;
                CDSE.Core.Saves.SaveDocument.Preview preview;
                try { preview = await Task.Run(() => new CDSE.Core.Saves.SaveDocument.Preview(last)); }
                catch (Exception error) when (error is not OutOfMemoryException) { break; }
                if (MainWindow?.IsVisible == true && SlotVersionRow.FitOf(preview.Version) is VersionFit.Match or VersionFit.Differs)
                    await model.TryLoadFileAsync(preview);
                break;
        }
    }

    // Implemented in Updates/App.Updates.cs; without that file (OnlineUpdate=false) the compiler drops the call.
    partial void StartUpdates(MainViewModel model);
}
