using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace CDSE.App;

// Built in code, so a build without Updates/ has no trace of them.
public partial class MainWindow
{
    private Button? updateButton;
    private readonly RepositoryBar repository = new() { Margin = new(0, 0, 0, 12) };

    partial void AddUpdateControls(MainViewModel model)
    {
        var check = new MenuItem { Command = model.CheckForUpdateCommand };
        Tr.Bind(check, HeaderedItemsControl.HeaderProperty, "menu.check_update");
        HelpMenu.Items.Insert(HelpMenu.Items.IndexOf(HelpUpdatesSeparator) + 1, check);
        updateButton = new Button { Command = model.InstallUpdateCommand, Style = (Style)FindResource("PrimaryButton"), Margin = new(0, 0, 0, 8) };
        updateButton.SetBinding(VisibilityProperty, new Binding(nameof(MainViewModel.HasUpdate)) { Converter = (IValueConverter)FindResource("BooleanVisibility") });
        NavigationFooter.Children.Insert(0, updateButton);
        RegisterName("UpdateButton", updateButton);
        SettingsButton.Margin = new(0, 0, 0, 8);
        NavigationFooter.Children.Insert(NavigationFooter.Children.IndexOf(SettingsButton) + 1, repository);
        // In a low window the pages come first: with this bar their list would have to scroll.
        void Fit() => Ui.Show(Shell.ActualHeight >= (model.HasUpdate ? 710 : 660), repository);
        Shell.SizeChanged += (_, _) => Fit();
        updateButton.IsVisibleChanged += (_, _) => Fit();
    }

    partial void LabelUpdateButton(bool collapsed)
    {
        repository.Collapse(collapsed);
        if (updateButton is null) return;
        if (collapsed)
        {
            updateButton.Padding = new Thickness(0);
            updateButton.Height = 36;
            var glyph = new ActionGlyph { Kind = "update", Width = 18, Height = 18, Foreground = Appearance.Brush("brand_text") };
            ActionGlyph.SetShow(glyph, true);
            updateButton.Content = glyph;
        }
        else
        {
            updateButton.ClearValue(Control.PaddingProperty);
            updateButton.ClearValue(FrameworkElement.HeightProperty);
            updateButton.Content = Tr.Text("menu.update");
        }
        updateButton.ToolTip = Tr.Text("menu.update");
        System.Windows.Automation.AutomationProperties.SetName(updateButton, Tr.Text("menu.update"));
    }
}
