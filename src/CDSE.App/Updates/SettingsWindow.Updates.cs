using System.Windows;
using System.Windows.Controls;

namespace CDSE.App;

// Left out of builds with OnlineUpdate=false (see CDSE.App.csproj).
public sealed partial class SettingsWindow
{
    private CheckBox? autoUpdates;
    private TextBlock? versionSummary;

    partial void AddUpdateCard(StackPanel page)
    {
        var card = Card(page, "settings.updates_group");
        autoUpdates = new CheckBox();
        BindCheck(autoUpdates, "settings.auto_check_updates");
        autoUpdates.Click += (_, _) => MarkDirty();
        card.Children.Add(autoUpdates);
        Hint(card, "settings.auto_check_updates_hint", indent: true);

        var row = new DockPanel { Margin = new(0, 4, 0, 0) };
        var check = Ui.Button("menu.check_update", (_, _) =>
        {
            if ((Owner as MainWindow)?.DataContext is MainViewModel model && model.CanUpdate)
                model.CheckForUpdateCommand.Execute(null);
        });
        check.Margin = default;
        Loaded += (_, _) => check.IsEnabled = AppUpdate.CanInstall && (Owner as MainWindow)?.DataContext is MainViewModel;
        DockPanel.SetDock(check, Dock.Right);
        row.Children.Add(check);
        versionSummary = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        versionSummary.SetResourceReference(StyleProperty, "SecondaryText");
        RefreshUpdateLabels();
        row.Children.Add(versionSummary);
        card.Children.Add(row);
    }

    partial void LoadUpdateSettings(EditorSettings source)
    {
        if (autoUpdates is not null) autoUpdates.IsChecked = source.AutoCheckUpdates;
    }

    partial void ApplyUpdateSettings(ref EditorSettings target)
    {
        if (autoUpdates is not null) target = target with { AutoCheckUpdates = autoUpdates.IsChecked == true };
    }

    partial void RefreshUpdateLabels()
    {
        if (versionSummary is not null)
            versionSummary.Text = $"v{AppUpdate.Current} · {Tr.Format("ui.game_version", ("version", Ui.GameVersion))}";
    }
}
