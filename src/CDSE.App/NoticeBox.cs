using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace CDSE.App;

/// <summary>Red: the game has to do something first, or the editor does not support it. Blue: it explains, or the editor can do it.</summary>
public sealed class NoticeBox : Border
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(NoticeBox), new PropertyMetadata("", (d, _) => ((NoticeBox)d).Update()));
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(NoticeBox), new PropertyMetadata("", (d, _) => ((NoticeBox)d).Update()));
    public static readonly DependencyProperty InfoProperty = DependencyProperty.Register(nameof(Info), typeof(bool), typeof(NoticeBox), new PropertyMetadata(false, (d, _) => ((NoticeBox)d).Paint()));
    public static readonly DependencyProperty WarningProperty = DependencyProperty.Register(nameof(Warning), typeof(bool), typeof(NoticeBox), new PropertyMetadata(false, (d, _) => ((NoticeBox)d).Paint()));
    public static readonly DependencyProperty BannerProperty = DependencyProperty.Register(nameof(Banner), typeof(bool), typeof(NoticeBox), new PropertyMetadata(false, (d, _) => ((NoticeBox)d).Form()));
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool Info { get => (bool)GetValue(InfoProperty); set => SetValue(InfoProperty, value); }
    /// <summary>Amber: the editor can do it, at the user's own risk.</summary>
    public bool Warning { get => (bool)GetValue(WarningProperty); set => SetValue(WarningProperty, value); }
    public bool Banner { get => (bool)GetValue(BannerProperty); set => SetValue(BannerProperty, value); }
    private readonly TextBlock title = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 4) };
    private readonly TextBlock text = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Rectangle wash = new() { Opacity = 0.12, RadiusX = 5, RadiusY = 5 };
    private readonly ActionGlyph glyph = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly DockPanel body = new();
    public NoticeBox()
    {
        ActionGlyph.SetShow(glyph, true);
        DockPanel.SetDock(glyph, Dock.Left);
        body.Children.Add(glyph);
        body.Children.Add(new StackPanel { Children = { title, text } });
        Child = new Grid { Children = { wash, body } };
        Form();
        Paint();
        Update();
    }
    private void Form()
    {
        CornerRadius = new(Banner ? 4 : 6);
        BorderThickness = Banner ? new(4, 1, 1, 1) : new(1);
        wash.RadiusX = wash.RadiusY = Banner ? 2 : 5;
        body.Margin = Banner ? new(14, 12, 16, 12) : new(10, 8, 10, 8);
        glyph.Width = glyph.Height = Banner ? 20 : 16;
        glyph.Margin = Banner ? new(0, 1, 12, 0) : new(0, 1, 8, 0);
        text.SetResourceReference(TextBlock.FontSizeProperty, Banner ? "BodySize" : "SmallSize");
        title.SetResourceReference(TextBlock.FontSizeProperty, "BodySize");
    }
    public void Show(string text, bool info = false, bool warning = false) { Info = info; Warning = warning; Text = text; }
    private void Paint()
    {
        string color = Warning ? "warning" : Info ? "accent" : "error";
        SetResourceReference(BorderBrushProperty, color);
        wash.SetResourceReference(Shape.FillProperty, color);
        glyph.SetResourceReference(ActionGlyph.ForegroundProperty, color);
        glyph.Kind = Warning ? "status_suspect" : Info ? "status_info" : "status_error";
    }
    private void Update()
    {
        title.Text = Title;
        title.Visibility = string.IsNullOrEmpty(Title) ? Visibility.Collapsed : Visibility.Visible;
        text.Text = Text;
        text.Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
        Visibility = string.IsNullOrEmpty(Title) && string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(this, string.Join(" ", new[] { Title, Text }.Where(s => !string.IsNullOrEmpty(s))));
    }
}
