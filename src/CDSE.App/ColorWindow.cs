using System.Windows.Controls;
using System.Windows.Media;
using System.Windows;

namespace CDSE.App;

internal sealed class ColorWindow : Window
{
    private readonly TextBox hex;
    public string Color => hex.Text;
    public ColorWindow(string value)
    {
        Ui.Setup(this, "theme.pick", 480, 380); var root = new StackPanel { Margin = new(20) }; Content = root;
        ActionGlyph.SetShow(this, false);
        hex = new TextBox { Text = value, MaxLength = 7, Margin = new(0, 8, 0, 12) }; root.Children.Add(Ui.Text("#RRGGBB")); root.Children.Add(hex);
        var swatch = new Border { Height = 35, Margin = new(0, 0, 0, 12), CornerRadius = new(6), BorderThickness = new(1) };
        swatch.SetResourceReference(BorderBrushProperty, "border");
        root.Children.Add(swatch);
        var sliders = new Slider[3]; bool updating = false;
        for (int i = 0; i < sliders.Length; i++)
        {
            var row = new DockPanel { Margin = new(0, 0, 0, 8) }; row.Children.Add(new TextBlock { Text = new[] { "R", "G", "B" }[i], Width = 30 });
            var slider = sliders[i] = new Slider { Minimum = 0, Maximum = 255, TickFrequency = 1, IsSnapToTickEnabled = true };
            row.Children.Add(slider); root.Children.Add(row);
            slider.ValueChanged += (_, _) => { if (!updating && sliders.All(s => s is not null)) hex.Text = $"#{(int)sliders[0].Value:X2}{(int)sliders[1].Value:X2}{(int)sliders[2].Value:X2}"; };
        }
        void Refresh()
        {
            if (!Appearance.ValidColor(hex.Text)) return;
            var color = (Color)ColorConverter.ConvertFromString(hex.Text);
            swatch.Background = new SolidColorBrush(color); updating = true;
            sliders[0].Value = color.R; sliders[1].Value = color.G; sliders[2].Value = color.B; updating = false;
        }
        hex.TextChanged += (_, _) => Refresh(); Refresh();
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; root.Children.Add(footer);
        footer.Children.Add(Ui.Button("OK", (_, _) => { if (Appearance.ValidColor(hex.Text)) DialogResult = true; }, "AccentButton"));
        var cancel = Ui.Button("Cancel", (_, _) => DialogResult = false); cancel.IsCancel = true; footer.Children.Add(cancel);
    }
}
