using CDSE.Core.Saves;

namespace CDSE.App;

// Quest journal names in the editor's language, game references such as {StaticInfo:Knowledge:…} resolved.
internal static class QuestText
{
    private static QuestCatalog Catalog => QuestCatalog.Shared;
    private static string Text(string name, string nameKo, Dictionary<string, string>? names, string internalName) =>
        GameText.Display(QuestCatalog.Text(Tr.Language, name, nameKo, names, internalName));
    internal static string Quest(uint key) => Catalog.Quests.TryGetValue(key, out var q) ? Text(q.Name, q.NameKo, q.Names, q.InternalName) : key.ToString();
    internal static string Mission(uint key) => Catalog.Missions.TryGetValue(key, out var m) ? Text(m.Name, m.NameKo, m.Names, m.InternalName) : key.ToString();
    internal static string Chapter(QuestChapter chapter) => Text(chapter.Name, chapter.NameKo, chapter.Names, chapter.InternalName);
    internal static string Region(QuestRegion region) => region.Key == 0 ? Tr.Text("quest.other_region") : Text(region.Name, region.NameKo, region.Names, region.InternalName);
    internal static string Section(QuestSection section) => section.Faction == 0 ? Tr.Text("quest.unaffiliated") : Text(section.Name, section.NameKo, section.Names, section.InternalName);
    internal static string Status(QuestStatus status) => Tr.Text(status switch
    {
        QuestStatus.NotStarted => "quest.status_not_started", QuestStatus.Delayed => "quest.status_delayed", QuestStatus.InProgress => "quest.status_in_progress",
        QuestStatus.Paused => "quest.status_paused", QuestStatus.Closed => "quest.status_closed", QuestStatus.Completed => "Completed", _ => "quest.status_unknown"
    });
    internal static string Block(RecoveryBlock block) => Tr.Text(block switch
    {
        RecoveryBlock.Dlc => "quest.block_dlc", RecoveryBlock.DamagedRows => "quest.block_damaged", RecoveryBlock.QuestNotInProgress => "quest.block_quest_not_in_progress",
        RecoveryBlock.QuestNotStarted => "quest.block_quest_not_started", RecoveryBlock.MissionNotInProgress => "quest.block_not_in_progress",
        RecoveryBlock.MissionNotFinished => "quest.block_not_reached", RecoveryBlock.NothingToRollBack => "quest.block_nothing_after",
        RecoveryBlock.QuestAlreadyCompleted => "quest.block_quest_completed", RecoveryBlock.MissionAlreadyCompleted => "quest.block_mission_completed", _ => "quest.select_checkpoint"
    });
}
