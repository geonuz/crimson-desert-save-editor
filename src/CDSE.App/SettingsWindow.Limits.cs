using System.Diagnostics.CodeAnalysis;
using System.Windows.Controls;

namespace CDSE.App;

public sealed partial class SettingsWindow
{
    [MemberNotNull(nameof(limitSwitches))]
    private void AddLimitsPage()
    {
        var limitsPage = Page("settings.nav_limits", "settings.limits_subtitle");
        var limitsInfo = new NoticeBox { Banner = true, Warning = true, Margin = new(0, 0, 0, 16) };
        Tr.Bind(limitsInfo, NoticeBox.TextProperty, "settings.limits_info");
        limitsPage.Children.Add(limitsInfo);

        var limitsCard = Card(limitsPage, "settings.limit_mode_group");
        Switch(limitsCard, unlockLimits, "settings.unlock_limits", bottomMargin: 0);
        var divider = new Border { Height = 1, Margin = new(0, 10, 0, 12) };
        divider.SetResourceReference(BackgroundProperty, "border");
        limitsCard.Children.Add(divider);
        var features = new StackPanel();
        var indent = new Border { BorderThickness = new(2, 0, 0, 0), Padding = new(14, 2, 0, 2), Margin = new(2, 0, 0, 0), Child = features };
        indent.SetResourceReference(BorderBrushProperty, "border");
        limitsCard.Children.Add(indent);
        limitSwitches = [(unlockHousing, "settings.unlock_housing_limits"), (unlockQuestRecovery, "settings.unlock_quest_recovery"),
            (unlockWorkerLimit, "settings.unlock_worker_limit"), (unlockUniqueCompanions, "settings.unlock_unique_companions"),
            (unlockResidentLimits, "settings.unlock_resident_limits"), (unlockBagLimits, "settings.unlock_bag_limits")];
        foreach (var (box, key) in limitSwitches) Switch(features, box, key, bottomMargin: box == unlockBagLimits ? 0 : 14);
        foreach (var box in limitSwitches.Select(s => s.Box).Prepend(unlockLimits)) box.Click += (_, _) => { UpdateLimitSwitches(); MarkDirty(); };
    }

    private void UpdateLimitSwitches()
    {
        bool master = unlockLimits.IsChecked == true;
        foreach (var (box, _) in limitSwitches) box.IsEnabled = master;
    }
}
