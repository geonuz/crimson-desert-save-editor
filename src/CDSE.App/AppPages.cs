using CDSE.App.Preview;

namespace CDSE.App;

public enum AppPage { Inventory, Repurchase, Equipment, Backups, Skills, Knowledge, Challenges, Fishing, MapPlaces, Companions, Friendship, Database, Pets, Shops, FieldTime, Collection, MapFragments, MapEnvironment, Doctor, House, DyeSharing, Furniture, Pond, Insects, MainQuests, FactionQuests, DressingRoom }
public static class AppPages
{
    public static readonly int Count = Enum.GetValues<AppPage>().Length;
    public static bool HasDressingRoom => PreviewDevice.HasShaders;
    public static readonly (AppPage Page, string Title, string Help)[] All =
    [
        (AppPage.Inventory, "tab.inventory", "inventory"), (AppPage.Repurchase, "tab.repurchase", "repurchase"), (AppPage.Collection, "collection.title", "collection"), (AppPage.Database, "tab.database", "items_db"),
        (AppPage.Equipment, "tab.equipment", "equipment"), (AppPage.Skills, "skills.title", "skills"),
        .. HasDressingRoom ? new[] { (AppPage.DressingRoom, "dressing.title", "dressing") } : [], (AppPage.DyeSharing, "dye.title", "dye"),
        (AppPage.Knowledge, "tab.knowledge", "knowledge"), (AppPage.MainQuests, "quest.main_title", "main_quests"), (AppPage.FactionQuests, "quest.faction_title", "faction_quests"),
        (AppPage.Challenges, "Challenges", "challenges"), (AppPage.Fishing, "tab.fishing", "fishing"),
        (AppPage.MapPlaces, "map.group_places", "maps"), (AppPage.MapFragments, "map.group_fragments", "maps_fragments"), (AppPage.MapEnvironment, "map.group_environment", "maps_environment"),
        (AppPage.Companions, "companion.title", "companions"), (AppPage.Friendship, "npc.title", "npc"),
        (AppPage.Pets, "companion.pets", "pets"), (AppPage.House, "housing.title", "housing"), (AppPage.Shops, "shop.title", "shop"), (AppPage.Furniture, "furniture.title", "furniture"),
        (AppPage.Pond, "pond.title", "pond"), (AppPage.Insects, "insect.title", "insect"),
        (AppPage.FieldTime, "fieldtime.title", "fieldtime"), (AppPage.Doctor, "ui.doctor", "doctor"), (AppPage.Backups, "tab.backup", "backup")
    ];
}
