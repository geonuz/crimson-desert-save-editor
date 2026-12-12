using System.Globalization;
using System.Text.Json.Nodes;

using CDSE.Core.Catalogs;

namespace CDSE.Tools;

public static class CharacterCatalogBuilder
{
    private const uint NameMember = 0x30, CompanionMember = 0x32, TitleMember = 226;
    private const int NpcStoreOffset = 14, CharacterNpcOffset = 216, CharacterCompanionTypeOffset = 220;
    private const int ResidentItemOffset = 120, ItemCountsTowardLimitOffset = 14, CharacterRepeatsOffset = 21;
    private const uint CampCostumeStore = 6700, CampTailor = 1000351;
    private static readonly (string Field, uint Member, string Section)[] NpcLabels =
        [("title", TitleMember, "npc_titles"), ("service", 228, "npc_services"), ("areaOrAffiliation", 229, "npc_areas")];

    public static Dictionary<string, JsonNode> Build(ClientSource source, Func<string, JsonNode> load)
    {
        var characters = ClientTables.Records(source.Tables("characterinfo"));
        var npcs = ClientTables.Records(source.Tables("npcinfo"));
        var types = ClientTables.Records16(source.Tables("mercenaryinfo"), 1);
        var names = ClientMetadata.Languages.ToDictionary(p => p.Key, p => source.Strings(p.Value.Name, "character"));
        var labels = ClientMetadata.Languages.ToDictionary(p => p.Key, p => source.Strings(p.Value.Name, "npc"));

        var nameRows = new JsonObject(); var companions = new JsonObject(); var links = new JsonObject();
        foreach (var (key, record) in characters)
        {
            if (ClientTables.Anchor(record, 3, NameMember, key) < 0) throw new InvalidDataException("Unsupported character-name reference.");
            string label = (((ulong)key << 32) | NameMember).ToString(CultureInfo.InvariantCulture);
            nameRows[key.ToString(CultureInfo.InvariantCulture)] = new JsonObject { ["name"] = names["en"].GetValueOrDefault(label, ""), ["internalName"] = record.Name, ["stringKey"] = label };
            var span = record.Bytes.Span;
            uint npc = BitConverter.ToUInt32(span[(record.Prefix + CharacterNpcOffset)..]);
            int type = ClientTables.Anchor(record, 3, CompanionMember, key) >= 0 ? span[record.Prefix + CharacterCompanionTypeOffset] : -1;
            if (npc != 0 && !npcs.ContainsKey(npc)) throw new InvalidDataException("Unresolved character NPC link.");
            if (npc != 0) links[key.ToString(CultureInfo.InvariantCulture)] = npc;
            if (type >= 0 && types.ContainsKey((uint)type)) companions[key.ToString(CultureInfo.InvariantCulture)] = type;
        }

        var items = ClientTables.Records(source.Tables("iteminfo"));
        var single = new JsonArray(companions.Select(p => uint.Parse(p.Key, CultureInfo.InvariantCulture)).Where(k => characters[k].Bytes.Span[characters[k].Prefix + CharacterRepeatsOffset] == 0)
            .Order().Select(k => (JsonNode)k).ToArray());
        var residents = new JsonObject(); var taken = new HashSet<uint>();
        foreach (var (key, type) in companions.Select(p => (uint.Parse(p.Key, CultureInfo.InvariantCulture), (int)p.Value!)).Where(p => p.Item2 is 69 or 84).OrderBy(p => p.Item1))
        {
            var record = characters[key];
            uint item = BitConverter.ToUInt32(record.Bytes.Span[(record.Prefix + ResidentItemOffset)..]);
            if (item == 0) continue;
            var found = items.TryGetValue(item, out var itemRecord) ? itemRecord : throw new InvalidDataException($"Fish or insect {key} names unknown item {item}.");
            byte counts = found.Bytes.Span[found.Prefix + ItemCountsTowardLimitOffset];
            if (counts > 1) throw new InvalidDataException($"Unexpected pond flag {counts} on item {item}.");
            if (!taken.Add(item)) continue;
            residents[key.ToString(CultureInfo.InvariantCulture)] = new JsonObject { ["item"] = item, ["unique"] = counts == 0 };
        }

        var knowledge = KnowledgeCatalogBuilder.Records(source, KnowledgeCatalogBuilder.Groups(source).Keys.ToHashSet()).Values;
        var skillKnowledge = knowledge.Where(k => k.Internal.StartsWith("Knowledge_Skill_", StringComparison.Ordinal) && k.Skill != 0).GroupBy(k => k.Skill).ToDictionary(g => g.Key, g => g.Min(k => k.Key));
        var skills = new JsonObject();
        foreach (var key in companions.Where(p => (int)p.Value! is >= 70 and <= 74).Select(p => uint.Parse(p.Key, CultureInfo.InvariantCulture)).Order())
            if (WorkSkills(characters[key], skillKnowledge) is { Count: > 0 } found) skills[key.ToString(CultureInfo.InvariantCulture)] = new JsonArray(found.Select(k => (JsonNode)k).ToArray());

        string Label(string code, uint key, uint member) => ClientTables.Anchor(npcs[key], 14, member, key) >= 0 ? labels[code].GetValueOrDefault((((ulong)key << 32) | member).ToString(CultureInfo.InvariantCulture), "") : "";
        JsonObject Fields(string code, uint key) => new(NpcLabels.Select(l => KeyValuePair.Create<string, JsonNode?>(l.Field, Label(code, key, l.Member))));
        var npcRows = new JsonObject();
        foreach (uint key in npcs.Keys) npcRows[key.ToString(CultureInfo.InvariantCulture)] = new JsonObject { ["ko"] = Fields("ko", key), ["en"] = Fields("en", key) };

        var stores = ClientTables.Records16(source.Tables("storeinfo"));
        var sellers = npcs.Keys.Order().GroupBy(k => (uint)BitConverter.ToUInt16(npcs[k].Bytes.Span[(npcs[k].Prefix + NpcStoreOffset)..])).Where(g => g.Key != 0).ToDictionary(g => g.Key, g => g.ToArray());
        if (sellers.Keys.Any(k => !stores.ContainsKey(k))) throw new InvalidDataException("Unresolved NPC store link.");
        sellers[CampCostumeStore] = [CampTailor];
        string StoreName(string code, uint[] owners) => owners.Select(n => Label(code, n, TitleMember)).Where(t => t.Length > 0).GroupBy(t => t).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? "";
        var storeNames = load("data/store_names.json").AsObject();
        foreach (var (store, owners) in sellers.OrderBy(p => p.Key))
            if (StoreName("en", owners) is { Length: > 0 } name) storeNames[store.ToString(CultureInfo.InvariantCulture)] = name;

        var digests = source.Digests();
        var outputs = new Dictionary<string, JsonNode>
        {
            ["data/character_names.json"] = nameRows,
            ["data/companion_types.json"] = new JsonObject
            {
                ["sourceSha256"] = digests.DeepClone(), ["characters"] = companions, ["skills"] = skills, ["residents"] = residents, ["single"] = single,
                ["types"] = new JsonObject(types.Select(t => KeyValuePair.Create<string, JsonNode?>(t.Key.ToString(CultureInfo.InvariantCulture), t.Value.Name))),
                ["method"] = "Owned CharacterInfo localization reference 0x32; MercenaryInfo key at +220. Unresolved keys omitted. Residents: fish and insects with a catch item (CharacterInfo +120), one per item, unique when the item's byte 14 is 0. Single: companions whose CharacterInfo byte 21 is 0, of which the game has one."
            },
            ["data/npc_catalog.json"] = new JsonObject { ["sourceSha256"] = digests.DeepClone(), ["characters"] = links, ["npcs"] = npcRows },
            ["data/store_names.json"] = storeNames
        };
        foreach (string code in ClientMetadata.Translated)
        {
            var pack = load($"locale/names_{code}.json").AsObject();
            pack["characters"] = new JsonObject(characters.Keys.Select(k => (k, Text: names[code].GetValueOrDefault((((ulong)k << 32) | NameMember).ToString(CultureInfo.InvariantCulture), "")))
                .Where(p => p.Text.Length > 0).Select(p => KeyValuePair.Create<string, JsonNode?>(p.k.ToString(CultureInfo.InvariantCulture), p.Text)));
            pack["stores"] = new JsonObject(sellers.OrderBy(p => p.Key).Select(p => (p.Key, Text: StoreName(code, p.Value)))
                .Where(p => p.Text.Length > 0).Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key.ToString(CultureInfo.InvariantCulture), p.Text)));
            foreach (var (_, member, section) in NpcLabels.Where(l => pack[l.Section] is not null))
                pack[section] = new JsonObject(npcs.Keys.Select(k => (k, Text: Label(code, k, member)))
                    .Where(p => p.Text.Length > 0).Select(p => KeyValuePair.Create<string, JsonNode?>(p.k.ToString(CultureInfo.InvariantCulture), p.Text)));
            outputs[$"locale/names_{code}.json"] = pack;
        }
        return outputs;
    }

    private static List<uint> WorkSkills(ClientRecord record, Dictionary<uint, uint> skillKnowledge)
    {
        var span = record.Bytes.Span; var found = new List<uint>();
        for (int i = record.Prefix; i + 8 <= span.Length; i++)
        {
            uint count = BitConverter.ToUInt32(span[i..]);
            if (count is 0 or > 8 || i + 4 + count * 4 > span.Length) continue;
            int end = i + 4 + (int)count * 4; bool all = true;
            for (int j = i + 4; all && j < end; j += 4) all = skillKnowledge.ContainsKey(BitConverter.ToUInt32(span[j..]));
            if (!all) continue;
            for (int j = i + 4; j < end; j += 4) found.Add(skillKnowledge[BitConverter.ToUInt32(span[j..])]);
            i = end - 1;
        }
        return found;
    }
}
