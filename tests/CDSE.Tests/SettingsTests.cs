using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
            File.WriteAllText(malformed, """{"ui_scale":900,"font_scale":-1}""");
            var bounded = SettingsStore.Read(malformed);
            Assert.AreEqual((200, .75), (bounded.UiScale, bounded.FontScale));
            Assert.AreEqual("dark", defaults.Theme); Assert.AreEqual("", defaults.SaveRoot); Assert.AreEqual(0, defaults.RecentSaveFiles.Length);
            CollectionAssert.AreEqual(new[] { ("Custom", root) }, SaveLocations.Roots(read).ToArray());
            Assert.IsFalse(SaveLocations.ValidGame(""));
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
                Theme = "system", UnlockLimits = true, UnlockHousingLimits = true, UnlockQuestRecovery = true, BackupBeforeSave = BackupMode.Always,
                BackupRetention = 20, MirrorLocalBackups = false, Startup = StartupAction.OpenLastSave,
                AutoCheckUpdates = false, AutoSyncGameData = false, WindowWidth = 1400, WindowHeight = 900,
                WindowMaximized = true, NavigationCollapsed = true
            };
            SettingsStore.Save(settings);
            var read = SettingsStore.Read(SettingsStore.FilePath);
            Assert.AreEqual("system", read.Theme);
            Assert.IsTrue(read.UnlockLimits && read.HousingLimitsUnlocked && read.QuestRecoveryUnlocked);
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

            // Before Limit Unlock the housing switch unlocked on its own, so it turns the master on; a saved master stays as saved.
            File.WriteAllText(legacy, """{"unlock_housing_limits":true}""");
            migrated = SettingsStore.Read(legacy);
            Assert.IsTrue(migrated.UnlockLimits && migrated.HousingLimitsUnlocked);
            Assert.IsFalse(migrated.QuestRecoveryUnlocked);
            File.WriteAllText(legacy, """{"unlock_limits":false,"unlock_housing_limits":true,"unlock_quest_recovery":true}""");
            migrated = SettingsStore.Read(legacy);
            Assert.IsFalse(migrated.UnlockLimits);
            Assert.IsTrue(migrated.UnlockHousingLimits && migrated.UnlockQuestRecovery, "The master switch keeps each feature's own choice.");
            Assert.IsFalse(migrated.HousingLimitsUnlocked || migrated.QuestRecoveryUnlocked || migrated.AnyLimitUnlocked, "Features stay locked while the master is off.");

            // System theme resolves to light or dark from the OS preference.
            CollectionAssert.AreEquivalent(new[] { "dark", "light" }, Appearance.Themes.Keys.ToArray());
            Assert.AreEqual("light", Appearance.ResolveTheme("system", systemIsLight: true));
            Assert.AreEqual(Appearance.Themes["light"].Colors["bg"], Appearance.Palette(settings, systemIsLight: true)["bg"]);
            Assert.AreEqual("dark", Appearance.ResolveTheme("system", systemIsLight: false));
            Assert.AreEqual(Appearance.Themes["dark"].Colors["bg"], Appearance.Palette(settings, systemIsLight: false)["bg"]);

            // All eight presets stay available to start a custom theme from, and a custom copy of Light is Light, brand marks included.
            CollectionAssert.AreEquivalent(new[] { "dark", "light", "charcoal_gold", "obsidian_blue", "forest_emerald", "royal_purple", "crimson_night", "slate_cyan" },
                Appearance.Presets.Keys.ToArray());
            var light = Appearance.Palette(new EditorSettings { Theme = "light" });
            var copy = Appearance.Palette(new EditorSettings { Theme = "custom", CustomThemeColors = Appearance.PresetPalette("light") });
            foreach (var (key, value) in new Dictionary<string, string> { ["brand"] = "#A61143", ["brand_end"] = "#C81D4E", ["brand_text"] = "#FFFFFF",
                ["hover"] = "#E1E7ED", ["selected"] = "#FBE1E8", ["accent"] = "#22679A" })
            {
                Assert.AreEqual(value, light[key], true, key);
                Assert.AreEqual(value, copy[key], true, "custom " + key);
            }
            CollectionAssert.AreEquivalent(light.ToArray(), copy.ToArray());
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
            var initial = old with { Theme = "dark", UnlockLimits = false, UnlockHousingLimits = false, UnlockQuestRecovery = false };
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

                // The page warns in amber, in one card, with no separate protected-edits card.
                window.Navigation.SelectedIndex = 1;
                window.UpdateLayout();
                var banner = TestUi.Find<NoticeBox>(window).Single(n => n.IsVisible);
                Assert.IsTrue(banner.Warning, "Editing beyond game limits warns in amber.");
                Assert.AreEqual(Tr.Text("settings.limits_info"), banner.Text);
                Assert.IsFalse(TestUi.Find<TextBlock>(window).Any(t => t.Text == Tr.Text("settings.protected_group")));

                // Every feature switch waits for the master; turn it on, then the features, and apply without closing.
                CheckBox Check(string key) => TestUi.Find<CheckBox>(window).Single(c => Equals(c.Content, Tr.Text(key)));
                void Click(CheckBox check) { check.IsChecked = true; check.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
                var master = Check("settings.unlock_limits");
                string[] features = ["settings.unlock_housing_limits", "settings.unlock_quest_recovery", "settings.unlock_worker_limit",
                    "settings.unlock_unique_companions", "settings.unlock_resident_limits", "settings.unlock_bag_limits"];
                var switches = features.Select(Check).ToArray();
                Assert.AreSame(window.FindResource("ToggleSwitch"), master.Style);
                Assert.IsFalse(switches.Any(s => s.IsEnabled), "Feature switches stay off until the master is on.");
                Click(master);
                Assert.IsTrue(switches.All(s => s.IsEnabled));
                foreach (var feature in switches) Click(feature);
                var apply = TestUi.Find<Button>(window).Single(b => Equals(b.Content, Tr.Text("settings.apply")));
                Assert.IsTrue(apply.IsEnabled);
                apply.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.IsTrue(window.IsVisible, "Apply keeps the Settings window open.");
                Assert.IsNotNull(applied);
                Assert.IsTrue(applied!.HousingLimitsUnlocked && applied.QuestRecoveryUnlocked && applied.WorkerLimitUnlocked &&
                    applied.UniqueCompanionsUnlocked && applied.ResidentLimitsUnlocked && applied.BagLimitsUnlocked);
                Assert.IsFalse(apply.IsEnabled, "Apply disables once current edits are saved.");

                // Theme modes are four buttons in one group; Light previews on the whole editor before Apply.
                window.Navigation.SelectedIndex = 3;
                window.UpdateLayout();
                var modes = TestUi.Find<RadioButton>(window).Where(r => r.GroupName == "ThemeMode").ToArray();
                CollectionAssert.AreEqual(new[] { "dark", "light", "system", "custom" }, modes.Select(m => (string)m.Tag).ToArray());
                Assert.IsTrue(modes[0].IsChecked == true);
                Assert.IsFalse(TestUi.Find<Button>(window).Any(b => b.Content is string text &&
                    (text == Tr.Text("theme.copy") || text == Tr.Text("theme.copy_dark") || text == Tr.Text("theme.copy_light"))));
                string lightBg = Appearance.Themes["light"].Colors["bg"];
                modes[1].IsChecked = true;
                window.UpdateLayout();
                Assert.AreEqual(lightBg, ((System.Windows.Media.SolidColorBrush)Appearance.Brush("bg")).Color.ToString().Replace("#FF", "#"), true, "Light previews at once.");
                Assert.AreEqual("dark", SettingsStore.Current.Theme, "A preview saves nothing.");
                Assert.IsTrue(apply.IsEnabled);
                apply.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                window.UpdateLayout();
                Assert.AreEqual("light", SettingsStore.Current.Theme);
                TestUi.Capture(window, "settings-light-theme");

                // Custom opens the colors card, whose preset list holds all eight presets.
                modes[3].IsChecked = true;
                window.UpdateLayout();
                var presets = TestUi.Find<ComboBox>(window).Single(c => c.IsVisible && c.Items.Cast<object>().FirstOrDefault()?.ToString()?.Contains(Appearance.Presets.First().Value.Name) == true);
                Assert.AreEqual(8, presets.Items.Count);
                presets.SelectedIndex = 0;
                window.UpdateLayout();
                TestUi.Capture(window, "settings-light-custom");
            }
            finally { window.Close(); }
            Assert.AreEqual("light", Appearance.Applied.Theme, "Closing without applying puts the applied theme back.");

            // A preview that is cancelled leaves the saved settings and the shown theme as they were.
            var cancelled = TestUi.Hidden(new SettingsWindow(page: "theme", settings: SettingsStore.Current, onApply: s => { SettingsStore.Save(s); Appearance.Apply(s); }));
            cancelled.Show();
            try
            {
                cancelled.UpdateLayout();
                TestUi.Find<RadioButton>(cancelled).Single(r => (string)r.Tag == "dark").IsChecked = true;
                cancelled.UpdateLayout();
                Assert.AreEqual("dark", Appearance.Applied.Theme);
            }
            finally { cancelled.Close(); }
            Assert.AreEqual("light", Appearance.Applied.Theme, "Cancel reverts the preview.");
            Assert.AreEqual("light", SettingsStore.Current.Theme);

            // MainWindow status bar badge names each unlocked feature, and Limit Unlock off hides it with the features' choices kept.
            using var session = new UiSession();
            var badge = (Button)session.Window.FindName("LimitsBadge");
            Assert.AreEqual(Visibility.Visible, badge.Visibility);
            StringAssert.Contains((string)badge.ToolTip, Tr.Text("settings.housing_limits_group"));
            foreach (string group in new[] { "settings.quest_recovery_group", "settings.worker_limit_group", "settings.unique_companions_group",
                "settings.resident_limits_group", "settings.bag_limits_group" })
                StringAssert.Contains((string)badge.ToolTip, Tr.Text(group));
            Assert.IsTrue(session.Model.QuestRecoveryUnlocked);
            string[] limits = [nameof(MainViewModel.QuestRecoveryUnlocked), nameof(MainViewModel.WorkerLimitUnlocked), nameof(MainViewModel.UniqueCompanionsUnlocked),
                nameof(MainViewModel.ResidentLimitsUnlocked), nameof(MainViewModel.BagLimitsUnlocked)];
            var raised = new List<string>();
            session.Model.PropertyChanged += (_, e) => { if (limits.Contains(e.PropertyName)) raised.Add(e.PropertyName!); };
            session.Model.CurrentPage = AppPage.Backups;
            Assert.AreEqual(0, raised.Count, "A page switch leaves the pages that follow the limits alone.");
            SettingsStore.Save(SettingsStore.Current with { UnlockHousingLimits = false });
            Appearance.Apply(SettingsStore.Current);
            Assert.AreEqual(Visibility.Visible, badge.Visibility);
            Assert.IsFalse(((string)badge.ToolTip).Contains(Tr.Text("settings.housing_limits_group")));
            SettingsStore.Save(SettingsStore.Current with { UnlockLimits = false });
            Appearance.Apply(SettingsStore.Current);
            Assert.AreEqual(Visibility.Collapsed, badge.Visibility);
            Assert.IsFalse(session.Model.QuestRecoveryUnlocked);
            CollectionAssert.IsSubsetOf(limits, raised, "Applied settings reach every page that follows a limit.");
        }
        finally
        {
            SettingsStore.Save(old);
            Appearance.Apply(old);
        }
    }

    // General, Backups and Data show the settings they were given and hand back what was changed; nothing is saved by the window.
    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void CancellingLayoutResetKeepsTheOwnerInPlace()
    {
        using var session = new UiSession();
        var owner = session.Window;
        var saved = Appearance.Applied;
        Appearance.Apply(saved with { UiScale = 125 });
        var before = (owner.Left, owner.Top, owner.Width, owner.Height);
        var settings = TestUi.Hidden(new SettingsWindow(page: "theme") { Owner = owner });
        try
        {
            settings.Show();
            settings.UpdateLayout();
            Assert.AreSame(owner, settings.Owner);
            Assert.AreEqual(1.25, ((FrameworkElement)settings.Content).LayoutTransform.Value.M11);
            var reset = TestUi.Find<Button>(settings).Single(b => Equals(b.Content, Tr.Text("settings.reset_layout")));
            reset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        finally { settings.Close(); Appearance.Apply(saved); }
        Assert.AreEqual(before, (owner.Left, owner.Top, owner.Width, owner.Height));
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void SettingsActionsFollowOwnerBusyWithoutLosingPendingChanges()
        => CheckSettingsActions(synced: false);

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void ClearCacheIsAvailableBeforeAndAfterOwnerWorkWithSyncedData()
    {
        string cache = CatalogFiles.Cache;
        Assert.IsFalse(Directory.Exists(cache), "The test output folder holds no synced data.");
        try
        {
            Directory.CreateDirectory(Path.Combine(cache, "data"));
            File.WriteAllText(Path.Combine(cache, "data/item_names.json"), """{"items":[]}""");
            File.WriteAllText(Path.Combine(cache, "data/max_enchant_map.json"), "{}");
            File.WriteAllText(Path.Combine(cache, "manifest.json"), "{}");
            CatalogFiles.Reload();
            CheckSettingsActions(synced: true);
        }
        finally { CatalogFiles.ClearCache(); }
    }

    private static void CheckSettingsActions(bool synced)
    {
        using var session = new UiSession();
        Assert.AreEqual(synced, CatalogFiles.Synced);
        var model = session.Model;
        var open = (Button)session.Window.FindName("SettingsButton");
        var window = TestUi.Hidden(new SettingsWindow(page: "data") { Owner = session.Window });
        try
        {
            window.Show();
            window.UpdateLayout();
            Button Button(string key) => TestUi.Find<Button>(window).Single(b => b.IsVisible && Equals(b.Content, Tr.Text(key)));
            var apply = Button("settings.apply");
            var ok = Button("OK");
            var sync = Button("Sync Items Local");
            var clear = Button("settings.clear_cache");
            var cancel = Button("Cancel");
            Assert.AreEqual(synced, clear.IsEnabled);
            Assert.IsFalse(apply.IsEnabled);
            var auto = TestUi.Find<CheckBox>(window).Single(c => Equals(c.Content, Tr.Text("settings.auto_sync_game_data")));
            auto.IsChecked = !auto.IsChecked;
            auto.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.IsTrue(apply.IsEnabled);

            model.Busy = true;
            Assert.AreEqual((false, false, false, false, false),
                (open.IsEnabled, apply.IsEnabled, ok.IsEnabled, sync.IsEnabled, clear.IsEnabled));
            Assert.IsTrue(cancel.IsEnabled, "An owner task still allows dismissing the settings draft.");
            model.Busy = false;
            Assert.AreEqual((true, true, true, true, synced),
                (open.IsEnabled, apply.IsEnabled, ok.IsEnabled, sync.IsEnabled, clear.IsEnabled));
        }
        finally { model.Busy = false; window.Close(); }
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void SettingsWindowGeneralBackupsAndDataPagesShowAndApplyTheirSettings()
    {
        TestUi.EnsureApp();
        using var temp = new TempFolder();
        string kept = temp.Named("kept.save"), missing = temp.Named("missing.save");
        File.WriteAllBytes(kept, [1]);
        var initial = new EditorSettings
        {
            Language = "ko", Startup = StartupAction.OpenSlots, SaveRoot = temp.Root, BackupBeforeSave = BackupMode.Always, BackupRetention = 7,
            MirrorLocalBackups = true, RecentSaveFiles = [kept, missing], AutoGameFolder = false, GameInstallPath = "", AutoSyncGameData = false
        };
        EditorSettings? applied = null;
        var stored = SettingsStore.Current;
        var window = TestUi.Hidden(new SettingsWindow(page: "general", settings: initial, onApply: s => applied = s));
        window.Show();
        try
        {
            T[] Shown<T>() where T : FrameworkElement { window.UpdateLayout(); return TestUi.Find<T>(window).Where(e => e.IsVisible).ToArray(); }
            Button Button(string key) => Shown<Button>().Single(b => Equals(b.Content, Tr.Text(key)));
            CheckBox Check(string key) => Shown<CheckBox>().Single(c => Equals(c.Content, Tr.Text(key)));
            void Click(ButtonBase control) => control.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var apply = TestUi.Find<Button>(window).Single(b => Equals(b.Content, Tr.Text("settings.apply")));

            Assert.AreEqual(0, window.Navigation.SelectedIndex);
            var general = Shown<ComboBox>();
            Assert.AreEqual(Tr.Languages.Single(l => l.Code == "ko").Name, general[0].Text);
            Assert.AreEqual(Tr.Text("settings.startup_slots"), general[1].Text);
            Assert.IsFalse(apply.IsEnabled, "Showing the settings changes nothing.");
            general[1].SelectedIndex = 0;
            Assert.IsTrue(apply.IsEnabled);

            window.Navigation.SelectedIndex = 2;
            Assert.IsFalse(Check("ui.auto_save_folder").IsChecked == true, "A chosen save folder turns automatic off.");
            var manual = Shown<TextBox>().Single(t => t.Text == temp.Root);
            var detect = Check("ui.auto_save_folder");
            manual.Text = temp.Named("draft");
            detect.IsChecked = true; Click(detect);
            detect.IsChecked = false; Click(detect);
            Assert.AreEqual(temp.Named("draft"), manual.Text);
            manual.Text = temp.Root;
            Assert.IsTrue(Check("settings.mirror_local_backups").IsChecked == true);
            var backups = Shown<ComboBox>();
            Assert.AreEqual(Tr.Text("settings.backup_always"), backups[0].Text);
            Assert.AreEqual(Tr.Format("settings.retention_count", ("count", 7)), backups[1].Text, "A retention outside the presets is kept.");
            Assert.IsTrue(Shown<TextBlock>().Any(t => t.Text == Tr.Format("settings.recent_summary", ("total", 2), ("missing", 1))));
            Click(Button("settings.clean_missing_recent"));
            Assert.IsTrue(Shown<TextBlock>().Any(t => t.Text == Tr.Format("settings.recent_summary", ("total", 1), ("missing", 0))));
            Assert.IsFalse(Button("settings.clean_missing_recent").IsEnabled);

            window.Navigation.SelectedIndex = 4;
            var auto = Check("ui.auto_game_folder");
            Assert.IsFalse(auto.IsChecked == true);
            var texts = Shown<TextBlock>().Select(t => t.Text).ToArray();
            CollectionAssert.Contains(texts, Tr.Text("settings.sync_state_bundled"));
            CollectionAssert.Contains(texts, Tr.Text("settings.dlc_unknown"), "Without a game folder the DLC is unknown.");
            Assert.IsFalse(Button("settings.clear_cache").IsEnabled, "There is no synced data to clear.");
            auto.IsChecked = true; Click(auto);
            string found = SaveLocations.GameFolder(initial with { AutoGameFolder = true });
            Assert.IsTrue(Shown<TextBox>().Any(t => t.Text == found), "Automatic shows the folder it finds.");
            string dlc = found.Length == 0 ? "settings.dlc_unknown" : Directory.Exists(Path.Combine(found, "dlc", "dlc_01")) ? "settings.dlc_detected" : "settings.dlc_not_detected";
            CollectionAssert.Contains(Shown<TextBlock>().Select(t => t.Text).ToArray(), Tr.Text(dlc));

            auto.IsChecked = false; Click(auto);
            Assert.IsTrue(Shown<TextBox>().Any(t => t.IsEnabled && t.Text == ""));
            auto.IsChecked = true; Click(auto);
            Click(apply);
            Assert.IsNotNull(applied);
            Assert.AreEqual((StartupAction.Empty, BackupMode.Always, 7, true), (applied.Startup, applied.BackupBeforeSave, applied.BackupRetention, applied.MirrorLocalBackups));
            Assert.AreEqual((temp.Root, true, ""), (applied.SaveRoot, applied.AutoGameFolder, applied.GameInstallPath));
            CollectionAssert.AreEqual(new[] { kept }, applied.RecentSaveFiles);
            Assert.AreSame(stored, SettingsStore.Current, "The window hands the settings back; the caller saves them.");
        }
        finally { window.Close(); }
    }
}
