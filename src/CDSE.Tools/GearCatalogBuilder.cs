using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Tools;

public static partial class GearCatalogBuilder
{
    private const int CharacterTribe = 142, CharacterPortrait = 196, CharacterSlots = 208;
    [GeneratedRegex("MainVehicle|Boss|Quest|Unique|Marius|Summoner|Bandits")]
    private static partial Regex Story();
    [GeneratedRegex(@"Wagon_TwoHorseFourWheel_Player_\d$|Player_(Small_|Big_)?ship_(Graymane|Demeniss|Delesyia|Hernand|TurtleShip|PanokSeon)$|ghost_Big_Ship_01$|Monster_ship_02$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Owned();
    [GeneratedRegex(@"^(Shop_\w+_(Ship|Carriage|Stable)|\w+Store_(\w*Fence|Stable\w*)|BaseCamp_(Pailune_)?Func_\w+_(Carriage|Stable))$")]
    private static partial Regex Service();
    private static bool PartSet(uint set) => set is 202 or 203 or 750 or >= 205 and <= 209;
    [GeneratedRegex("^[a-z0-9_]+_(none|male|female)$")]
    private static partial Regex Tribe();
    [GeneratedRegex(@"[A-Za-z0-9_/]+\.pac")]
    private static partial Regex Meshes();
    private const uint OutfitSet = 701;
    private static readonly int[] OutfitSlots = [3, 4, 5, 6, 15];

    public static JsonObject Build(GameFiles game)
    {
        var companions = CompanionTypes.Shared.Characters.Keys.Where(k => CompanionTypes.Shared.Group(k) is "pet" or "horse" or "special" or "dedicated" or "wagon" or "ship").ToHashSet();
        var source = new ClientSource(game);
        var items = ClientTables.Records(source.Tables("iteminfo"));
        var characters = ClientTables.Records(source.Tables("characterinfo"));
        var types = ClientTables.Records(source.Tables("equiptypeinfo"));
        var symbols = new Dictionary<uint, string>();
        foreach (var (key, record) in ClientTables.Records(source.Tables("stringinfo"), emptyNames: true))
            symbols[key] = new ClientReader(record.Bytes, record.Prefix).Text().ToLowerInvariant();
        IEnumerable<(uint Key, string Name)> Named(ClientRecord r)
        {
            for (int i = r.Prefix; i + 4 <= r.Bytes.Length; i++)
                if (symbols.TryGetValue(BitConverter.ToUInt32(r.Bytes.Span[i..]), out var name)) yield return (BitConverter.ToUInt32(r.Bytes.Span[i..]), name);
        }
        var parts = DyeParts(source);
        var wanted = items.Values.SelectMany(Named).Select(s => s.Name).ToHashSet();
        var prefabs = new Dictionary<string, HashSet<string>>();
        foreach (var archive in game.Layers("0009"))
            foreach (string path in archive.Index.Entries.Keys.Where(k => k.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)))
            {
                string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (!wanted.Contains(name)) continue;
                if (!prefabs.TryGetValue(name, out var meshes)) prefabs[name] = meshes = [];
                foreach (Match m in Meshes().Matches(Encoding.Latin1.GetString(archive.Extract(path)))) meshes.Add(Path.GetFileNameWithoutExtension(m.Value).ToLowerInvariant());
            }
        var dye = new JsonObject();
        foreach (var (key, record) in items.OrderBy(p => p.Key))
        {
            var found = Enumerable.Range(0, GearCatalog.DyeParts).Select(_ => new HashSet<char>()).ToArray();
            foreach (string name in Named(record).Select(s => s.Name).Distinct())
                foreach (string mesh in prefabs.GetValueOrDefault(name, []).Append(name))
                    foreach (var (part, material) in parts.GetValueOrDefault(mesh, [])) found[part].Add(material);
            if (found.All(s => s.Count == 0)) continue;
            dye[key.ToString(CultureInfo.InvariantCulture)] = string.Concat(found.Select(s => s.Count == 0 ? '-' : s.Count == 1 ? s.First() : s.Count == 2 && s.Remove('n') ? s.First() : 'x'));
        }

        var sets = ClientTables.Records(source.Tables("equipslotinfo")).ToDictionary(p => p.Key, p => Slots(p.Value, types));
        var mounts = new JsonObject();
        var usedSets = new SortedSet<uint>();
        foreach (uint key in companions.Order())
        {
            if (!characters.TryGetValue(key, out var record)) continue;
            uint set = ClientTables.ItemU32(record, CharacterSlots);
            if (!sets.ContainsKey(set)) continue;
            mounts[key.ToString(CultureInfo.InvariantCulture)] = new JsonArray(ClientTables.ItemU32(record, CharacterTribe), set);
            usedSets.Add(set);
        }
        var outfits = new JsonObject();
        foreach (uint key in CompanionTypes.Shared.Characters.Where(p => p.Value is CompanionTypes.MeleeMercenary or CompanionTypes.RangedMercenary).Select(p => p.Key).Order())
        {
            if (!characters.TryGetValue(key, out var record)) continue;
            if (ClientTables.ItemU32(record, CharacterSlots) != OutfitSet) throw new InvalidDataException($"Mercenary {key} wears another slot set.");
            outfits[key.ToString(CultureInfo.InvariantCulture)] = ClientTables.ItemU32(record, CharacterTribe);
        }
        var outfitTypes = OutfitSlots.SelectMany(s => sets[OutfitSet][s]).ToHashSet();
        if (OutfitSlots.Any(s => sets[OutfitSet][s].Length == 0)) throw new InvalidDataException("A mercenary outfit slot takes nothing.");
        usedSets.Add(OutfitSet);
        var companionTypes = usedSets.Where(s => s != OutfitSet).SelectMany(s => sets[s]).SelectMany(t => t).ToHashSet();
        if (outfitTypes.Overlaps(companionTypes)) throw new InvalidDataException("A mercenary outfit type is also companion gear.");
        var usedTypes = companionTypes.Concat(outfitTypes).ToHashSet();
        var wearables = new JsonObject();
        foreach (var (key, record) in items.OrderBy(p => p.Key))
        {
            uint type = ClientTables.ItemU32(record, ClientTables.ItemEquipType);
            if (!usedTypes.Contains(type)) continue;
            if (outfitTypes.Contains(type) && record.Bytes.Span[record.Prefix + ClientTables.ItemEquipable] != 1) continue;
            var tribes = Named(record).Where(s => Tribe().IsMatch(s.Name)).Select(s => s.Key).Distinct().Order();
            wearables[key.ToString(CultureInfo.InvariantCulture)] = new JsonArray(tribes.Prepend(type).Select(v => (JsonNode)v).ToArray());
        }

        var tables = source.Tables("entitlementinfo");
        var partTypes = usedSets.Where(PartSet).SelectMany(s => sets[s]).SelectMany(t => t).ToHashSet();
        var parted = new JsonObject(items.Where(p => wearables.ContainsKey(p.Key.ToString(CultureInfo.InvariantCulture)) && partTypes.Contains(ClientTables.ItemU32(p.Value, ClientTables.ItemEquipType)) && ClientTables.PickupBag(p.Value) == 2 &&
            tables.All(t => t.Body.AsSpan().IndexOf(BitConverter.GetBytes(p.Key)) < 0)).OrderBy(p => p.Key).Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key.ToString(CultureInfo.InvariantCulture), ClientTables.ItemU32(p.Value, ClientTables.ItemCharges))));

