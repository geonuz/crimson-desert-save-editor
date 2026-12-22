using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.App;
using CDSE.Core.Saves;
using CDSE.Core.Catalogs;

namespace CDSE.Tests;

[TestClass]
public sealed class WindowTests
{
    [TestMethod]
    [TestCategory("Unit")]
    public void SaveListSortsGameVersionsIntoOpenWarnAndRefuse()
    {
        string target = typeof(MainViewModel).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "GameVersion").Value!;
        uint tested = SaveDocument.ParseGameVersion(target);
        Assert.AreEqual(target, SaveDocument.FormatGameVersion(tested));
        Assert.AreEqual("1.14.00", SaveDocument.FormatGameVersion(69120));
        Assert.AreEqual(VersionFit.Match, SlotVersionRow.FitOf(tested));
        Assert.AreEqual(VersionFit.Differs, SlotVersionRow.FitOf(tested + 1), "A newer patch is a warning.");
        Assert.AreEqual(VersionFit.Differs, SlotVersionRow.FitOf(2 << 16), "An older 2.x is a warning.");
        Assert.AreEqual(VersionFit.Differs, SlotVersionRow.FitOf(0), "A save that does not record its version is a warning.");
        Assert.AreEqual(VersionFit.Unsupported, SlotVersionRow.FitOf(69120));
        Assert.AreEqual(VersionFit.Unreadable, SlotVersionRow.FitOf(null));
        using var temp = new TempFolder();
        File.WriteAllBytes(temp.Named("broken.save"), new byte[256]);
        Assert.IsNull(SaveDocument.ReadGameVersion(temp.Named("broken.save")));
        Assert.IsNull(SaveDocument.ReadGameVersion(temp.Named("missing.save")));
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void ASecondDyeCanTakeTheOnlyOwnedCopyWhenNoNewCopyCanBeAdded()
    {
        TestUi.EnsureApp();
        using var temp = new TempFolder();
        var gear = GearCatalog.Shared;
        uint key = gear.Dye.Keys.First(k => !ItemRules.CanAdd(k) && gear.PartsOf(k).Length > 0);
        uint other = gear.Dye.Keys.First(k => k != key && gear.PartsOf(k).Length > 0);
        var model = new MainViewModel(SyntheticSave.Open(temp, (key, 1), (other, 1)));
        var part = new DyePart(gear.PartsOf(key)[0], true, 1, 2, 3, 0, 0, null, false);
        var entry = new DyeEntry(key, "", [part]);
        var invalid = entry with { Parts = [part with { Part = -1 }] };
        var window = TestUi.Hidden(new DyeImportWindow(model, [entry, entry, invalid, new DyeEntry(other, "", [])]));
        try
        {
            var rows = ((DataGrid)window.FindName("Rows")).Items.Cast<DyeImportWindow.Row>().ToArray();
            Assert.IsTrue(rows[0].IsChecked);
            Assert.IsTrue(rows[1].Possible && !rows[1].IsChecked);
            Assert.IsFalse(rows[2].Possible);
            Assert.IsTrue(rows[3].Possible && !rows[3].IsChecked, "Clearing an owned item's dye requires explicit selection.");
            Assert.AreEqual(other, rows[3].Choice?.Item?.Key);
            var item = window.Targets.Single().Item;
            Assert.IsNotNull(item);
            rows[0].IsChecked = false;
            rows[1].Choice = rows[1].Options.Single();
            Assert.AreEqual(item, window.Targets.Single().Item);
        }
        finally { window.Close(); }
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void SlotVersionsRetryLockedFilesAndIgnoreSupersededReads()
    {
        TestUi.EnsureApp();
        using var temp = new TempFolder();
        var old = SettingsStore.Current;
        string config = SettingsStore.FilePath;
        SettingsStore.FilePath = temp.Named("settings.json");
        try
        {
            SettingsStore.Save(new EditorSettings { SaveRoot = temp.Root, AutoGameFolder = false });
            var slots = TestUi.Hidden(new SlotsWindow(new MainViewModel()));
            string file = SyntheticSave.Write(temp);
            SlotVersionRow Row() => slots.Rows.Items.Cast<SlotVersionRow>().Single();
            try
            {
                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    slots.Refresh();
                    TestUi.Pump(() => slots.VersionsRead);
                    Assert.AreEqual(VersionFit.Unreadable, Row().Fit);
                }
                slots.Refresh();
                var previous = (Row(), slots.VersionsRead);
                slots.Refresh();
                TestUi.Pump(() => Task.WhenAll(previous.Item2, slots.VersionsRead));
                Assert.IsFalse(previous.Item1.Read);
                Assert.AreEqual(0u, Row().GameVersion);
                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    slots.Refresh();
                    TestUi.Pump(() => slots.VersionsRead);
                    Assert.AreEqual(0u, Row().GameVersion);
                }
                var timestamp = File.GetLastWriteTimeUtc(file);
                var preview = new SaveDocument.Preview(file);
                byte[] replaced = File.ReadAllBytes(file);
                replaced[128] ^= 1;
                File.WriteAllBytes(file, replaced);
                File.SetLastWriteTimeUtc(file, timestamp);
                slots.Refresh();
                TestUi.Pump(() => slots.VersionsRead);
                Assert.AreEqual(VersionFit.Unreadable, Row().Fit, "Same size and timestamp do not prove the content is unchanged.");
                Assert.ThrowsExactly<IOException>(() => preview.Open());
                File.WriteAllBytes(file, new byte[256]);
                File.SetLastWriteTimeUtc(file, timestamp);
                slots.Refresh();
                TestUi.Pump(() => slots.VersionsRead);
                Assert.AreEqual(VersionFit.Unreadable, Row().Fit, "A replacement of a different size invalidates the version.");
            }
            finally { slots.Close(); }
        }
        finally { SettingsStore.Save(old); SettingsStore.FilePath = config; }
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void DoctorIgnoresOldInspectionsAndRescansAfterHiding()
    {
        TestUi.EnsureApp();
        using var temp = new TempFolder();
        string file = SyntheticSave.Write(temp);
        var old = SettingsStore.Current;
        string config = SettingsStore.FilePath;
        SettingsStore.FilePath = temp.Named("settings.json");
        try
        {
            SettingsStore.Save(new EditorSettings { SaveRoot = temp.Root, AutoGameFolder = false });
            var page = new DoctorPage { DataContext = new MainViewModel() };
            var window = TestUi.Hidden(new Window { Content = page });
            try
            {
                window.Show();
                TestUi.Pump(async () =>
                {
                    var first = page.Scan();
                    Assert.AreSame(first, page.Scan());
                    page.Visibility = Visibility.Collapsed;
                    File.WriteAllText(temp.Named("broken.save"), "bad");
                    page.Visibility = Visibility.Visible;
                    var next = page.Scan();
                    Assert.AreNotSame(first, next);
                    await Task.WhenAll(first, next);
                    Assert.AreEqual(2, page.Slots.Items.Count);
                    var selected = page.Slots.Items.Cast<SlotRow>().Single(r => r.Path == file);
                    await Task.WhenAll(page.Inspect(selected), page.Inspect(null));
                    Assert.AreEqual("", page.View.FilePath);
                    Assert.IsNull(page.View.Status);
                    Assert.IsFalse(page.View.CanRepair || page.View.CanRestore);
                });
            }
            finally { window.Close(); }
        }
        finally { SettingsStore.Save(old); SettingsStore.FilePath = config; }
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void BusyMainWindowRefusesCloseAndAnotherLoad()
    {
        using var session = new UiSession();
        session.Model.Busy = true;
        try
        {
            session.Window.Close();
            Assert.IsTrue(session.Window.IsVisible);
            TestUi.Pump(() => session.Model.LoadFileAsync("missing.save"));
            Assert.IsTrue(session.Model.Busy);
            Assert.IsFalse(session.Model.OpenCommand.CanExecute(null));
        }
        finally { session.Model.Busy = false; }
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void ClockPageFollowsItsModelOnlyWhileLoaded()
    {
        TestUi.EnsureApp();
        var model = new MainViewModel { Clock = FieldClock.FromSeconds(86400) };
        var page = new FieldTimePage { DataContext = model };
        var window = TestUi.Hidden(new Window { Content = page });
        var day = (TextBox)page.FindName("DayInput");
        try
        {
            window.Show();
            string initial = day.Text;
            Assert.IsFalse(string.IsNullOrEmpty(initial));
            day.Text = "999";
            var first = model.Clock;
            model.Clock = null;
            model.Clock = first;
            Assert.AreEqual(initial, day.Text);
            Task Layout() => window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle).Task;
            window.Content = null;
            TestUi.Pump(Layout);
            Assert.IsFalse(page.IsLoaded);
            model.Clock = FieldClock.FromSeconds(172800);
            Assert.AreEqual(initial, day.Text);
            window.Content = page;
            window.UpdateLayout();
            TestUi.Pump(Layout);
            Assert.IsTrue(page.IsLoaded);
            Assert.AreEqual(model.Clock.Days.ToString(), day.Text);
        }
        finally { window.Close(); }
    }

    // A button asks its command again only when told to; a command RefreshCommands leaves out keeps the state it first showed.
    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void EveryCommandAsksAgainWhenTheEditorTurnsBusyOrFree()
    {
        TestUi.EnsureApp();
        var model = new MainViewModel();
        var commands = typeof(MainViewModel).GetProperties()
            .Where(p => typeof(CommunityToolkit.Mvvm.Input.IRelayCommand).IsAssignableFrom(p.PropertyType)).ToArray();
        var asked = new HashSet<string>();
        foreach (var command in commands) ((CommunityToolkit.Mvvm.Input.IRelayCommand)command.GetValue(model)!).CanExecuteChanged += (_, _) => asked.Add(command.Name);
        model.Busy = true; model.Busy = false;
        CollectionAssert.AreEquivalent(commands.Select(c => c.Name).ToArray(), asked.ToArray());
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void RepurchaseSearchListsFittingItemsAndClearsSelectionOnFilter()
    {
        TestUi.EnsureApp();
        var window = TestUi.Hidden(new ItemSearchWindow(ItemTests.Sold(quantity: 2)));
        window.Show();
        try
        {
            window.UpdateLayout();
            var results = (DataGrid)window.FindName("Results");
            var search = (TextBox)window.FindName("SearchBox");
            Assert.IsTrue(results.Items.Count is > 0 and <= 100);
            Assert.IsTrue(results.Items.Cast<ItemSearchWindow.Choice>().All(c => ItemTests.Sold(quantity: 2).CanBecome(c.Key)));
            results.SelectedItem = results.Items[0];
            Assert.IsNotNull(window.SelectedKey);
            search.Text = "unlikely_missing_item_12345";
            Assert.AreEqual(0, results.Items.Count);
            Assert.IsNull(window.SelectedKey);
            Assert.IsFalse(((Button)window.FindName("Accept")).IsEnabled);
            search.Text = "1004316"; // Lumen Sword holds one per stack.
            Assert.AreEqual(0, results.Items.Count);
            search.Text = "1002785";
            Assert.IsTrue(results.Items.Cast<ItemSearchWindow.Choice>().Any(c => c.Key == 1002785));
            TestUi.Capture(window, "search");
        }
        finally { window.Close(); }
    }

    // Every table fits its headers to the language as they change; a closed window must still be freed, table and all.
    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void ClosedWindowWithATableIsFreed()
    {
        TestUi.EnsureApp();
        var closed = OpenAndClose();
        for (int i = 0; i < 5 && closed.IsAlive; i++)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
        Assert.IsFalse(closed.IsAlive);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference OpenAndClose()
    {
        var window = TestUi.Hidden(new ItemSearchWindow(ItemTests.Sold(quantity: 2)));
        window.Show(); window.UpdateLayout(); window.Close();
        return new(window);
    }

    // Clearing a watched table's columns raises Reset (OldItems == null); dropped columns must still be unwatched and freed.
    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void ClearingTableColumnsReleasesWatchedColumns()
    {
        TestUi.EnsureApp();
        var window = TestUi.Hidden(new Window { Width = 400, Height = 300 });
        try
        {
            var dropped = LoadAndClearColumn(window);
            for (int i = 0; i < 5 && dropped.IsAlive; i++)
            {
                var frame = new System.Windows.Threading.DispatcherFrame();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                GC.Collect(); GC.WaitForPendingFinalizers();
            }
            Assert.IsFalse(dropped.IsAlive);
        }
        finally { window.Close(); }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference LoadAndClearColumn(Window window)
    {
        var grid = new DataGrid { AutoGenerateColumns = false };
        Appearance.SetRowNumbers(grid, true);
        var column = new DataGridTextColumn { Header = "Temp" };
        grid.Columns.Add(column);
        window.Content = grid;
        window.Show();
        window.UpdateLayout();
        grid.Columns.Clear();
        return new(column);
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void HiddenPageWaitsForItsModelUntilShown()
    {
        TestUi.EnsureApp();
        var model = new MainViewModel { Clock = FieldClock.FromSeconds(86400) };
        var page = new FieldTimePage { DataContext = model, Visibility = Visibility.Collapsed };
        var window = TestUi.Hidden(new Window { Content = page });
        var day = (TextBox)page.FindName("DayInput");
        void Set(int days) => model.Clock = FieldClock.FromSeconds((ulong)days * 86400);
        try
        {
            window.Show();
            Assert.AreEqual("", day.Text, "A page that starts hidden reads nothing.");
            page.Visibility = Visibility.Visible;
            Assert.AreEqual("1", day.Text);
            Set(2);
            Assert.AreEqual("2", day.Text, "A shown page follows at once.");
            page.Visibility = Visibility.Collapsed;
            Set(3); Set(4);
            Assert.AreEqual("2", day.Text, "A hidden page waits.");
            page.Visibility = Visibility.Visible;
            Assert.AreEqual("4", day.Text, "Showing the page catches up.");
            day.Text = "999";
            page.Visibility = Visibility.Collapsed; page.Visibility = Visibility.Visible;
            Assert.AreEqual("999", day.Text, "With nothing new, showing the page again keeps what was typed.");
        }
        finally { window.Close(); }
    }

    // Startup must not parse the item catalogs until a save opens or the database tab is shown.
    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void MainWindowStartsWithoutLoadingItemCatalog()
    {
        TestUi.EnsureApp();
        ItemCatalog.Reset();
        var model = new MainViewModel();
        var window = TestUi.Hidden(new MainWindow(model));
        window.Show();
        try
        {
            window.UpdateLayout();
            Assert.IsFalse(ItemCatalog.Loaded, "Showing the empty window must leave ItemCatalog unloaded.");
            model.CurrentPage = AppPage.Database;
            window.UpdateLayout();
            var page = (ItemDatabasePage)window.FindName("DatabaseArea");
            Assert.IsTrue(ItemCatalog.Loaded, "Opening the Item Database tab loads ItemCatalog.");
            Assert.IsTrue(page.Rows.Items.Count > 0);

            var navigation = (ListBox)window.FindName("PrimaryNavigation");
            Assert.AreEqual("Inventory", navigation.SelectedValue);
            navigation.SelectedValue = "Equipment";
            Assert.AreEqual(AppPage.Equipment, model.CurrentPage);
            model.ItemPageIndex = -1;
            navigation.SelectedValue = "Inventory";
            Assert.AreEqual(AppPage.Database, model.CurrentPage, "The section remembers the last selected tab.");
        }
        finally { window.Close(); }
    }

    // A page left from the previous save would show next to the new one while its pages are read, and stay if reading fails.
    // A page is what the model shows from a SaveDocument.Read method; each is empty when the view resets, before any is read.
    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void OpeningASaveClearsEveryPageItReads()
    {
        TestUi.EnsureApp();
        using var temp = new TempFolder();
        var model = new MainViewModel();
        var reads = typeof(SaveDocument).GetMethods().Where(m => !m.IsStatic && m.Name.StartsWith("Read", StringComparison.Ordinal)).Select(m => m.ReturnType).ToHashSet();
        var pages = typeof(MainViewModel).GetProperties().Where(p => p.SetMethod is { IsPublic: true } && reads.Contains(p.PropertyType)).ToArray();
        Assert.IsTrue(pages.Length > 10, string.Join(", ", pages.Select(p => p.Name)));
        // What the previous save left, put where the model keeps it so no page reacts to it.
        var stale = pages.ToDictionary(p => p, p => Stale(p.PropertyType));
        foreach (var (page, value) in stale)
            (typeof(MainViewModel).GetField(char.ToLowerInvariant(page.Name[0]) + page.Name[1..], System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new AssertFailedException(page.Name + " keeps its value elsewhere.")).SetValue(model, value);
        string[]? left = null;
        model.ViewReset += () => left ??= pages.Where(p => p.GetValue(model) is not null).Select(p => p.Name).ToArray();

        TestUi.Pump(() => model.LoadFileAsync(SyntheticSave.Write(temp, (SyntheticSave.Stone, 1))));
        Assert.IsTrue(model.HasDocument);
        Assert.IsNotNull(left, "Opening a save resets the view.");
        Assert.AreEqual("", string.Join(", ", left), "Pages still holding the previous save when the view reset.");
        Assert.AreEqual("", string.Join(", ", pages.Where(p => ReferenceEquals(p.GetValue(model), stale[p])).Select(p => p.Name)), "Pages showing the previous save after opening.");
    }
    private static object Stale(Type type) =>
        type.IsArray ? Array.CreateInstance(type.GetElementType()!, 0)
        : type.IsInterface ? Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(type.GetGenericArguments()))!
        : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void TopMenuBarAndCollapsedSettingsGearWorkAndRenderCleanly()
    {
        TestUi.EnsureApp();
        var old = SettingsStore.Current;
        try
        {
            var dark = old with { Theme = "dark", ShowIcons = true, CompactMode = false, NavigationCollapsed = false };
            SettingsStore.Save(dark);
            Appearance.Apply(dark);

            var window = TestUi.Hidden(new MainWindow(new MainViewModel()));
            window.Show();
            try
            {
                window.UpdateLayout();

                var menu = TestUi.Find<Menu>(window).Single();
                var fileMenu = (MenuItem)window.FindName("FileMenu");
                var viewMenu = (MenuItem)window.FindName("ViewMenu");
                var helpMenu = (MenuItem)window.FindName("HelpMenu");
                Assert.AreEqual(3, menu.Items.Count);
                CollectionAssert.AreEqual(new object[] { fileMenu, viewMenu, helpMenu }, menu.Items.Cast<object>().ToArray());
                Assert.IsTrue(viewMenu.Items.Count < 15, "ViewMenu must not list all 24 pages.");
                Assert.IsNull(window.FindName("IconsToggle"));
                // Reload lives on the toolbar and page help in View, so neither repeats in File or Help.
                bool Lists(MenuItem parent, string header) => parent.Items.OfType<MenuItem>().Any(m => Equals(m.Header, header));
                Assert.IsFalse(Lists(fileMenu, "menu.reload") || Lists(fileMenu, Tr.Text("Reload")));
                Assert.IsFalse(Lists(helpMenu, "menu.page_help"));
                Assert.IsNotNull(window.FindName("HelpPanelMenuItem"));

                var titleText = (TextBlock)window.FindName("TitleDocumentText");
                Assert.AreEqual("CDSE", titleText.Text);

                TestUi.Capture(window, "main-dark-expanded");

                var navToggleItem = (MenuItem)window.FindName("NavToggleMenuItem");
                var historyItem = (MenuItem)window.FindName("HistoryMenuItem");
                var helpPanelItem = (MenuItem)window.FindName("HelpPanelMenuItem");
                var showIconsItem = (MenuItem)window.FindName("ShowIconsMenuItem");
                var compactItem = (MenuItem)window.FindName("CompactModeMenuItem");
                var inventoryGrid = (DataGrid)window.FindName("InventoryGrid");

                viewMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
                Assert.IsTrue(navToggleItem.IsChecked);
                Assert.IsFalse(historyItem.IsChecked);
                Assert.IsFalse(helpPanelItem.IsChecked);
                Assert.IsTrue(showIconsItem.IsChecked);
                Assert.IsFalse(compactItem.IsChecked);

                showIconsItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.IsFalse(SettingsStore.Current.ShowIcons);
                Assert.AreEqual(Visibility.Collapsed, inventoryGrid.Columns[0].Visibility);
                var npc = (NpcPage)window.FindName("NpcArea");
                Assert.AreEqual(Visibility.Collapsed, ((DataGrid)npc.FindName("Rows")).Columns[0].Visibility);
                viewMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
                Assert.IsFalse(showIconsItem.IsChecked);

                showIconsItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.IsTrue(SettingsStore.Current.ShowIcons);
                Assert.AreEqual(Visibility.Visible, inventoryGrid.Columns[0].Visibility);

                compactItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.IsTrue(SettingsStore.Current.CompactMode);
                viewMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
                Assert.IsTrue(compactItem.IsChecked);

                compactItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.IsFalse(SettingsStore.Current.CompactMode);

                navToggleItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                window.UpdateLayout();
                var rail = (Border)window.FindName("NavigationRail");
                var settingsBtn = (Button)window.FindName("SettingsButton");
                Assert.AreEqual(68, rail.Width);
                var gear = settingsBtn.Content as ActionGlyph;
                Assert.IsNotNull(gear);
                Assert.AreEqual("settings", gear.Kind);
                Assert.AreEqual(18, gear.ActualWidth, 0.5);
                Assert.AreEqual(18, gear.ActualHeight, 0.5);
                viewMenu.RaiseEvent(new RoutedEventArgs(MenuItem.SubmenuOpenedEvent));
                Assert.IsFalse(navToggleItem.IsChecked);

                TestUi.Capture(window, "main-dark-collapsed");

                navToggleItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                window.UpdateLayout();
                Assert.IsTrue(rail.Width >= 212);
                Assert.AreEqual(Tr.Text("Settings"), settingsBtn.Content);

                var light = SettingsStore.Current with { Theme = "light" };
                SettingsStore.Save(light);
                Appearance.Apply(light);
                window.UpdateLayout();
                TestUi.Capture(window, "main-light-expanded");
            }
            finally { window.Close(); }
        }
        finally
        {
            SettingsStore.Save(old);
            Appearance.Apply(old);
        }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void AboutLicensesListCdseFirstAndLeaveTheIndexOut()
    {
        using var temp = new TempFolder();
        File.WriteAllText(Path.Combine(temp.Root, "LICENSE"), "MIT");
        File.WriteAllText(Path.Combine(temp.Root, "LICENSES.md"), "index");
        File.WriteAllText(Path.Combine(temp.Root, "Rajdhani-OFL.txt"), "ofl");
        File.WriteAllText(Path.Combine(temp.Root, "crimson-rs-MIT.txt"), "mit");
        File.WriteAllText(Path.Combine(temp.Root, "Zeta.txt"), "other");
        var licenses = AboutWindow.Licenses(temp.Root);
        CollectionAssert.AreEqual(new[] { "CDSE (MIT)", "crimson-rs (MIT)", "Rajdhani (SIL OFL 1.1)", "Zeta" }, licenses.Select(l => l.Label).ToArray());
        Assert.AreEqual(Path.Combine(temp.Root, "LICENSE"), licenses[0].FullPath);
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void AboutWindowShowsBrandCreditsAndMonospacedLicenses()
    {
        TestUi.EnsureApp();
        var window = TestUi.Hidden(new AboutWindow());
        window.Show();
        try
        {
            window.UpdateLayout();
            var texts = TestUi.Find<TextBlock>(window).Select(t => t.Text).ToArray();
            CollectionAssert.Contains(texts, "CDSE");
            CollectionAssert.Contains(texts, "Crimson Desert Save Editor");
            Assert.IsTrue(texts.Any(t => t.StartsWith("v", StringComparison.Ordinal) && char.IsDigit(t.ElementAtOrDefault(1))), "The header shows the version.");
            foreach (string removed in new[] { "jacobdyoung20-tech", "LukeFZ", "Tooltip" })
                Assert.IsFalse(Tr.Text("about.credits").Contains(removed), removed);
            TestUi.Capture(window, "about-credits");

            var tabs = TestUi.Find<TabControl>(window).Single();
            tabs.SelectedIndex = 1;
            window.UpdateLayout();
            var selector = TestUi.Find<ComboBox>(window).Single();
            var first = (AboutWindow.LicenseEntry)selector.Items[0];
            Assert.AreEqual("CDSE (MIT)", first.Label);
            Assert.IsFalse(selector.Items.Cast<AboutWindow.LicenseEntry>().Any(l => l.FullPath.EndsWith("LICENSES.md", StringComparison.OrdinalIgnoreCase)));
            var notice = TestUi.Find<TextBox>(window).Single();
            Assert.AreEqual("Consolas", notice.FontFamily.Source);
            Assert.IsTrue(notice.IsReadOnly);
            Assert.IsTrue(notice.Text.Length > 0);
            TestUi.Capture(window, "about-licenses");
        }
        finally { window.Close(); }
    }
}
