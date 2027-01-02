using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using CDSE.App;

namespace CDSE.Tests;

[TestClass]
public sealed class SettingsTests
{
    [TestMethod]
    [TestCategory("Unit")]
    [DoNotParallelize]
    public void EverySettingIsWrittenAndReadBack()
    {
        using var scope = new SettingsScope();
        var settings = new EditorSettings
        {
            Language = "ko", Theme = "custom", FontScale = 1.25, UiScale = 110, CompactMode = true, ShowIcons = false, CustomThemeColors = new() { ["bg"] = "#123456" },
            SaveRoot = @"C:\saves", AdditionalSaveRoot = @"D:\saves", GameInstallPath = @"C:\game", AutoGameFolder = false, RecentSaveFiles = [@"C:\saves\missing.save"],
            UnlockLimits = true, UnlockHousingLimits = true, UnlockQuestRecovery = true, UnlockWorkerLimit = true, UnlockUniqueCompanions = true, UnlockResidentLimits = true,
            UnlockBagLimits = true, BackupBeforeSave = BackupMode.Always, BackupRetention = 20, MirrorLocalBackups = false, Startup = StartupAction.OpenLastSave,
            AutoCheckUpdates = false, AutoSyncGameData = false, Starred = true, WindowWidth = 1400, WindowHeight = 900, WindowMaximized = true, NavigationCollapsed = true
        };
        var defaults = new EditorSettings();
        Assert.AreEqual("", string.Join(", ", typeof(EditorSettings).GetProperties().Where(p => p.CanWrite && Equals(p.GetValue(settings), p.GetValue(defaults))).Select(p => p.Name)),
            "Give a new setting a value here that is not its default, or losing it would not show.");
        SettingsStore.Save(settings);
        var read = SettingsStore.Read(SettingsStore.FilePath);
        CollectionAssert.AreEqual(settings.CustomThemeColors.ToArray(), read.CustomThemeColors.ToArray());
        CollectionAssert.AreEqual(settings.RecentSaveFiles, read.RecentSaveFiles);
        Assert.AreEqual(settings, read with { CustomThemeColors = settings.CustomThemeColors, RecentSaveFiles = settings.RecentSaveFiles });
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void DamagedAndOlderSettingsFallBackToUsableValues()
    {
        using var temp = new TempFolder();
        string path = temp.Named("settings.json");
        EditorSettings Read(string json) { File.WriteAllText(path, json); return SettingsStore.Read(path); }

        Assert.AreEqual(("en", "dark"), (SettingsStore.Read(temp.Named("missing.json")).Language, SettingsStore.Read(temp.Named("missing.json")).Theme));
        Assert.AreEqual("en", Read("not json").Language);
        var nulls = Read("""{"theme":null,"save_root":null,"recent_save_files":[null,"relative.save"],"custom_theme_colors":null}""");
        Assert.AreEqual(("dark", "", 0, 0), (nulls.Theme, nulls.SaveRoot, nulls.RecentSaveFiles.Length, nulls.CustomThemeColors.Count));
        var bounded = Read("""{"ui_scale":900,"font_scale":-1,"backup_retention":-5}""");
        Assert.AreEqual((200, .75, 0), (bounded.UiScale, bounded.FontScale, bounded.BackupRetention));
        Assert.AreEqual("dark", Read("""{"theme":"charcoal_gold"}""").Theme, "A theme that became a preset.");

        // Before Limit Unlock the housing switch unlocked on its own, so it turns the master on; a saved master stays as saved.
        var older = Read("""{"unlock_housing_limits":true}""");
        Assert.IsTrue(older.UnlockLimits && older.HousingLimitsUnlocked);
        Assert.IsFalse(older.QuestRecoveryUnlocked);
        var off = Read("""{"unlock_limits":false,"unlock_housing_limits":true,"unlock_quest_recovery":true}""");
        Assert.IsFalse(off.UnlockLimits);
        Assert.IsTrue(off.UnlockHousingLimits && off.UnlockQuestRecovery, "The master switch keeps each feature's own choice.");
        Assert.IsFalse(off.HousingLimitsUnlocked || off.QuestRecoveryUnlocked || off.AnyLimitUnlocked, "Features stay locked while the master is off.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SavesAreFoundInTheirSlotsAndMissingRecentsStayListed()
    {
        using var temp = new TempFolder();
        string root = temp.Root, slot = Directory.CreateDirectory(temp.Named("account/slot100")).FullName;
        File.WriteAllText(Path.Combine(slot, "save.save"), "save");
        File.WriteAllText(temp.Named("lobby.save"), "excluded");
        Directory.CreateDirectory(temp.Named("backups")); File.WriteAllText(temp.Named("backups/hidden.save"), "excluded");
        var settings = new EditorSettings { SaveRoot = root, AutoGameFolder = false, RecentSaveFiles = [temp.Named("missing.save")] };
        CollectionAssert.AreEqual(new[] { ("Custom", root) }, SaveLocations.Roots(settings).ToArray());
        var rows = SaveLocations.Find(settings);
        CollectionAssert.AreEquivalent(new[] { "save.save", "missing.save" }, rows.Select(r => r.FileName).ToArray(), "No lobby and no backup.");
        Assert.AreEqual("Save Slot 1", rows.Single(r => r.FileName == "save.save").Name);
        Assert.IsTrue(rows.Single(r => r.FileName == "missing.save") is { Category: "manual", Modified: null });
        Assert.IsFalse(SaveLocations.ValidGame(""));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ThemesFollowTheSystemAndEveryPresetCanBeCopied()
    {
        var system = new EditorSettings { Theme = "system" };
        foreach (var (light, theme) in new[] { (true, "light"), (false, "dark") })
        {
            Assert.AreEqual(theme, Appearance.ResolveTheme("system", light));
            Assert.AreEqual(Appearance.Themes[theme].Colors["bg"], Appearance.Palette(system, light)["bg"]);
        }
        foreach (string theme in Appearance.Themes.Keys)
            CollectionAssert.AreEquivalent(Appearance.Palette(new EditorSettings { Theme = theme }).ToArray(), Appearance.PresetPalette(theme).ToArray(), theme);
        string[] keys = [.. Appearance.PresetPalette("dark").Keys.Order()];
        foreach (string preset in Appearance.Presets.Keys)
        {
            var colors = Appearance.PresetPalette(preset);
            CollectionAssert.AreEqual(keys, colors.Keys.Order().ToArray(), preset);
            Assert.AreEqual("", string.Join(", ", colors.Where(c => !Appearance.ValidColor(c.Value)).Select(c => c.Key)), preset);
            CollectionAssert.AreEquivalent(colors.ToArray(), Appearance.Palette(new EditorSettings { Theme = "custom", CustomThemeColors = colors }).ToArray(), "A copy looks like " + preset);
        }
    }

    private static void Click(ButtonBase control) => control.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    private static Button ApplyButton(SettingsWindow window) => TestUi.Find<Button>(window).Single(b => Equals(b.Content, Tr.Text("settings.apply")));

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void LimitSwitchesFollowTheMasterAndApplyKeepsTheWindowOpen()
    {
        TestUi.EnsureApp();
        EditorSettings? applied = null;
        var window = TestUi.Hidden(new SettingsWindow(page: "limits", settings: new EditorSettings { Language = "ko", AutoGameFolder = false }, onApply: s => applied = s));
        window.Show();
        try
        {
            window.UpdateLayout();
            var banner = TestUi.Find<NoticeBox>(window).Single(n => n.IsVisible);
            Assert.IsTrue(banner.Warning, "Editing beyond game limits warns in amber.");
            Assert.AreEqual(Tr.Text("settings.limits_info"), banner.Text);
            CheckBox Check(string key) => TestUi.Find<CheckBox>(window).Single(c => Equals(c.Content, Tr.Text(key)));
            void Turn(CheckBox check) { check.IsChecked = true; Click(check); }
            var master = Check("settings.unlock_limits");
            var switches = new[] { "settings.unlock_housing_limits", "settings.unlock_quest_recovery", "settings.unlock_worker_limit",
                "settings.unlock_unique_companions", "settings.unlock_resident_limits", "settings.unlock_bag_limits" }.Select(Check).ToArray();
            Assert.IsFalse(switches.Any(s => s.IsEnabled), "Feature switches stay off until the master is on.");
            Turn(master);
            Assert.IsTrue(switches.All(s => s.IsEnabled));
            foreach (var feature in switches) Turn(feature);
            var apply = ApplyButton(window);
            Assert.IsTrue(apply.IsEnabled);
            Click(apply);
            Assert.IsTrue(window.IsVisible, "Apply keeps the Settings window open.");
            Assert.IsNotNull(applied);
            Assert.IsTrue(applied.HousingLimitsUnlocked && applied.QuestRecoveryUnlocked && applied.WorkerLimitUnlocked &&
                applied.UniqueCompanionsUnlocked && applied.ResidentLimitsUnlocked && applied.BagLimitsUnlocked);
            Assert.IsFalse(apply.IsEnabled, "Apply disables once current edits are saved.");
        }
        finally { window.Close(); }
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void AThemePreviewsAtOnceAndComesBackUnlessApplied()
    {
        TestUi.EnsureApp();
        using var scope = new SettingsScope(SettingsStore.Current with { Theme = "dark" });
        Appearance.Apply(SettingsStore.Current);
        void Shows(string theme, string message) =>
            Assert.AreEqual(Appearance.Themes[theme].Colors["bg"], ((System.Windows.Media.SolidColorBrush)Appearance.Brush("bg")).Color.ToString().Replace("#FF", "#"), true, message);
        SettingsWindow Open()
        {
            var window = TestUi.Hidden(new SettingsWindow(page: "theme", settings: SettingsStore.Current, onApply: SettingsScope.Apply));
            window.Show(); window.UpdateLayout();
            return window;
        }
        void Choose(SettingsWindow window, string mode) { TestUi.Find<RadioButton>(window).Single(r => r.GroupName == "ThemeMode" && (string)r.Tag == mode).IsChecked = true; window.UpdateLayout(); }

        var window = Open();
        try
        {
            Choose(window, "light");
            Shows("light", "Light previews at once.");
            Assert.AreEqual("dark", SettingsStore.Current.Theme, "A preview saves nothing.");
            Click(ApplyButton(window));
            Assert.AreEqual("light", SettingsStore.Current.Theme);
            Choose(window, "custom");
            var presets = TestUi.Find<ComboBox>(window).Single(c => c.IsVisible && c.Items.Count == Appearance.Presets.Count);
            presets.SelectedIndex = 0;
            window.UpdateLayout();
            TestUi.Capture(window, "settings-custom");
        }
        finally { window.Close(); }
        Shows("light", "Closing without applying puts the applied theme back.");

        window = Open();
        try { Choose(window, "dark"); Shows("dark", "Dark previews at once."); }
        finally { window.Close(); }
        Shows("light", "Cancel reverts the preview.");
        Assert.AreEqual("light", SettingsStore.Current.Theme);
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void TheLimitsBadgeAndEveryPageFollowTheAppliedSettings()
    {
        TestUi.EnsureApp();
        using var scope = new SettingsScope(SettingsStore.Current with { UnlockLimits = true, UnlockHousingLimits = true, UnlockQuestRecovery = true, UnlockWorkerLimit = true,
            UnlockUniqueCompanions = true, UnlockResidentLimits = true, UnlockBagLimits = true });
        Appearance.Apply(SettingsStore.Current);
        using var session = new UiSession();
        var badge = (Button)session.Window.FindName("LimitsBadge");
        Assert.AreEqual(Visibility.Visible, badge.Visibility);
        foreach (string group in new[] { "settings.housing_limits_group", "settings.quest_recovery_group", "settings.worker_limit_group", "settings.unique_companions_group",
            "settings.resident_limits_group", "settings.bag_limits_group" })
            StringAssert.Contains((string)badge.ToolTip, Tr.Text(group));
        Assert.IsTrue(session.Model.QuestRecoveryUnlocked);
        string[] limits = [nameof(MainViewModel.QuestRecoveryUnlocked), nameof(MainViewModel.WorkerLimitUnlocked), nameof(MainViewModel.UniqueCompanionsUnlocked),
            nameof(MainViewModel.ResidentLimitsUnlocked), nameof(MainViewModel.BagLimitsUnlocked)];
        var raised = new List<string>();
        session.Model.PropertyChanged += (_, e) => { if (limits.Contains(e.PropertyName)) raised.Add(e.PropertyName!); };
        session.Model.CurrentPage = AppPage.Backups;
        Assert.IsEmpty(raised, "A page switch leaves the pages that follow the limits alone.");
        SettingsScope.Apply(SettingsStore.Current with { UnlockHousingLimits = false });
        Assert.AreEqual(Visibility.Visible, badge.Visibility);
        Assert.IsFalse(((string)badge.ToolTip).Contains(Tr.Text("settings.housing_limits_group")));
        SettingsScope.Apply(SettingsStore.Current with { UnlockLimits = false });
        Assert.AreEqual(Visibility.Collapsed, badge.Visibility);
        Assert.IsFalse(session.Model.QuestRecoveryUnlocked);
        CollectionAssert.IsSubsetOf(limits, raised, "Applied settings reach every page that follows a limit.");
    }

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
            Click(reset);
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
            Click(auto);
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
            var apply = ApplyButton(window);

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
