using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using CDSE.Core.Catalogs;

namespace CDSE.Tools;

// Port of the Python skills catalog builder: the knowledge of the three skill trees, what each level grants, and the
// record and description of the ones learned by watching, including DLC tables.
public static partial class SkillCatalogBuilder
{
    private static readonly uint[] Conditions = [1008767, 1008768, 1008769, 1008770];
    private static readonly (int Owner, uint Key)[] Trees = [(0, 50), (1, 51), (2, 52)];

    [GeneratedRegex(@"\{Staticinfo:Knowledge:([^}]+)\}", RegexOptions.IgnoreCase)]
    private static partial Regex KnowledgeLink();
    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex Break();
    [GeneratedRegex(@"<[^>]+>|\{[^}]+\}")]
    private static partial Regex Markup();
    [GeneratedRegex(@"\{Key:Key_([^}]+)\}")]
    private static partial Regex KeyPrompt();
    [GeneratedRegex(@"(?<=[a-z])(?=[A-Z])")]
    private static partial Regex WordBreak();

    [GeneratedRegex(@"<Input Name=""Key_(\w+)""(?:[^>/]|/(?!>))*>(.*?)</>", RegexOptions.Singleline)]
    private static partial Regex InputBlock();
    [GeneratedRegex(@"<KeyboardMouse\b[^>]*\bKey=""([^""]+)""")]
    private static partial Regex KeyboardKey();
    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex XmlComment();

