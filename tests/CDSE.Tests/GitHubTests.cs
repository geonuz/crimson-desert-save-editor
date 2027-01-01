using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using CDSE.App;

namespace CDSE.Tests;

[TestClass]
public sealed class GitHubTests
{
    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void AStarIsGivenFromHereOrInTheBrowser()
    {
        TestUi.EnsureApp();
        var (old, send, open) = (SettingsStore.Current, GitHub.Send, GitHub.Open);
        int sent = 0, opened = 0;
        bool works = false;
        GitHub.Send = () => { sent++; return Task.FromResult(works); };
        GitHub.Open = _ => opened++;
        var card = new StarCard();
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        try
        {
            SettingsStore.Save(old with { Starred = null });
            Click(card.Bar.PageButton);
            Assert.AreEqual((0, 1, null), (sent, opened, SettingsStore.Current.Starred), "Opening the page asks for nothing.");
            Click(card.Bar.StarButton);
            Assert.AreEqual((1, 2, false), (sent, opened, SettingsStore.Current.Starred), "Without GitHub CLI the browser opens.");
            works = true;
            Click(card.Bar.StarButton);
            Assert.AreEqual((2, 2, true), (sent, opened, SettingsStore.Current.Starred), "With it no browser is needed.");
            Click(card.Bar.StarButton);
            Assert.AreEqual((2, 3), (sent, opened), "A given star is not sent again.");
            Assert.IsTrue(card.Bar.StarButton.IsEnabled);
        }
        finally { (GitHub.Send, GitHub.Open) = (send, open); SettingsStore.Save(old); }
    }

    [STATestMethod]
    [TestCategory("UI")]
    [DoNotParallelize]
    public void TheSidebarNeverScrollsForTheGitHubBar()
    {
        TestUi.EnsureApp();
        var model = new MainViewModel();
        var window = TestUi.Hidden(new MainWindow(model));
        try
        {
            window.Show();
            var bar = TestUi.Find<RepositoryBar>(window).Single();
            var pages = TestUi.Find<ScrollViewer>((ListBox)window.FindName("PrimaryNavigation")).First();
            List<string> scrolled = [];
            foreach (bool update in new[] { false, true })
            {
                model.AvailableUpdate = update ? new(new Version(99, 0, 0), "", "https://example.test/p.zip", new('a', 64)) : null;
                foreach (double width in new[] { 1000, 1300 })
                {
                    window.Width = width;
                    for (double height = 900; height >= 640; height -= 10)
                    {
                        window.Height = height;
                        window.UpdateLayout();
                        if (height == 900) Assert.IsTrue(bar.IsVisible);
                        if (bar.IsVisible && pages.ScrollableHeight > 0) scrolled.Add($"{width}x{height}, update {update}: {pages.ScrollableHeight}");
                    }
                    Assert.IsFalse(bar.IsVisible);
                }
            }
            Assert.IsEmpty(scrolled, string.Join("; ", scrolled));
        }
        finally { window.Close(); }
    }
}
