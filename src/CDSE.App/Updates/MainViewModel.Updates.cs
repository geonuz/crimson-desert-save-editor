using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CDSE.App;

// Updates/ is left out of a build with OnlineUpdate=false (Directory.Build.props).
public partial class MainViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasUpdate))] [NotifyCanExecuteChangedFor(nameof(InstallUpdateCommand))] private AppRelease? availableUpdate;
    public bool HasUpdate => AvailableUpdate is not null;
    public bool CanUpdate => AppUpdate.CanInstall;

    private int updateCheck;
    // At startup a failure stays silent, since offline use is normal.
    public async Task FindUpdateAsync()
    {
        if (!CanUpdate) return;
        int run = ++updateCheck;
        try
        {
            var release = await AppUpdate.CheckAsync();
            if (run == updateCheck) AvailableUpdate = release;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { }
    }

    partial void RefreshUpdateCommands() => Notify(CheckForUpdateCommand, InstallUpdateCommand);

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task CheckForUpdateAsync()
    {
        if (Busy) return;
        updateCheck++; // A startup check still in flight must not replace this answer.
        bool answered = false;
        AppRelease? found = null;
        await RunAsync(Tr.Text("ui.update_checking"), async () => { found = await AppUpdate.CheckAsync(); answered = true; });
        if (!answered) return;
        Status = FileState;
        if (found is null)
        {
            AvailableUpdate = null;
            ThemedMessageBox.Show(Tr.Format("ui.update_latest", ("version", AppUpdate.Current)));
        }
        else if (!AppUpdate.CanInstall)
        {
            AvailableUpdate = null;
            ThemedMessageBox.Show(Tr.Format("ui.update_available_manual", ("version", found.Version), ("current", AppUpdate.Current)), Tr.Text("ui.update_title"),
                MessageBoxButton.OK, MessageBoxResult.OK, details: ReleaseNotes.View(found.NotesIn(Tr.Language)), below: AskForStar());
        }
        else
        {
            AvailableUpdate = found;
            await InstallUpdateAsync();
        }
    }

    // Not again once the player has pressed it.
    private static StarCard? AskForStar() => SettingsStore.Current.Starred is null ? new() { Margin = new(0, 16, 0, 0) } : null;

    private bool CanInstallUpdate() => !Busy && HasUpdate;

    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private async Task InstallUpdateAsync()
    {
        if (Busy || AvailableUpdate is not { } release) return;
        if (ThemedMessageBox.Show(Tr.Format("ui.update_prompt", ("version", release.Version), ("current", AppUpdate.Current)), Tr.Text("ui.update_title"),
            MessageBoxButton.OKCancel, MessageBoxResult.OK, new() { [MessageBoxResult.OK] = Tr.Text("ui.update_now"), [MessageBoxResult.Cancel] = Tr.Text("ui.later") },
            ReleaseNotes.View(release.NotesIn(Tr.Language)), AskForStar()) != MessageBoxResult.OK ||
            !await ConfirmLeaveAsync()) return;
        bool started = false, rolledBack = false;
        await RunAsync(Tr.Format("ui.update_downloading", ("percent", 0)), async () =>
        {
            string package = await AppUpdate.DownloadAsync(release, AppContext.BaseDirectory, new Progress<int>(percent => Status = Tr.Format("ui.update_downloading", ("percent", percent))));
            Status = Tr.Text("ui.update_installing");
            var rollBack = await Task.Run(() => AppUpdate.Install(package, AppContext.BaseDirectory));
            Status = Tr.Text("ui.update_starting");
            started = await AppUpdate.StartOrRollbackAsync(AppContext.BaseDirectory, rollBack);
            if (started) return;
            rolledBack = true;
            _ = AppUpdate.CleanUpAsync(AppContext.BaseDirectory);
            Status = Tr.Text("ui.update_rolled_back");
        });
        if (started) Application.Current.Shutdown();
        else if (rolledBack) ThemedMessageBox.Show(Status, Tr.Text("ui.update_title"), MessageBoxButton.OK);
    }
}
