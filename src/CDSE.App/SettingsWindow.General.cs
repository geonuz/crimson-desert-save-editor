namespace CDSE.App;

public sealed partial class SettingsWindow
{
    private void AddGeneralPage()
    {
        var generalPage = Page("ui.general", "settings.general_subtitle");
        var langCard = Card(generalPage, "settings.language_group");
        foreach (var (code, name) in Tr.Languages) language.Items.Add(new Choice(code, name));
        language.DisplayMemberPath = nameof(Choice.Label);
        language.SelectionChanged += (_, _) => MarkDirty();
        Row(langCard, "ui.language", language);

        var startupCard = Card(generalPage, "settings.startup_group");
        startup.DisplayMemberPath = nameof(Choice.Label);
        startup.SelectionChanged += (_, _) => MarkDirty();
        Row(startupCard, "settings.startup_action", startup);
        Hint(startupCard, "settings.startup_hint", indent: false);
        AddUpdateCard(generalPage);
    }
}
