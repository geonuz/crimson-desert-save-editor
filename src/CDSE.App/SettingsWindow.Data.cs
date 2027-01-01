using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows.Controls;
using System.Windows;

namespace CDSE.App;

public sealed partial class SettingsWindow
{
    [MemberNotNull(nameof(clearCacheButton))]
    private StackPanel AddDataPage()
    {
        var dataPage = Page("settings.nav_data", "settings.data_subtitle");
        var gameCard = Card(dataPage, "settings.game_group");
        BindCheck(autoGame, "ui.auto_game_folder");
        autoGame.Margin = new(0, 0, 0, 12);
        autoGame.Click += (_, _) =>
        {
            if (autoGame.IsChecked == true) manualGame = gameRoot.Text;
            else gameRoot.Text = manualGame;
            UpdatePaths(); UpdateDataStatus(); MarkDirty();
        };
        gameCard.Children.Add(autoGame);
        PathRow(gameCard, "ui.game_folder", gameRoot, () => { UpdateDataStatus(); MarkDirty(); });
        Hint(gameCard, "ui.game_hint", indent: false, bottomMargin: 0);

        var syncCard = Card(dataPage, "settings.sync_group");
        Row(syncCard, "settings.sync_state_label", syncStateText);
        Row(syncCard, "settings.dlc_state_label", dlcStateText);
        BindCheck(autoSync, "settings.auto_sync_game_data");
        autoSync.Margin = new(0, 4, 0, 0);
        autoSync.Click += (_, _) => MarkDirty();
        syncCard.Children.Add(autoSync);
        Hint(syncCard, "settings.auto_sync_hint", indent: true);
        var syncActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 4, 0, 8) };
        syncActions.Children.Add(Ui.Button("Sync Items Local", async (_, _) => await Synchronize(), "AccentButton"));
        clearCacheButton = Ui.Button("settings.clear_cache", (_, _) => ClearCache());
        syncActions.Children.Add(clearCacheButton);
        syncCard.Children.Add(syncActions);
        syncStatus.SetResourceReference(StyleProperty, "SecondaryText");
        syncCard.Children.Add(syncStatus);

        var diagCard = Card(dataPage, "settings.diagnostics_group");
        Hint(diagCard, "settings.diagnostics_hint", indent: false);
        diagCard.Children.Add(WrapLeft(Ui.Button("settings.open_app_folder", (_, _) => OpenFolder(AppContext.BaseDirectory))));
        return syncActions;
    }

    private void UpdateDataStatus()
    {
        bool synced = CatalogFiles.Synced;
        syncStateText.Text = Tr.Text(synced ? "settings.sync_state_synced" : "settings.sync_state_bundled");
        syncStateText.SetResourceReference(TextBlock.ForegroundProperty, synced ? "success" : "text_dim");
        clearCacheButton.IsEnabled = synced;

        string folder = gameRoot.Text.Trim();
        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            dlcStateText.Text = Tr.Text("settings.dlc_unknown");
            dlcStateText.SetResourceReference(TextBlock.ForegroundProperty, "text_dim");
        }
        else if (Directory.Exists(Path.Combine(folder, "dlc", "dlc_01")))
        {
            dlcStateText.Text = Tr.Text("settings.dlc_detected");
            dlcStateText.SetResourceReference(TextBlock.ForegroundProperty, "success");
        }
        else
        {
            dlcStateText.Text = Tr.Text("settings.dlc_not_detected");
            dlcStateText.SetResourceReference(TextBlock.ForegroundProperty, "warning");
        }
    }

    private async Task Synchronize()
    {
        var model = (Owner as MainWindow)?.DataContext as MainViewModel;
        if (synchronizing || model?.Busy == true) return;
        string path = gameRoot.Text.Trim();
        if (!SaveLocations.ValidGame(path)) { ThemedMessageBox.Show(this, Tr.Text("ui.invalid_game"), Tr.Text("Settings")); return; }
        string? failure = null;
        synchronizing = true;
        IsEnabled = false;
        model?.Busy = true;
        try
        {
            await MainViewModel.Sync(path, text => syncStatus.Text = text, model);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            syncStatus.Text = Tr.Text("sync.failed") + " " + ErrorCodes.Describe(error);
            failure = syncStatus.Text;
        }
        finally
        {
            model?.Busy = false;
            IsEnabled = true;
            synchronizing = false;
            UpdateDataStatus();
        }
        if (failure is not null) ThemedMessageBox.Show(this, failure, Tr.Text("Sync Items Local"), MessageBoxButton.OK);
    }

    private void ClearCache()
    {
        if (synchronizing || Owner?.DataContext is MainViewModel { Busy: true } || !CatalogFiles.Synced) return;
        if (ThemedMessageBox.Show(this, Tr.Text("settings.clear_cache_confirm"), Tr.Text("settings.clear_cache"),
            MessageBoxButton.YesNo, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            CatalogFiles.ClearCache();
            ((Owner as MainWindow)?.DataContext as MainViewModel)?.RefreshLanguage();
            syncStatus.Text = Tr.Text("settings.cache_cleared");
            UpdateDataStatus();
        }
        catch (Exception error) when (error.IsFileError())
        {
            ThemedMessageBox.Show(this, ErrorCodes.Describe(error), Tr.Text("settings.clear_cache"), MessageBoxButton.OK);
        }
    }
}
