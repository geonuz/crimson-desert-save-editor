using System.Buffers.Binary;
using System.Text.Json.Nodes;
using CDSE.Core.Catalogs;

namespace CDSE.Tools;

// The furniture the housing book lists (2.06): the members of the HousingGroup_Collection_* groups that stand for a gimmick.
// Each such HousingObjectInfo record names its gimmick 16 bytes in and holds what placing one costs in camp currencies; the
// gimmick record holds the life stats it brings (Logging 35, Forging 17 ...) and the item it is picked up as names the gimmick
// 88 bytes into its fixed block. Path tiles are members too but have no gimmick; they are built, not registered.
public static class FurnitureCatalogBuilder
{
    private const int ObjectGimmick = 16, ObjectGroup = 22, ItemGimmick = 88, StatusKnowledge = 20;
    // The life stats furniture brings (statusinfo Service, Logging, Forging, Smelting, Crafting, Foodprocessing, Weaving; the
    // editor's column order, Service first because decorations bring only it) and the camp currencies (Camp Funds 11 ... Camp
    // Weapons 15).
    private static readonly uint[] Stats = [1000079, 1000056, 1000057, 1000080, 1000062, 1000061, 1000060];
    private static readonly uint[] Currencies = [11, 12, 13, 14, 15];

    public static JsonObject Build(ClientSource source)
    {
        var objectLayers = source.Tables("housingobjectinfo"); var groupLayers = source.Tables("housingobjectgroupinfo");
        var objects = ClientTables.Records16(objectLayers);
        var baseObjects = ClientTables.Records16(objectLayers.Where(l => l.Tag.Length == 0)).Keys.ToHashSet();
        var groups = Groups(ClientTables.Records16(groupLayers));
        var baseMembers = Groups(ClientTables.Records16(groupLayers.Where(l => l.Tag.Length == 0))).Values.SelectMany(g => g.Members).ToHashSet();
        var gimmicks = ClientTables.Records(source.Tables("gimmickinfo"));
        var items = ClientTables.Records(source.Tables("iteminfo"));
        var statuses = ClientTables.Records(source.Tables("statusinfo"));
        var knowledge = ClientTables.Records(source.Tables("knowledgeinfo"));
        var itemOf = items.GroupBy(p => U32(p.Value, ItemGimmick)).ToDictionary(g => g.Key, g => g.Select(p => p.Key).ToArray());
        var languages = ClientMetadata.Languages.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
        var strings = languages.SelectMany(l => new[] { "housingobjectgroup", "knowledge" }.Select(t => (l.Value.Name, t)))
            .ToDictionary(p => p, p => source.Strings(p.Item1, p.Item2));
        JsonObject Names(string table, string id)
        {
            var names = new JsonObject();
            foreach (var (code, (_, folder)) in languages)
                if (strings.GetValueOrDefault((folder, table))?.GetValueOrDefault(id) is { Length: > 0 } text) names[code] = text;
            return names.Count > 0 ? names : throw new InvalidDataException($"No {table} text {id}.");
        }

        var rows = new JsonArray(); var seen = new HashSet<uint>();
        foreach (var (groupKey, group) in groups)
            foreach (uint key in group.Members)
            {
                if (!seen.Add(key)) throw new InvalidDataException($"Housing part {key} is in two groups.");
                var (_, reader) = objects.TryGetValue(key, out var found) ? found : throw new InvalidDataException($"Housing group {groupKey} lists unknown part {key}.");
                var fields = reader.Take(ObjectGroup + 2).ToArray();
                uint gimmick = BinaryPrimitives.ReadUInt32LittleEndian(fields.AsSpan(ObjectGimmick));
                if (gimmick == 0) continue;
                if (BinaryPrimitives.ReadUInt16LittleEndian(fields.AsSpan(ObjectGroup)) != groupKey) throw new InvalidDataException($"Housing part {key} names another group.");
                var record = gimmicks.TryGetValue(gimmick, out var g) ? g : throw new InvalidDataException($"Housing part {key} names unknown gimmick {gimmick}.");
                uint item = itemOf.GetValueOrDefault(gimmick) is [var only] ? only : throw new InvalidDataException($"Gimmick {gimmick} of housing part {key} is not one item.");
                var cost = Cost(reader, key);
                var row = new JsonObject { ["key"] = key, ["item"] = item, ["group"] = groupKey, ["base"] = baseObjects.Contains(key) && baseMembers.Contains(key), ["cost"] = cost };
                if (StatList(record, key) is { Count: > 0 } stats) row["stats"] = stats;
                rows.Add(row);
            }

        var groupRows = new JsonArray();
        foreach (var (key, group) in groups)
            groupRows.Add(new JsonObject { ["key"] = key, ["parent"] = group.Parent, ["names"] = Names("housingobjectgroup", (((ulong)key << 32) | 0x3C0).ToString()) });
        var statRows = new JsonArray();
        foreach (uint stat in Stats)
        {
            uint known = U32(statuses[stat], StatusKnowledge);
            var entry = knowledge.TryGetValue(known, out var k) ? k : throw new InvalidDataException($"Life stat {stat} names unknown knowledge {known}.");
            statRows.Add(new JsonObject { ["key"] = stat, ["names"] = Names("knowledge", KnowledgeName(entry)) });
        }
        return new JsonObject
        {
            ["source"] = "housingobjectgroupinfo HousingGroup_Collection_* (parent, then the member parts at the record end; group names housingobjectgroup.paloc (key << 32) | 0x3C0), " +
                "housingobjectinfo (gimmick +16, group +22, the placement cost per cost variant: [hash][count][item, u64 amount, u64 amount, u64 amount + 1]), " +
                "gimmickinfo (life stats: [1][count][status, u32 value]), iteminfo (gimmick +88 of the fixed block) and statusinfo (knowledge +20, whose name [9][0x490][owner] is the stat's).",
            ["groups"] = groupRows, ["stats"] = statRows, ["furniture"] = rows, ["sourceSha256"] = source.Digests()
        };
    }

