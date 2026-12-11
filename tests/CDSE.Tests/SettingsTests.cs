using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.App;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class SettingsTests
{
    [TestMethod]
    [TestCategory("Unit")]
    [DoNotParallelize]
    public void SettingsRoundTripAndSaveDiscoveryPreserveFilesAndMissingRecents()
    {
        using var temp = new TempFolder();
        string root = temp.Root;
        string oldPath = SettingsStore.FilePath; var old = SettingsStore.Current;
        try
        {
            string account = Path.Combine(root, "account/slot100"); Directory.CreateDirectory(account);
            File.WriteAllText(Path.Combine(account, "save.save"), "read-only save");
            File.WriteAllText(Path.Combine(root, "lobby.save"), "excluded");
            Directory.CreateDirectory(Path.Combine(root, "backups")); File.WriteAllText(Path.Combine(root, "backups", "hidden.save"), "excluded");
            var settings = new EditorSettings { Language = "ko", SaveRoot = root, AutoGameFolder = false, RecentSaveFiles = [Path.Combine(root, "missing.save")],
                Theme = "custom", FontScale = 1.25, UiScale = 110, CustomThemeColors = new() { ["bg"] = "#123456" } };
            SettingsStore.FilePath = Path.Combine(root, "config.json"); SettingsStore.Save(settings);
            var read = SettingsStore.Read(SettingsStore.FilePath);
            Assert.AreEqual(settings.FontScale, read.FontScale); Assert.AreEqual("#123456", read.CustomThemeColors["bg"]);
            string malformed = Path.Combine(root, "malformed.json");
            File.WriteAllText(malformed, """{"theme":null,"save_root":null,"recent_save_files":[null,"relative.save"],"custom_theme_colors":null}""");
            var defaults = SettingsStore.Read(malformed);
            Assert.AreEqual("dark", defaults.Theme); Assert.AreEqual("", defaults.SaveRoot); Assert.AreEqual(0, defaults.RecentSaveFiles.Length);
            var rows = SaveLocations.Find(read);
            Assert.IsTrue(rows.Any(r => r.Name == "Save Slot 1"));
            Assert.IsFalse(rows.Any(r => r.FileName is "lobby.save" or "hidden.save"));
            Assert.IsTrue(rows.Any(r => r.Category == "manual" && r.Modified is null));
            Assert.AreEqual("read-only save", File.ReadAllText(Path.Combine(account, "save.save")));
        }
        finally
        {
            SettingsStore.Save(old); SettingsStore.FilePath = oldPath;
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    [DoNotParallelize]
    public void NewSettingsRoundTripAndThemeResolutionHandlesSystemAndLegacyPresets()
    {
        using var temp = new TempFolder();
        string oldPath = SettingsStore.FilePath; var old = SettingsStore.Current;
        try
        {
            SettingsStore.FilePath = Path.Combine(temp.Root, "config.json");
            var settings = new EditorSettings
            {
                Theme = "system", UnlockHousingLimits = true, BackupBeforeSave = BackupMode.Always,
                BackupRetention = 20, MirrorLocalBackups = false, Startup = StartupAction.OpenLastSave,
                AutoCheckUpdates = false, AutoSyncGameData = false, WindowWidth = 1400, WindowHeight = 900,
                WindowMaximized = true, NavigationCollapsed = true
            };
            SettingsStore.Save(settings);
            var read = SettingsStore.Read(SettingsStore.FilePath);
            Assert.AreEqual("system", read.Theme);
            Assert.IsTrue(read.UnlockHousingLimits);
            Assert.AreEqual(BackupMode.Always, read.BackupBeforeSave);
            Assert.AreEqual(20, read.BackupRetention);
            Assert.IsFalse(read.MirrorLocalBackups);
            Assert.AreEqual(StartupAction.OpenLastSave, read.Startup);
            Assert.IsFalse(read.AutoCheckUpdates);
            Assert.IsFalse(read.AutoSyncGameData);
            Assert.AreEqual(1400, read.WindowWidth);
            Assert.AreEqual(900, read.WindowHeight);
            Assert.IsTrue(read.WindowMaximized);
            Assert.AreEqual(true, read.NavigationCollapsed);

            // Legacy theme presets fall back to dark, and negative retention clamps to 0.
            string legacy = Path.Combine(temp.Root, "legacy.json");
            File.WriteAllText(legacy, """{"theme":"charcoal_gold","backup_retention":-5}""");
            var migrated = SettingsStore.Read(legacy);
            Assert.AreEqual("dark", migrated.Theme);
            Assert.AreEqual(0, migrated.BackupRetention);

            // System theme resolves to light or dark from the OS preference.
            CollectionAssert.AreEquivalent(new[] { "dark", "light" }, Appearance.Themes.Keys.ToArray());
            Assert.AreEqual("light", Appearance.ResolveTheme("system", systemIsLight: true));
            Assert.AreEqual(Appearance.Themes["light"].Colors["bg"], Appearance.Palette(settings, systemIsLight: true)["bg"]);
            Assert.AreEqual("dark", Appearance.ResolveTheme("system", systemIsLight: false));
            Assert.AreEqual(Appearance.Themes["dark"].Colors["bg"], Appearance.Palette(settings, systemIsLight: false)["bg"]);
        }
        finally
        {
            SettingsStore.Save(old); SettingsStore.FilePath = oldPath;
        }
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void SettingsWindowSwitchesPagesAppliesLiveAndTogglesMainWindowBadge()
    {
        TestUi.EnsureApp();
        var old = SettingsStore.Current;
        try
        {
            EditorSettings? applied = null;
            var initial = old with { Theme = "dark", UnlockHousingLimits = false };
            Appearance.Apply(initial);
            var window = TestUi.Hidden(new SettingsWindow(page: "limits", settings: initial, onApply: s => { applied = s; SettingsStore.Save(s); Appearance.Apply(s); }));
            window.Show();
            try
            {
                window.UpdateLayout();
                Assert.AreEqual(5, window.Navigation.Items.Count);
                Assert.AreEqual(1, window.Navigation.SelectedIndex);

                string[] tabs = ["general", "limits", "backups", "theme", "data"];
                for (int i = 0; i < tabs.Length; i++)
                {
                    window.Navigation.SelectedIndex = i;
                    window.UpdateLayout();
                    TestUi.Capture(window, "settings-dark-" + tabs[i]);
                }

                // Toggle unlock housing limits and apply without closing.
                window.Navigation.SelectedIndex = 1;
                window.UpdateLayout();
                var unlock = TestUi.Find<CheckBox>(window).Single(c => Equals(c.Content, Tr.Text("settings.unlock_housing_limits")));
                unlock.IsChecked = true;
                unlock.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                var apply = TestUi.Find<Button>(window).Single(b => Equals(b.Content, Tr.Text("settings.apply")));
                Assert.IsTrue(apply.IsEnabled);
                apply.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.IsTrue(window.IsVisible, "Apply keeps the Settings window open.");
                Assert.IsNotNull(applied);
                Assert.IsTrue(applied!.UnlockHousingLimits);
                Assert.IsFalse(apply.IsEnabled, "Apply disables once current edits are saved.");

                // Switch to Light mode, apply, and capture the Appearance tab in Light mode too.
                window.Navigation.SelectedIndex = 3;
                window.UpdateLayout();
                var themeCombo = TestUi.Find<ComboBox>(window).First(c => c.Items.Count == 4 && c.Items.Cast<object>().Any(i => i.ToString()!.Contains(Tr.Text("theme.mode_light"))));
                themeCombo.SelectedIndex = 1; // light
                window.UpdateLayout();
                apply.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                window.UpdateLayout();
                TestUi.Capture(window, "settings-light-theme");

                // Select custom theme and verify the custom colors card expands.
                themeCombo.SelectedIndex = 3; // custom
                window.UpdateLayout();
                TestUi.Capture(window, "settings-light-custom");
            }
            finally { window.Close(); }

            // MainWindow status bar badge reflects UnlockHousingLimits without shifting the header.
            using var session = new UiSession();
            var badge = (Button)session.Window.FindName("LimitsBadge");
            Assert.AreEqual(Visibility.Visible, badge.Visibility);
            SettingsStore.Save(SettingsStore.Current with { UnlockHousingLimits = false });
            Appearance.Apply(SettingsStore.Current);
            Assert.AreEqual(Visibility.Collapsed, badge.Visibility);
        }
        finally
        {
            SettingsStore.Save(old);
            Appearance.Apply(old);
        }
    }
}
