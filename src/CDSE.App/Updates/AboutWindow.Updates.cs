using System.Windows.Controls;

namespace CDSE.App;

public sealed partial class AboutWindow
{
    partial void AddStarCard(DockPanel page)
    {
        var card = new StarCard { Margin = new(0, 0, 0, 14) };
        DockPanel.SetDock(card, Dock.Top);
        page.Children.Add(card);
    }
}