        var comes = new JsonObject();
        foreach (var (name, mount) in mounts.Where(m => PartSet(m.Value![1]!.GetValue<uint>())))
        {
            uint[] fits = wearables.Where(w => sets[mount![1]!.GetValue<uint>()].Any(t => t.Contains(w.Value![0]!.GetValue<uint>())) &&
                (w.Value!.AsArray().Count == 1 || w.Value.AsArray().Skip(1).Any(t => t!.GetValue<uint>() == mount[0]!.GetValue<uint>()))).Select(w => uint.Parse(w.Key, CultureInfo.InvariantCulture)).ToArray();
            var record = characters[uint.Parse(name, CultureInfo.InvariantCulture)];
            var runs = new List<uint[]>();
            for (int i = record.Prefix; i + 68 <= record.Bytes.Length; i++)
            {
                uint count = BitConverter.ToUInt32(record.Bytes.Span[i..]);
                if (count is 0 or > 12 || i + 4 + 64 * count > record.Bytes.Length) continue;
                int start = i + 4;
                uint[] run = Enumerable.Range(0, (int)count).Select(n => BitConverter.ToUInt32(record.Bytes.Span[(start + 64 * n)..])).ToArray();
                if (run.All(fits.Contains)) runs.Add(run);
            }
            if (runs.Count > 1) throw new InvalidDataException($"Character {name} lists its gear twice.");
            if (runs.Count == 1) comes[name] = new JsonArray(runs[0].Order().Select(k => (JsonNode)k).ToArray());
        }
        JsonArray Owns(string group) => new(companions.Where(k => CompanionTypes.Shared.Group(k) == group && characters.TryGetValue(k, out var r) && Owned().IsMatch(r.Name)).Order().Select(k => (JsonNode)k).ToArray());

        JsonArray Addable(string group) => new(companions.Where(k => CompanionTypes.Shared.Group(k) == group && characters.TryGetValue(k, out var r) && !Story().IsMatch(r.Name))
            .GroupBy(k => ClientTables.ItemU32(characters[k], CharacterPortrait)).Where(g => symbols.TryGetValue(g.Key, out var picture) && picture.Length > 0)
            .Select(g => g.OrderByDescending(k => characters[k].Name.Contains("_Wild_")).ThenBy(k => k).First()).Order().Select(k => (JsonNode)k).ToArray());

