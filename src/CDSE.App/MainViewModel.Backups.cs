using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed record BackupRow(string Path, DateTime Modified, long Size)
{
    public string Label => $"{System.IO.Path.GetFileName(Path)}  |  {Modified:yyyy-MM-dd HH:mm:ss}  |  {Size:N0} bytes" +
        (Path.EndsWith(".PRISTINE.bak", StringComparison.Ordinal) ? Tr.Text("  [Reference]") : "");
}

public partial class MainViewModel
{
    public bool IsBackups => CurrentPage == AppPage.Backups;
    public bool IsItems => ItemPages.Contains(CurrentPage);
    [ObservableProperty] private BackupRow[] backups = [];
    [ObservableProperty] private BackupRow? selectedBackup;
    public string BackupCount => Tr.Count(Backups.Length, Backups.Length);
    partial void OnBackupsChanged(BackupRow[] value) => OnPropertyChanged(nameof(BackupCount));
    partial void OnSelectedBackupChanged(BackupRow? value) => RefreshBackupCommands();
    private bool CanUseBackup() => CanSave() && SelectedBackup is not null;
    private void RefreshBackupCommands()
    {
        SaveAsCommand.NotifyCanExecuteChanged(); RefreshBackupsCommand.NotifyCanExecuteChanged();
        RestoreBackupCommand.NotifyCanExecuteChanged(); DeleteBackupCommand.NotifyCanExecuteChanged();
        LocalBackupCommand.NotifyCanExecuteChanged(); PristineCommand.NotifyCanExecuteChanged(); OpenBackupFolderCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task RefreshBackupsAsync() => await RunAsync(Tr.Text("Reading backups…"), () =>
    {
        ReadBackups(); Status = BackupCount; return Task.CompletedTask;
    });

    private void ReadBackups()
    {
        string? selected = SelectedBackup?.Path;
        Backups = document is null ? [] : SaveBackups.List(document.SourcePath).Select(p => new FileInfo(p))
            .Select(f => new BackupRow(f.FullName, f.LastWriteTime, f.Length)).ToArray();
        SelectedBackup = Backups.FirstOrDefault(b => b.Path == selected);
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsAsync()
    {
        var dialog = new SaveFileDialog { Filter = "Crimson Desert SAVE (*.save)|*.save", DefaultExt = ".save", AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(document!.SourcePath) + "_edited.save", OverwritePrompt = true };
        if (dialog.ShowDialog() == true) await SavePathAsync(dialog.FileName);
    }

    private async Task SavePathAsync(string path)
    {
        await RunAsync(Tr.Text("Preparing to save…"), async () =>
        {
            byte[]? expected = File.Exists(path) ? SaveBackups.Hash(path) : null;
            bool makeBackup;
            switch (SettingsStore.Current.BackupBeforeSave)
            {
                case BackupMode.Always: makeBackup = true; break;
                case BackupMode.Never: makeBackup = false; break;
                default:
                    var reply = ThemedMessageBox.Show(Tr.Text("Back up the current file before saving changes?\nYou can restore it from Backup/Restore."),
                        Tr.Text("Save Backup"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
                    if (reply == MessageBoxResult.Cancel) { Status = Tr.Text("Save canceled."); return; }
                    makeBackup = reply == MessageBoxResult.Yes;
                    break;
            }
            int retention = SettingsStore.Current.BackupRetention;
            string? recovery = await Task.Run(() => document!.SaveTo(path, makeBackup, expected, retention));
            var lobby = document!.LobbyBackup;
            var made = new List<(string Source, string Backup)>();
            if (recovery is not null) made.Add((path, recovery));
            if (lobby is { } copy) made.Add(copy);
            string warning = await Task.Run(() => MirrorBackups(made));
            savedInSession = true;
            Refresh(collectionChanged: false); ReadBackups();
            Status = Tr.Format("port.saved", ("path", document!.SourcePath)) + warning;
        });
    }

    // The copies in the app folder are a second line of defense: their failure is a warning on the status, not a failed action.
    internal static string SecondaryBackup(Action mirror)
    {
        try { mirror(); return ""; }
        catch (Exception error) when (error.IsFileError()) { return Tr.Text(" Secondary backup failed: ") + ErrorCodes.Describe(error); }
    }
    internal static string MirrorBackups(IEnumerable<(string Source, string Backup)> made) =>
        !SettingsStore.Current.MirrorLocalBackups ? "" : SecondaryBackup(() =>
        {
            int retention = SettingsStore.Current.BackupRetention;
            foreach (var (source, backup) in made) SaveBackups.Mirror(source, backup, AppContext.BaseDirectory, retention);
        });

    [RelayCommand(CanExecute = nameof(CanUseBackup))]
    private async Task RestoreBackupAsync()
    {
        string path = document!.SourcePath, backup = SelectedBackup!.Path;
        if (ThemedMessageBox.Show(Tr.Format("port.restore_prompt", ("backup", backup), ("path", path)),
            Tr.Text("Restore Backup"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes || !await ConfirmLeaveAsync()) return;
        await RunAsync(Tr.Text("Validating and restoring backup…"), async () =>
        {
            string? recovery = await Task.Run(() =>
            {
                _ = SaveDocument.Open(backup);
                return SaveDocument.RestoreBackup(path, backup);
            });
            document = await Task.Run(() => SaveDocument.Open(path));
            savedInSession = false;
            Refresh(resetSelection: true);
            // Every page reads the restored save at once, as when a save is opened, so no menu keeps the replaced data.
            string failed = await ReadPagesAsync(document!);
            string warning = recovery is null ? "" : await Task.Run(() => MirrorBackups([(path, recovery)]));
            ReadBackups(); Status = Tr.Text("Backup restored and save reloaded.") + failed + warning;
            ThemedMessageBox.Show(Tr.Text("backup.restored_all") + failed + warning, Tr.Text("Restore Backup"), MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    [RelayCommand(CanExecute = nameof(CanUseBackup))]
    private async Task DeleteBackupAsync()
    {
        string path = SelectedBackup!.Path;
        if (ThemedMessageBox.Show(Tr.Format("port.delete_backup", ("name", Path.GetFileName(path))), Tr.Text("Delete Backup"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunAsync(Tr.Text("Deleting backup…"), () => { File.Delete(path); ReadBackups(); Status = Tr.Text("Selected backup deleted."); return Task.CompletedTask; });
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task LocalBackupAsync() => await RunAsync(Tr.Text("Backing up to the local folder…"), async () =>
    {
        string path = document!.SourcePath;
        string? backup = await Task.Run(() => SaveBackups.Create(path, SaveBackups.OpenMirror(path, AppContext.BaseDirectory), SettingsStore.Current.BackupRetention));
        Status = backup is null ? Tr.Text("Save file not found on disk.") : Tr.Text("Backup location: ") + backup;
    });

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task PristineAsync()
    {
        if (ThemedMessageBox.Show(Tr.Text("Use the save currently on disk as the PRISTINE reference?\nThis replaces the existing PRISTINE and excludes unsaved edits."),
            Tr.Text("Set PRISTINE Reference"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunAsync(Tr.Text("Validating reference save…"), async () =>
        {
            string path = document!.SourcePath;
            await Task.Run(() => SaveBackups.Pristine(path, replace: true));
            ReadBackups(); Status = Tr.Text("PRISTINE reference updated.");
            if (SettingsStore.Current.MirrorLocalBackups)
                Status += await Task.Run(() => SecondaryBackup(() => SaveBackups.MirrorPristine(path, AppContext.BaseDirectory, replace: true)));
        });
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task OpenBackupFolderAsync() => await RunAsync(Tr.Text("Opening backup folder…"), () =>
    {
        string path = SaveBackups.DirectoryFor(document!.SourcePath);
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        Status = path; return Task.CompletedTask;
    });
}