    // The life-stat knowledge entries name themselves under a hashed owner, not their key: [9][u32 0x490][u32 owner][text].
    private static string KnowledgeName(ClientRecord record)
    {
        var span = record.Bytes.Span;
        for (int i = record.Prefix; i + 13 <= span.Length; i++)
            if (span[i] == 9 && BinaryPrimitives.ReadUInt32LittleEndian(span[(i + 1)..]) == 0x490)
                return new ClientReader(record.Bytes, i).Reference(9, 0x490, BinaryPrimitives.ReadUInt32LittleEndian(span[(i + 5)..]));
        throw new InvalidDataException($"Knowledge {record.Name} has no name.");
    }

    private static uint U32(ClientRecord record, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(record.Bytes.Span[(record.Prefix + offset)..]);

    private sealed record Group(uint Parent, uint[] Children, uint[] Members);
    // [hash][name reference][u16 parent][u32 count][child groups][u32 count][member parts], ending the record.
    private static SortedDictionary<uint, Group> Groups(Dictionary<uint, (string Name, ClientReader Reader)> records)
    {
        var result = new SortedDictionary<uint, Group>();
        foreach (var (key, (name, reader)) in records)
        {
            if (!name.StartsWith("HousingGroup_Collection_", StringComparison.Ordinal)) continue;
            reader.Take(4); reader.Reference(0x3C, 0x3C0, key);
            uint parent = reader.U16();
            uint[] children = Enumerable.Range(0, reader.Count(64)).Select(_ => (uint)reader.U16()).ToArray();
            uint[] members = Enumerable.Range(0, reader.Count(4096)).Select(_ => (uint)reader.U16()).ToArray();
            if (reader.Remaining != 0) throw new InvalidDataException($"Unsupported housing group {key}.");
            result[key] = new(parent, children, members);
        }
        foreach (var (key, group) in result)
            if (group.Parent != 0 && !result[group.Parent].Children.Contains(key) || group.Children.Any(c => result[c].Parent != key))
                throw new InvalidDataException($"Housing group {key} is not where its parent lists it.");
        return result;
    }

    // A furniture part costs the same in each of its variants (4 in 2.06, keyed by hashes the record lists again right after):
    // [u32 variants][[hash][u32 currencies][[u32 item][u64 amount][u64 amount][u64 amount + 1]] ...][u32 variants][hashes].
    private static JsonArray Cost(ClientReader reader, uint key)
    {
        var data = reader.Take(reader.Remaining).ToArray();
        JsonArray? found = null;
        for (int start = 0; start + 4 <= data.Length; start++)
        {
            if (TryCost(data, start) is not { } cost) continue;
            if (found is not null) throw new InvalidDataException($"Housing part {key} has two costs.");
            found = new JsonArray(cost.Select(c => (JsonNode)new JsonArray(c.Item, c.Amount)).ToArray());
        }
        return found ?? throw new InvalidDataException($"Housing part {key} has no cost.");
    }

    private static (uint Item, ulong Amount)[]? TryCost(byte[] data, int start)
    {
        try
        {
            var r = new ClientReader(data, start);
            int variants = r.Count(16);
            if (variants == 0) return null;
            var hashes = new uint[variants]; (uint, ulong)[]? first = null;
            for (int v = 0; v < variants; v++)
            {
                hashes[v] = r.U32();
                int count = r.Count(Currencies.Length);
                if (count == 0) return null;
                var cost = new (uint, ulong)[count];
                for (int i = 0; i < count; i++)
                {
                    uint item = r.U32(); ulong amount = r.U64();
                    if (!Currencies.Contains(item) || amount == 0 || r.U64() != amount || r.U64() != amount + 1) return null;
                    cost[i] = (item, amount);
                }
                if (first is null) first = cost;
                else if (!first.SequenceEqual(cost)) throw new InvalidDataException("A housing part costs differently by variant.");
            }
            if (r.Count(16) != variants || hashes.Any(h => r.U32() != h)) return null;
            return first;
        }
        catch (InvalidDataException error) when (error.Message.StartsWith("Truncated", StringComparison.Ordinal) || error.Message.StartsWith("Invalid client", StringComparison.Ordinal)) { return null; }
    }

    // [1][u32 count][[u32 status][u32 value] ...] with life stats only; one such list or none.
    private static JsonArray StatList(ClientRecord record, uint key)
    {
        var span = record.Bytes.Span; JsonArray? found = null;
        for (int i = record.Prefix; i + 13 <= span.Length; i++)
        {
            if (span[i] != 1) continue;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(span[(i + 1)..]);
            if (count is 0 or > 7 || i + 5 + 8 * count > span.Length) continue;
            var list = new JsonArray(); bool ok = true;
            for (int j = 0; j < count && ok; j++)
            {
                uint stat = BinaryPrimitives.ReadUInt32LittleEndian(span[(i + 5 + 8 * j)..]), value = BinaryPrimitives.ReadUInt32LittleEndian(span[(i + 9 + 8 * j)..]);
                ok = Stats.Contains(stat) && value is > 0 and <= 10000;
                list.Add(new JsonArray(stat, value));
            }
            if (!ok) continue;
            if (found is not null) throw new InvalidDataException($"The gimmick of housing part {key} has two stat lists.");
            found = list;
        }
        return found ?? [];
    }
}