        JsonObject Names(string file, uint member, IEnumerable<uint> keys)
        {
            var texts = ClientMetadata.Languages.ToDictionary(l => l.Key, l => source.Strings(l.Value.Name, file));
            return new(keys.Select(k => KeyValuePair.Create<string, JsonNode?>(k.ToString(CultureInfo.InvariantCulture), new JsonObject(texts.Select(t =>
                KeyValuePair.Create<string, JsonNode?>(t.Key, t.Value.GetValueOrDefault((((ulong)k << 32) | member).ToString(CultureInfo.InvariantCulture), "")))))));
        }
        return new JsonObject
        {
            ["dye"] = dye,
            ["colorGroups"] = Names("dyecolorgroup", 561, ClientTables.Records(source.Tables("dyecolorgroupinfo")).Keys),
            ["equipTypes"] = Names("equiptype", 0x2E0, usedTypes.Order()),
            ["addable"] = new JsonObject { ["horse"] = Addable("horse"), ["special"] = Addable("special"), ["wagon"] = Owns("wagon"), ["ship"] = Owns("ship") },
            ["mounts"] = mounts, ["outfits"] = new JsonObject { ["set"] = OutfitSet, ["slots"] = new JsonArray(OutfitSlots.Select(s => (JsonNode)s).ToArray()), ["characters"] = outfits },
            ["wearables"] = wearables, ["parts"] = parted, ["comes"] = comes,
            ["services"] = new JsonArray(ClientTables.Records(source.Tables("stageinfo")).Where(p => Service().IsMatch(p.Value.Name)).Select(p => p.Key).Order().Select(k => (JsonNode)k).ToArray()),
            ["slots"] = new JsonObject(usedSets.Select(s => KeyValuePair.Create<string, JsonNode?>(s.ToString(CultureInfo.InvariantCulture),
                new JsonArray(sets[s].Select((t, i) => (JsonNode)new JsonArray((s == OutfitSet && !OutfitSlots.Contains(i) ? [] : t).Select(v => (JsonNode)v).ToArray())).ToArray())))),
            ["sourceSha256"] = source.Digests()
        };
    }

    private static Dictionary<string, HashSet<(int Part, char Material)>> DyeParts(ClientSource source)
    {
        var result = new Dictionary<string, HashSet<(int, char)>>();
        static char Material(string name) => name switch { "cloth" => 'c', "leather" => 'l', "metal" => 'm', "" => 'n', _ => throw new InvalidDataException("Unknown dye material.") };
        foreach (var (_, record) in ClientTables.Records(source.Tables("partprefabdyeslotinfo")))
        {
            var r = new ClientReader(record.Bytes, record.Prefix);
            var found = new HashSet<(int, char)>();
            for (int i = r.Count(256); i > 0; i--)
            {
                r.SkipText();
                byte[] channels = r.Take(3).ToArray();
                void Materials()
                {
                    foreach (byte part in channels)
                    {
                        char material = Material(r.Text());
                        if (part == 255) continue;
                        if (part >= GearCatalog.DyeParts) throw new InvalidDataException("Invalid dye part.");
                        found.Add((part, material));
                    }
                    r.Take(13);
                }
                Materials();
                for (int v = r.Count(16); v > 0; v--) Materials();
            }
            string mesh = Path.GetFileNameWithoutExtension(r.Text()).ToLowerInvariant();
            if (r.Remaining != 0) throw new InvalidDataException("Unsupported PartPrefabDyeSlotInfo layout.");
            foreach (string name in new[] { mesh, record.Name.ToLowerInvariant() }.Distinct())
                if (!result.TryAdd(name, found)) result[name] = [.. result[name], .. found];
        }
        return result;
    }

    private static uint[][] Slots(ClientRecord record, Dictionary<uint, ClientRecord> types)
    {
        var span = record.Bytes.Span;
        var slots = new SortedDictionary<int, uint[]>();
        for (int i = record.Prefix; i + 10 <= span.Length; i++)
        {
            uint count = BitConverter.ToUInt32(span[i..]);
            if (count is 0 or > 20 || i + 10 + 4 * (int)count > span.Length) continue;
            uint[] run = new uint[count];
            for (int j = 0; j < count; j++) run[j] = BitConverter.ToUInt32(span[(i + 4 + 4 * j)..]);
            if (!run.All(types.ContainsKey)) continue;
            slots.Add(BitConverter.ToUInt16(span[(i + 8 + 4 * (int)count)..]), run);
            i += 3 + 4 * (int)count;
        }
        return Enumerable.Range(0, slots.Count == 0 ? 0 : slots.Keys.Max() + 1).Select(i => slots.GetValueOrDefault(i, [])).ToArray();
    }
}
