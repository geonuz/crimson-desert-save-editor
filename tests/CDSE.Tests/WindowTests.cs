using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using CDSE.App;
using CDSE.Core.Saves;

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

    // A button asks its command again only when told to; a command RefreshCommands leaves out keeps the state it first showed.
    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void EveryCommandAsksAgainWhenTheEditorTurnsBusyOrFree()
    {
        TestUi.EnsureApp();
        var model = new MainViewModel();
        // These run whenever asked, so they have nothing to ask again.
        string[] always = ["CheckForUpdateCommand", "InstallUpdateCommand"];
        var commands = typeof(MainViewModel).GetProperties()
            .Where(p => typeof(CommunityToolkit.Mvvm.Input.IRelayCommand).IsAssignableFrom(p.PropertyType) && !always.Contains(p.Name)).ToArray();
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
        window.Show(); window.UpdateLayout();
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
        window.Close();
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
        }
        finally { window.Close(); }
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void OpeningASaveClearsEveryPageItReads()
    {
        // A page read on open but not cleared first would show the previous save's data if reading it fails.
        string source = File.ReadAllText(Path.Combine(Path.GetDirectoryName(TestFiles.Resources)!, "src", "CDSE.App", "MainViewModel.cs"));
        var cleared = System.Text.RegularExpressions.Regex.Match(source, @"if \(resetSelection\) \{ ((?:\w+ = null; )+)\}").Groups[1].Value
            .Split("= null;", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var read = System.Text.RegularExpressions.Regex.Match(source, @"\(((?:\w+, )+\w+)\) =\s*\(pages\.").Groups[1].Value.Split(", ");
        Assert.IsTrue(read.Length > 5, "The page list in ReadPagesAsync was not found.");
        CollectionAssert.AreEquivalent(read, cleared);
    }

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
}
