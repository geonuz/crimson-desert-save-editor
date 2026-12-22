using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Windows.Controls;

namespace CDSE.App;

public sealed partial class SettingsWindow
{
    [MemberNotNull(nameof(cleanRecentButton), nameof(clearRecentButton))]
    private void AddBackupsPage()
    {
        var backupsPage = Page("settings.nav_backups", "settings.backups_subtitle");
        var savesCard = Card(backupsPage, "settings.saves_group");
        BindCheck(autoSave, "ui.auto_save_folder");
        autoSave.Margin = new(0, 0, 0, 12);
        autoSave.Click += (_, _) =>
        {
            if (autoSave.IsChecked == true) manualSave = saveRoot.Text;
            else saveRoot.Text = manualSave;
            UpdatePaths(); MarkDirty();
        };
        savesCard.Children.Add(autoSave);
        PathRow(savesCard, "ui.save_folder", saveRoot, () => MarkDirty());
        var currentBtn = Ui.Button("ui.use_current_folder", (_, _) =>
        {
            autoSave.IsChecked = false;
            UpdatePaths();
            saveRoot.Text = Path.GetDirectoryName(this.currentFile) ?? "";
            MarkDirty();
        });
        currentBtn.IsEnabled = currentFile is not null;
        Row(savesCard, null, WrapLeft(currentBtn));
        PathRow(savesCard, "ui.additional_save_folder", extraRoot, () => MarkDirty());

        var policyCard = Card(backupsPage, "settings.backup_policy_group");
        backupMode.DisplayMemberPath = nameof(Choice.Label);
        backupMode.SelectionChanged += (_, _) => MarkDirty();
        Row(policyCard, "settings.backup_before_save", backupMode);
        retention.DisplayMemberPath = nameof(Choice.Label);
        retention.SelectionChanged += (_, _) => MarkDirty();
        Row(policyCard, "settings.backup_retention", retention);
        Hint(policyCard, "settings.backup_retention_hint", indent: false);
        BindCheck(mirrorBackups, "settings.mirror_local_backups");
        mirrorBackups.Margin = new(0, 4, 0, 0);
        mirrorBackups.Click += (_, _) => MarkDirty();
        policyCard.Children.Add(mirrorBackups);
        Hint(policyCard, "settings.mirror_local_backups_hint", indent: true);
        var openBackupsBtn = Ui.Button("settings.open_local_backups", (_, _) => OpenFolder(Path.Combine(AppContext.BaseDirectory, "backups")));
        policyCard.Children.Add(WrapLeft(openBackupsBtn));

        var recentCard = Card(backupsPage, "settings.recent_group");
        recentSummary.SetResourceReference(StyleProperty, "SecondaryText");
        recentSummary.Margin = new(0, 0, 0, 12);
        recentCard.Children.Add(recentSummary);
        var recentButtons = new StackPanel { Orientation = Orientation.Horizontal };
        cleanRecentButton = Ui.Button("settings.clean_missing_recent", (_, _) =>
        {
            recentFiles = recentFiles.Where(File.Exists).ToArray();
            UpdateRecentSummary();
            MarkDirty();
        });
        clearRecentButton = Ui.Button("settings.clear_recent", (_, _) =>
        {
            recentFiles = [];
            UpdateRecentSummary();
            MarkDirty();
        });
        recentButtons.Children.Add(cleanRecentButton);
        recentButtons.Children.Add(clearRecentButton);
        recentCard.Children.Add(recentButtons);
    }

    private void EnsureRetention(int value)
    {
        string key = Math.Max(0, value).ToString();
        if (!retention.Items.Cast<Choice>().Any(c => c.Key == key))
            retention.Items.Add(new Choice(key, Tr.Format("settings.retention_count", ("count", value))));
        SelectChoice(retention, key);
    }

    private void UpdateRecentSummary()
    {
        int total = recentFiles.Length;
        int missing = recentFiles.Count(p => !File.Exists(p));
        recentSummary.Text = total == 0 ? Tr.Text("settings.recent_empty")
            : Tr.Format("settings.recent_summary", ("total", total), ("missing", missing));
        cleanRecentButton.IsEnabled = missing > 0;
        clearRecentButton.IsEnabled = total > 0;
    }
}
