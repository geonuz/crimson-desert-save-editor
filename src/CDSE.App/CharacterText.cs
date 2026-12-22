using System.Globalization;
using System.IO;
using System.Text.Json;

namespace CDSE.App;

internal sealed record CharacterText(string Name, string Title, string Area, string Service, string InternalName = "")
{
    private static Lazy<Dictionary<uint, CharacterText>> texts = new(Load);
    internal static void Reset() => texts = new(Load);
    internal static CharacterText Get(uint key) => texts.Value.GetValueOrDefault(key) ?? new(Tr.Format("mercenary.unknown", ("character_key", key)), "", "", "");
    // A companion's or NPC's profile is the journal description and picture of the knowledge entry that lists it.
    internal static (string Description, System.Windows.Media.ImageSource? Picture) Profile(uint key) => (Description(key), Picture(key, 280));
    internal static string Description(uint key) => CDSE.Core.Saves.KnowledgeCatalog.Shared.Characters.TryGetValue(key, out uint knowledge)
        ? KnowledgeText.Find(knowledge)?.Description ?? "" : "";
    // The cut-out picture of the game's own lists, one per color, or the journal picture for characters without one.
    internal static System.Windows.Media.ImageSource? Picture(uint key, uint size) =>
        ItemImages.GetCached("characters", $"{key}.webp", size) ??
        (CDSE.Core.Saves.KnowledgeCatalog.Shared.Characters.TryGetValue(key, out uint knowledge)
            ? ItemImages.GetCached("knowledge", $"{knowledge}.webp", size) : null);
    private static Dictionary<uint, CharacterText> Load()
    {
        string root = CatalogFiles.Resources;
        using var names = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "data", "character_names.json")));
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "data", "npc_catalog.json")));
        Dictionary<string, JsonElement> Section(string name) => catalog.RootElement.GetProperty(name).EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
        var npcKeys = Section("characters"); var npcs = Section("npcs");
        return names.RootElement.EnumerateObject().ToDictionary(p => uint.Parse(p.Name, CultureInfo.InvariantCulture), p =>
        {
            string fallback = p.Value.GetProperty("name").GetString() ?? p.Value.GetProperty("internalName").GetString() ?? p.Name;
            string name = Tr.Name("characters", p.Name, fallback);
            string npcKey = npcKeys.TryGetValue(p.Name, out var key) ? key.ToString() : "";
            var npc = npcs.GetValueOrDefault(npcKey);
            // npc_catalog holds Korean and English; Japanese and Russian come from the synced name packs, keyed by NPC.
            string Field(string field, string section)
            {
                string Pick(string language) => npc.ValueKind == JsonValueKind.Object && npc.TryGetProperty(language, out var locale) && locale.TryGetProperty(field, out var v) ? v.GetString() ?? "" : "";
                string english = Pick("en");
                return Tr.Language switch { "ko" => Pick("ko") is { Length: > 0 } ko ? ko : english, "en" => english, _ => Tr.Name(section, npcKey, english) };
            }
            return new CharacterText(name, Field("title", "npc_titles"), Field("areaOrAffiliation", "npc_areas"), Field("service", "npc_services"),
                p.Value.GetProperty("internalName").GetString() ?? "");
        });
    }
}