    // Default PC keys of ui/inputmap.xml by action (Skill_17 -> "f mouseR"); the first keyboard binding is the primary one.
    // Names are matched without underscores: descriptions write Key_FocusMabongpa for the map's Key_Focus_Mabongpa.
    internal static Dictionary<string, string> KeyBindings(string inputMap)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match input in InputBlock().Matches(XmlComment().Replace(inputMap, "")))
            if (KeyboardKey().Match(input.Groups[2].Value) is { Success: true } key) result.TryAdd(input.Groups[1].Value.Replace("_", ""), key.Groups[1].Value);
        return result;
    }
    private static readonly Dictionary<string, Dictionary<string, string>> MouseNames = new()
    {
        ["en"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mouseL"] = "Left Click", ["mouseR"] = "Right Click", ["mouseM"] = "Middle Click",
            ["mouseX1"] = "Mouse 4", ["mouseX2"] = "Mouse 5", ["mouseWheel"] = "Mouse Wheel"
        },
        ["ko"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mouseL"] = "좌클릭", ["mouseR"] = "우클릭", ["mouseM"] = "휠 클릭",
            ["mouseX1"] = "마우스 4", ["mouseX2"] = "마우스 5", ["mouseWheel"] = "마우스 휠"
        },
        ["ja"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mouseL"] = "左クリック", ["mouseR"] = "右クリック", ["mouseM"] = "ホイールクリック",
            ["mouseX1"] = "マウス4", ["mouseX2"] = "マウス5", ["mouseWheel"] = "マウスホイール"
        },
        ["ru"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mouseL"] = "ЛКМ", ["mouseR"] = "ПКМ", ["mouseM"] = "СКМ",
            ["mouseX1"] = "Мышь 4", ["mouseX2"] = "Мышь 5", ["mouseWheel"] = "Колесо мыши"
        },
        ["fr"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mouseL"] = "Clic gauche", ["mouseR"] = "Clic droit", ["mouseM"] = "Clic molette",
            ["mouseX1"] = "Souris 4", ["mouseX2"] = "Souris 5", ["mouseWheel"] = "Molette"
        },
        ["de"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mouseL"] = "Linksklick", ["mouseR"] = "Rechtsklick", ["mouseM"] = "Mittelklick",
            ["mouseX1"] = "Maus 4", ["mouseX2"] = "Maus 5", ["mouseWheel"] = "Mausrad"
        },
        ["es"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mouseL"] = "Clic izquierdo", ["mouseR"] = "Clic derecho", ["mouseM"] = "Clic central",
            ["mouseX1"] = "Ratón 4", ["mouseX2"] = "Ratón 5", ["mouseWheel"] = "Rueda del ratón"
        },
        ["pt"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["mouseL"] = "Clique esquerdo", ["mouseR"] = "Clique direito", ["mouseM"] = "Clique do meio",
            ["mouseX1"] = "Mouse 4", ["mouseX2"] = "Mouse 5", ["mouseWheel"] = "Roda do mouse"
        },
    };
    private static readonly Dictionary<string, string> CommonKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lshift"] = "Shift", ["caps"] = "Caps Lock", ["escape"] = "Esc"
    };
    private static string KeyName(string key, string language)
    {
        if (CommonKeys.TryGetValue(key, out var common)) return common;
        var mouse = MouseNames.GetValueOrDefault(language, MouseNames["en"]);
        if (mouse.TryGetValue(key, out var label)) return label;
        return key.Length == 1 || key[0] == 'f' && key[1..].All(char.IsAsciiDigit) ? key.ToUpperInvariant() : char.ToUpperInvariant(key[0]) + key[1..];
    }

    // The game draws the bound key here; show the default PC keys ({Key:Key_Skill_17} -> [F + Right Click]),
    // or name the action when the map has no keyboard binding (Key_BlackWolfSeal -> [Black Wolf Seal]).
    internal static string KeyLabels(string text, IReadOnlyDictionary<string, string> bindings, string language) => KeyPrompt().Replace(text,
        m => "[" + (bindings.TryGetValue(m.Groups[1].Value.Replace("_", ""), out string? keys)
            ? string.Join(" + ", keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(k => KeyName(k, language)))
            : WordBreak().Replace(m.Groups[1].Value.Replace("NorAttack", "NormalAttack"), " ").Replace('_', ' ')) + "]");

    private static string Reference(ClientReader r)
    {
        byte category = r.U8(); uint member = r.U32(), owner = r.U32(); string value = r.Text();
        if (!(category == 9 && value == (((ulong)owner << 32) | member).ToString(CultureInfo.InvariantCulture)) && (category, member, owner, value) != (0, 0u, 0u, ""))
            throw new InvalidDataException("Unsupported skill string reference.");
        return value;
    }
    private static JsonArray Pairs(ClientReader r, bool wide = false)
        => new(Enumerable.Range(0, r.Count(256)).Select(_ => (JsonNode)new JsonArray(r.U32(), wide ? r.U64() : r.U32())).ToArray());

    // What the editor needs: the grants of every level, and for a skill learned by watching it the record that writes and
    // its level 1 description. Every route is still read so that a changed layout fails here.
    private static JsonObject Definition(KnowledgeCatalogBuilder.Knowledge k)
    {
        var r = new ClientReader(k.Record.Bytes, k.LevelStart); var grants = new JsonArray(); var watch = new List<(int Level, byte Mode, bool Free)>();
        string description = "";
        for (int level = 1; level <= k.Levels; level++)
        {
            if (r.U32() != level || r.Take(34).ContainsAnyExcept((byte)0)) throw new InvalidDataException("Unsupported skill level header.");
            r.U32();  // icon
            if (r.Count() != 0) throw new InvalidDataException("Unsupported skill level flags.");
            int count = r.Count(2);
            if (count == 0) throw new InvalidDataException("Unsupported skill learning routes.");
            for (int i = 0; i < count; i++)
            {
                for (int c = r.Count(); c > 0; c--)
                {
                    if (!Conditions.Contains(r.U32())) throw new InvalidDataException("Unreviewed skill condition.");
                    Reference(r);
                }
                JsonArray items = Pairs(r, true), requires = Pairs(r), unlocks = Pairs(r);
                r.U32(); byte mode = r.U8(), flag = r.U8();  // sequencer, mode, flag
                if (r.U32() != 1 || r.Count() != 0 || mode is not (0 or 1 or 2 or 3 or 5) || flag > 1) throw new InvalidDataException("Unsupported skill learning rule.");
                r.Take(4);  // UI hint hash; not a save key.
                // Mode 1 is watching a monster or boss in combat, 2 a demonstration in a region.
                if (mode is 1 or 2) watch.Add((level, mode, items.Count + requires.Count + unlocks.Count == 0));
            }
            grants.Add(Pairs(r));
            int variants = r.Count(8);
            if (variants == 0) throw new InvalidDataException("Unsupported skill description variants.");
            for (int i = 0; i < variants; i++) { Reference(r); Reference(r); Reference(r); r.Take(12); }
            Reference(r); string text = Reference(r);  // title, description
            if (level == 1) description = text;
        }
        // Enhanced skills add dependencies (Enlightenment) to every route in a [0][pairs] tail; fixed fields follow.
        if (r.U32() != 0) throw new InvalidDataException("Unsupported skill definition tail.");
        var extra = Pairs(r);
        if (r.Remaining != 12) throw new InvalidDataException("Unsupported skill definition tail.");
        // Watching teaches level 1 and costs and requires nothing; the editor relies on that.
        if (watch.Count > 1 || watch.Any(w => w.Level != 1 || !w.Free) || watch.Count == 1 && extra.Count > 0)
            throw new InvalidDataException("Unsupported skill observation route.");
        // Localized after every definition is read, like the Python builder; dropped for skills not learned by watching.
        var definition = new JsonObject { ["key"] = k.Key, ["skill"] = k.Skill, ["default"] = k.Default, ["grants"] = grants, ["description"] = description };
        if (watch.Count == 1) definition["observe"] = Observed(watch[0].Mode == 2);
        return definition;
    }
    // The record the game writes for watching: FollowManualLockOn for a demonstration in a region (Wind Arrow, Pull Up),
    // FollowComplete for a monster or boss in combat (Drop Kick, Gale Slash).
    private static uint Observed(bool region) => (uint)(region ? Core.Saves.LearnFrom.FollowManualLockOn : Core.Saves.LearnFrom.FollowComplete);

    // The skills a tree shows; the layout is read in full so that a changed one fails here.
    private static List<uint> Tree(uint key, ClientRecord record)
    {
        var r = new ClientReader(record.Bytes, record.Prefix);
        r.Take(32); r.Reference(25, 402, key);
        for (int i = r.Count(); i > 0; i--) { r.Take(12); r.SkipText(); }
        var skills = new List<uint>(); var ids = new HashSet<uint>(); var guides = new List<(uint Node, uint Parent)>();
        for (int i = r.Count(); i > 0; i--)
        {
            uint id = r.U32(), skill = r.U32(); r.Take(24);
            r.Take(8); r.Take(4); r.Array(4);  // position
            for (int g = r.Count(); g > 0; g--)
            {
                guides.Add((id, r.U32()));
                for (int p = r.Count(); p > 0; p--) r.Take(8);
            }
            r.Array32(); r.Take(1); r.Array(4);
            r.Take(16); r.Take(4);  // color
            if (!ids.Add(id)) throw new InvalidDataException("Duplicate skill tree node.");
            skills.Add(skill);
        }
        r.Take(4); r.Array(4); r.Take(16);
        // The Kliff layout keeps one guide to a removed visual node.
        (uint, uint)[] dangling = guides.Where(g => !ids.Contains(g.Parent)).ToArray(), expected = key == 50 ? [(1650, 850)] : [];
        if (r.Remaining != 0 || !dangling.SequenceEqual(expected)) throw new InvalidDataException("Invalid skill tree layout.");
        return skills;
    }

    private static string FormatDescription(string text, string language, IReadOnlyDictionary<string, string> bindings,
        Func<string, string?> knowledgeName)
    {
        text = KnowledgeLink().Replace(text, m =>
        {
            string[] link = m.Groups[1].Value.Split('#', 2);
            return knowledgeName(link[0]) ?? link[^1];
        });
        return Markup().Replace(Break().Replace(KeyLabels(text, bindings, language), "\n"), "").Trim();
    }

    // The shipped descriptions contain rendered key prompts and links, so matching them against raw text loses entries.
    internal static JsonObject LocalizeDescriptions(ClientSource source, JsonObject entries, string language,
        IReadOnlyDictionary<string, string> texts, JsonObject knowledge)
    {
        var records = KnowledgeCatalogBuilder.Records(source, KnowledgeCatalogBuilder.Groups(source).Keys.ToHashSet());
        var bindings = KeyBindings(System.Text.Encoding.UTF8.GetString(source.Ui("ui/inputmap.xml")));
        var names = new Dictionary<string, string>();
        foreach (var k in records.Values)
            if (knowledge[k.Key.ToString(CultureInfo.InvariantCulture)] is JsonNode name) names[k.Internal] = name.GetValue<string>();
        var result = new JsonObject();
        foreach (var (id, _) in entries)
        {
            if (!records.TryGetValue(uint.Parse(id, CultureInfo.InvariantCulture), out var record)) continue;
            string key = Definition(record)["description"]!.GetValue<string>();
            if (texts.TryGetValue("knowledge/" + key, out var raw) &&
                FormatDescription(raw, language, bindings, name => names.GetValueOrDefault(name)) is { Length: > 0 } text)
                result[id] = text;
        }
        return result;
    }

    // data/skills.json (en/ko names, and descriptions of skills learned by watching) and skill_descriptions for the other languages.
    public static Dictionary<string, JsonNode> Build(ClientSource source, Func<string, JsonNode> load)
    {
        var records = KnowledgeCatalogBuilder.Records(source, KnowledgeCatalogBuilder.Groups(source).Keys.ToHashSet());
        var tables = ClientTables.Records(source.Tables("skilltreeinfo"));
        var en = source.Strings("eng", "knowledge"); var ko = source.Strings("kor", "knowledge");
        var translations = ClientMetadata.Translated.Where(c => c != "ko").ToDictionary(c => c, c => (
            Texts: source.Strings(ClientMetadata.Languages[c].Name, "knowledge"),
            Pack: load($"locale/names_{c}.json").AsObject(), Descriptions: new JsonObject()));
        var bindings = KeyBindings(System.Text.Encoding.UTF8.GetString(source.Ui("ui/inputmap.xml")));
        var trees = Trees.ToDictionary(t => t.Owner, t => Tree(t.Key, tables[t.Key]));
        var skillIds = trees.Values.SelectMany(n => n).ToHashSet();

        var names = new Dictionary<uint, string[]>(); var internalNames = new Dictionary<string, uint>();
        foreach (var k in records.Values)
        {
            // Names of linked knowledge are display-only; editable fields come from the level lists.
            string label = KnowledgeCatalogBuilder.References(k.Record).FirstOrDefault(r => r.Member is 0x490 or 0x49D).Key ?? "";
            string english = en.GetValueOrDefault(label, k.Internal);
            names[k.Key] = [english, ko.GetValueOrDefault(label, english)];
            internalNames[k.Internal] = k.Key;
        }
        string Clean(string text, string language) => FormatDescription(text, language, bindings, name =>
        {
            if (!internalNames.TryGetValue(name, out uint key)) return null;
            return language switch
            {
                "en" => names[key][0],
                "ko" => names[key][1],
                _ => translations[language].Pack["knowledge"]?[key.ToString(CultureInfo.InvariantCulture)]?.GetValue<string>() ?? names[key][0]
            };
        });
        var definitions = records.Values.Where(k => skillIds.Contains(k.Skill)).ToDictionary(k => k.Key, k => Definition(k));
        var skillKeys = definitions.Values.ToDictionary(d => d["skill"]!.GetValue<uint>(), d => d["key"]!.GetValue<uint>());
        if (!skillIds.Except(skillKeys.Keys).Order().SequenceEqual([1026u])) throw new InvalidDataException("Unresolved or ambiguous skill knowledge.");
        // A skill belongs to the character whose tree shows it first; skills a level grants belong to the granting one's.
        foreach (var (owner, skills) in trees)
            foreach (uint skill in skills)
                if (skillKeys.TryGetValue(skill, out uint found)) definitions[found]["owner"] ??= owner;
        var pending = definitions.Values.ToList();
        for (int i = 0; i < pending.Count; i++)
            foreach (uint key in pending[i]["grants"]!.AsArray().SelectMany(l => l!.AsArray()).Select(g => g![0]!.GetValue<uint>()).Distinct().Order())
            {
                var k = records[key];
                if (k.Skill == 0 || definitions.ContainsKey(key)) continue;
                var child = Definition(k); child["owner"] = pending[i]["owner"]!.DeepClone();
                definitions[key] = child; pending.Add(child);
            }
        // Kliff's Double Jump is learned by watching it in Pororin (saves record FollowManualLockOn), but its data has only
        // a default route.
        definitions[1001116]["observe"] ??= Observed(true);
        // Item Fishing has a watching route in its data but does not appear to be in the game yet, so the editor does not offer it.
        definitions[1001051].Remove("observe");
        foreach (var (key, definition) in definitions)
        {
            string description = definition["description"]!.GetValue<string>();
            if (definition["observe"] is null) { definition.Remove("description"); continue; }
            definition["description"] = new JsonArray(Clean(en.GetValueOrDefault(description, ""), "en"), Clean(ko.GetValueOrDefault(description, ""), "ko"));
            foreach (var (code, translation) in translations)
                if (Clean(translation.Texts.GetValueOrDefault(description, ""), code) is { Length: > 0 } text)
                    translation.Descriptions[key.ToString(CultureInfo.InvariantCulture)] = text;
        }
        var catalog = new JsonObject
        {
            ["version"] = 2,
            ["skills"] = new JsonObject(definitions.Select(d => KeyValuePair.Create<string, JsonNode?>(d.Key.ToString(CultureInfo.InvariantCulture), d.Value))),
            ["names"] = new JsonObject(names.Select(n => KeyValuePair.Create<string, JsonNode?>(n.Key.ToString(CultureInfo.InvariantCulture), new JsonArray(n.Value[0], n.Value[1])))),
            ["sourceSha256"] = source.Digests()
        };
        var outputs = new Dictionary<string, JsonNode> { ["data/skills.json"] = catalog };
        foreach (var (code, translation) in translations)
        {
            translation.Pack["skill_descriptions"] = translation.Descriptions;
            outputs[$"locale/names_{code}.json"] = translation.Pack;
        }
        return outputs;
    }
}
