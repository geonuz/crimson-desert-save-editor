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
        DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            ThemedMessageBox.Show(Tr.Text("Operation failed: ") + ErrorCodes.Describe(e.Exception));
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
        if (e.Args.Length == 1) await model.LoadFileAsync(e.Args[0], createPristine: true);
        else await RunStartupActionAsync(model);
        if (SettingsStore.Current.AutoSyncGameData) await model.CheckGameDataAsync();
    }

    private static async Task RunStartupActionAsync(MainViewModel model)
    {
        switch (SettingsStore.Current.Startup)
        {
            case StartupAction.OpenSlots:
                model.OpenCommand.Execute(null);
                break;
            case StartupAction.OpenLastSave:
                string? last = SettingsStore.Current.RecentSaveFiles.FirstOrDefault(System.IO.File.Exists);
                if (last is null) break;
                uint? version = await Task.Run(() => CDSE.Core.Saves.SaveDocument.ReadGameVersion(last));
                if (SlotVersionRow.FitOf(version) is VersionFit.Match or VersionFit.Differs)
                    await model.TryLoadFileAsync(last);
                break;
        }
    }

    // Implemented in Updates/App.Updates.cs; without that file (OnlineUpdate=false) the compiler drops the call.
    partial void StartUpdates(MainViewModel model);
}
