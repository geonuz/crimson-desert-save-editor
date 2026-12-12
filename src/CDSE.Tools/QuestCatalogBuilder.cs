using System.Globalization;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using CDSE.Core.Catalogs;

namespace CDSE.Tools;

// The adventure journal's main and faction quests: chapters (questgroupinfo), the factions' UI cards and regions (faction,
// factiongroup), and every mission of those quests with its sub-missions, stages and branches (missioninfo).
public static class QuestCatalogBuilder
{
    private const uint EmptyKey = 0xEAC5E173;
    private const int MainCategory = 13, RegionalCategory = 12;
    private const int QuestCategoryOffset = 5, QuestImageOffset = 6, QuestGroupOffset = 14, QuestFactionOffset = 20, QuestLabelOffset = 77;
    private const int FactionGroupOffset = 2, FactionKnowledgeOffset = 18, FactionCardsOffset = 50;
    private const uint RegionNameMember = 532, KnowledgeNameMember = 0x490;
    private sealed record Quest(uint Key, string Internal, string Label, uint Group, int Category, uint Faction, bool Image);
    private sealed record Branch(uint Target, uint Condition, bool Delay, bool OnStart);
    private sealed record Mission(uint Key, string Internal, uint Quest, uint[] Children, uint[] Stages, Branch[] Branches, string Label);
    private sealed record Card(uint Knowledge, uint[] Quests);
    private sealed record Faction(uint Key, string Internal, uint Region, uint Knowledge, Card[] Cards);

    // _branchMissionList follows the stages: [u32 count] of [target][condition][from delay][to delay][use delay][use delay
    // loading][on start]. One record in 2.07.00 ends otherwise, so a list that overruns or names no mission is dropped.
    private static Branch[] Branches(ClientReader r, IReadOnlySet<uint> missions)
    {
        if (r.Remaining < 4) return [];
        uint count = r.U32();
        if (count > r.Remaining / 19) return [];
        var branches = new Branch[count];
        for (int i = 0; i < count; i++)
        {
            uint target = r.U32(), condition = r.U32(), from = r.U32(), to = r.U32();
            byte delay = r.U8(), loading = r.U8(), start = r.U8();
            if (delay > 1 || loading > 1 || start > 1 || !missions.Contains(target)) return [];
            branches[i] = new(target, condition, delay == 1 || from != 0 || to != 0, start == 1);
        }
        return branches;
    }

    private static string KnowledgeLabel(ClientRecord record) =>
        KnowledgeCatalogBuilder.References(record).FirstOrDefault(r => r.Member == KnowledgeNameMember).Key ?? "";

    public static JsonObject Build(ClientSource source)
    {
        var languages = ClientMetadata.Languages;
        var questTexts = languages.ToDictionary(p => p.Key, p => source.Strings(p.Value.Name, "quest"));
        var knowledgeTexts = languages.ToDictionary(p => p.Key, p => source.Strings(p.Value.Name, "knowledge"));
        var factionTexts = languages.ToDictionary(p => p.Key, p => source.Strings(p.Value.Name, "faction"));
        var en = questTexts["en"]; var ko = questTexts["ko"];

        var groups = new Dictionary<uint, (string Internal, int Type, string Label, uint[] Quests)>();
        foreach (var (key, (name, r)) in ClientTables.Records16(source.Tables("questgroupinfo")))
        {
            r.Take(5); int type = r.U8(); r.Take(18);
            string label = ChallengeCatalogBuilder.StringRef(r); ChallengeCatalogBuilder.StringRef(r);
            groups[key] = (name, type, label, r.Array32());
        }
        var quests = new Dictionary<uint, Quest>();
        foreach (var (key, record) in ClientTables.Records(source.Tables("questinfo")))
        {
            var span = record.Bytes.Span[record.Prefix..];
            var r = new ClientReader(record.Bytes, record.Prefix + QuestLabelOffset);
            quests[key] = new(key, record.Name, ChallengeCatalogBuilder.StringRef(r), BinaryPrimitives.ReadUInt16LittleEndian(span[QuestGroupOffset..]),
                span[QuestCategoryOffset], BinaryPrimitives.ReadUInt32LittleEndian(span[QuestFactionOffset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(span[QuestImageOffset..]) != EmptyKey);
        }
        var records = ClientTables.Records(source.Tables("missioninfo"));
        var keys = records.Keys.ToHashSet();
        var missions = new Dictionary<uint, Mission>();
        foreach (var (key, record) in records)
        {
            var r = new ClientReader(record.Bytes, record.Prefix + 32);
            uint owner = r.U32(); r.Take(8);
            uint[] children = r.Array32();
            uint[] stages = Enumerable.Range(0, r.Count()).Select(_ => { uint s = r.U32(); r.Take(21); return s; }).ToArray()
                .Where(s => s != 0 && s != EmptyKey).ToArray();
            var branches = Branches(r, keys);
            byte[] body = record.Bytes.ToArray();
            var labels = new HashSet<string>();
            foreach (Match m in ChallengeCatalogBuilder.MissionLabel().Matches(Encoding.Latin1.GetString(body)))
            {
                var reader = new ClientReader(body, m.Index); string label;
                try { label = ChallengeCatalogBuilder.StringRef(reader); } catch (InvalidDataException) { continue; }
                if (en.ContainsKey(label) || ko.ContainsKey(label)) labels.Add(label);
            }
            if (labels.Count > 1) throw new InvalidDataException("Ambiguous mission name.");
            missions[key] = new(key, record.Name, owner, children, stages, branches, labels.FirstOrDefault() ?? "");
        }
        var parents = new Dictionary<uint, uint>();
        foreach (var mission in missions.Values)
            foreach (uint child in mission.Children)
                if (!missions.TryGetValue(child, out var c) || c.Quest != mission.Quest || !parents.TryAdd(child, mission.Key))
                    throw new InvalidDataException("Invalid mission ownership.");
        var byQuest = missions.Values.GroupBy(m => m.Quest).ToDictionary(g => g.Key, g => g.OrderBy(m => m.Key).ToArray());
        bool HasNamedMission(uint quest) => byQuest.TryGetValue(quest, out var list) && list.Any(m => m.Label.Length > 0);

        var knowledge = ClientTables.Records(source.Tables("knowledgeinfo"));
        var factions = new List<Faction>();
        foreach (var (key, record) in ClientTables.Records(source.Tables("faction")))
        {
            var span = record.Bytes.Span[record.Prefix..];
            var r = new ClientReader(record.Bytes, record.Prefix + FactionCardsOffset);
            var cards = Enumerable.Range(0, r.Count()).Select(_ => { uint know = r.U32(); r.U32(); return new Card(know, r.Array32()); }).ToArray();
            if (cards.Any(c => !knowledge.ContainsKey(c.Knowledge) || c.Quests.Any(q => !quests.ContainsKey(q)))) throw new InvalidDataException("Invalid faction card.");
            factions.Add(new(key, record.Name, BinaryPrimitives.ReadUInt16LittleEndian(span[FactionGroupOffset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(span[FactionKnowledgeOffset..]), cards));
        }
        var regions = ClientTables.Records16(source.Tables("factiongroup")).ToDictionary(p => p.Key, p => p.Value.Name);
        if (factions.Any(f => f.Region != 0 && !regions.ContainsKey(f.Region))) throw new InvalidDataException("Unresolved faction group.");

        // Main: the chapters (quest groups of type 0) that hold main-category quests.
        if (groups.Values.SelectMany(g => g.Quests).Any(q => !quests.ContainsKey(q))) throw new InvalidDataException("Unresolved group quest.");
        var chapters = groups.Where(g => g.Value.Type == 0).Select(g => (g.Key, g.Value.Internal, g.Value.Label, Quests: g.Value.Quests.Where(q => quests[q].Category == MainCategory).ToArray()))
            .Where(c => c.Quests.Length > 0).OrderBy(c => c.Key).ToArray();

        // Factions: a faction with UI cards lists exactly their quests; any other lists its quests that the journal shows (an image
        // and a named mission). Regional quests of no faction go with the factions of no region.
        bool Shown(Quest q) => q.Image && HasNamedMission(q.Key);
        var sections = new List<(uint Region, uint Faction, uint Knowledge, string Internal, string Kind, uint[] Quests)>();
        foreach (var faction in factions.OrderBy(f => f.Key))
        {
            if (faction.Cards.Length > 0)
                foreach (var card in faction.Cards)
                    sections.Add((faction.Region, faction.Key, card.Knowledge, knowledge[card.Knowledge].Name, "card", card.Quests));
            else if (quests.Values.Where(q => q.Faction == faction.Key && Shown(q)).Select(q => q.Key).Order().ToArray() is { Length: > 0 } list)
                sections.Add((faction.Region, faction.Key, faction.Knowledge, faction.Internal, "faction", list));
        }
        if (quests.Values.Where(q => q.Category == RegionalCategory && q.Faction == 0 && Shown(q)).Select(q => q.Key).Order().ToArray() is { Length: > 0 } unaffiliated)
            sections.Add((0, 0, 0, "", "faction", unaffiliated));
        var factionQuests = sections.SelectMany(s => s.Quests).ToArray();
        if (factionQuests.Distinct().Count() != factionQuests.Length) throw new InvalidDataException("A faction quest is listed twice.");
        var mainQuests = chapters.SelectMany(c => c.Quests).ToArray();
        if (mainQuests.Intersect(factionQuests).Any()) throw new InvalidDataException("A quest is both main and faction.");

        // Root missions in play order: from the root no other root branches to, along completion branches, then the rest by key.
        uint[] Roots(uint quest)
        {
            var roots = byQuest.GetValueOrDefault(quest, []).Where(m => !parents.ContainsKey(m.Key)).Select(m => m.Key).ToArray();
            var set = roots.ToHashSet();
            var targeted = roots.SelectMany(k => missions[k].Branches.Where(b => !b.OnStart).Select(b => b.Target)).Where(set.Contains).ToHashSet();
            var order = new List<uint>(); var seen = new HashSet<uint>();
            var queue = new Queue<uint>(roots.Where(k => !targeted.Contains(k)).Take(1));
            while (queue.Count > 0)
            {
                uint key = queue.Dequeue();
                if (!seen.Add(key)) continue;
                order.Add(key);
                foreach (var b in missions[key].Branches.Where(b => !b.OnStart && set.Contains(b.Target))) queue.Enqueue(b.Target);
            }
            return [.. order, .. roots.Where(k => !seen.Contains(k))];
        }

        // English and Korean as name and nameKo, the other languages under names (left out where the game has no text).
        JsonObject Named(JsonObject row, Func<string, string> text)
        {
            row["name"] = text("en"); row["nameKo"] = text("ko");
            var others = languages.Keys.Where(c => c is not "en" and not "ko").Select(c => (c, Text: text(c))).Where(p => p.Text.Length > 0).ToArray();
            if (others.Length > 0) row["names"] = new JsonObject(others.Select(p => KeyValuePair.Create<string, JsonNode?>(p.c, p.Text)));
            return row;
        }
        Func<string, string> Label(string label) => code => questTexts[code].GetValueOrDefault(label, "");
        string Knowledge(uint key, string code) => key == 0 || !knowledge.TryGetValue(key, out var record) ? "" : knowledgeTexts[code].GetValueOrDefault(KnowledgeLabel(record), "");
        string Region(uint key, string code) => factionTexts[code].GetValueOrDefault((((ulong)key << 32) | RegionNameMember).ToString(CultureInfo.InvariantCulture), "");
        JsonArray Keys(IEnumerable<uint> values) => new(values.Select(v => (JsonNode)v).ToArray());

        var questRows = new JsonObject();
        void AddQuest(uint key, string kind, JsonObject place)
        {
            var q = quests[key];
            var row = Named(new JsonObject { ["key"] = key, ["internalName"] = q.Internal }, Label(q.Label));
            row["kind"] = kind;
            foreach (var (name, value) in place) row[name] = value!.DeepClone();
            row["missions"] = Keys(Roots(key));
            questRows[key.ToString(CultureInfo.InvariantCulture)] = row;
        }
        foreach (var chapter in chapters)
            foreach (uint quest in chapter.Quests) AddQuest(quest, "main", new() { ["chapter"] = chapter.Key });
        for (int i = 0; i < sections.Count; i++)
            foreach (uint quest in sections[i].Quests)
                AddQuest(quest, "faction", new() { ["region"] = sections[i].Region, ["faction"] = sections[i].Faction, ["section"] = i });

        var missionRows = new JsonObject();
        foreach (uint quest in mainQuests.Concat(factionQuests))
            foreach (var m in byQuest.GetValueOrDefault(quest, []))
            {
                var row = Named(new JsonObject { ["key"] = m.Key, ["quest"] = m.Quest, ["internalName"] = m.Internal }, Label(m.Label));
                if (parents.TryGetValue(m.Key, out uint parent)) row["parent"] = parent;
                row["children"] = Keys(m.Children); row["stages"] = Keys(m.Stages);
                row["branches"] = new JsonArray(m.Branches.Select(b => (JsonNode)new JsonObject
                {
                    ["target"] = b.Target, ["condition"] = b.Condition, ["onStart"] = b.OnStart, ["hasDelay"] = b.Delay
                }).ToArray());
                missionRows[m.Key.ToString(CultureInfo.InvariantCulture)] = row;
            }

        // A stage several missions list, by every mission that lists it, so recovery never rewinds a stage another mission ran.
        var owners = missions.Values.SelectMany(m => m.Stages.Distinct().Select(s => (Stage: s, Mission: m.Key))).ToLookup(p => p.Stage, p => p.Mission);
        var included = mainQuests.Concat(factionQuests).SelectMany(q => byQuest.GetValueOrDefault(q, [])).SelectMany(m => m.Stages).ToHashSet();
        var sharedStages = new JsonObject(included.Where(s => owners[s].Count() > 1).Order()
            .Select(s => KeyValuePair.Create<string, JsonNode?>(s.ToString(CultureInfo.InvariantCulture), Keys(owners[s].Order()))));

        return new JsonObject
        {
            ["chapters"] = new JsonArray(chapters.Select(c =>
            {
                var row = Named(new JsonObject { ["key"] = c.Key, ["internalName"] = c.Internal }, Label(c.Label));
                row["quests"] = Keys(c.Quests);
                return (JsonNode)row;
            }).ToArray()),
            ["regions"] = new JsonArray(sections.Select(s => s.Region).Distinct().OrderBy(r => r == 0 ? uint.MaxValue : r).Select(region =>
            {
                var row = Named(new JsonObject { ["key"] = region, ["internalName"] = regions.GetValueOrDefault(region, "") }, code => region == 0 ? "" : Region(region, code));
                row["sections"] = new JsonArray(sections.Select((s, i) => (s, i)).Where(p => p.s.Region == region).Select(p =>
                {
                    var section = Named(new JsonObject
                    {
                        ["index"] = p.i, ["kind"] = p.s.Kind, ["faction"] = p.s.Faction, ["knowledge"] = p.s.Knowledge, ["internalName"] = p.s.Internal
                    }, code => Knowledge(p.s.Knowledge, code));
                    section["quests"] = Keys(p.s.Quests);
                    return (JsonNode)section;
                }).ToArray());
                return (JsonNode)row;
            }).ToArray()),
            ["quests"] = questRows,
            ["missions"] = missionRows,
            ["sharedStages"] = sharedStages,
            ["sourceSha256"] = source.Digests()
        };
    }
}
