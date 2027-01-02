using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CDSE.Core.Saves;

namespace CDSE.Tools;

internal static partial class ChallengeCompletionBuilder
{
    private const uint CompleteTag = 0x599D2AA7;

    [GeneratedRegex(@"_(\d+|[IVX]+)$")]
    private static partial Regex SeriesNumber();

    internal static (string[] Keys, int[] Arity) Traverse(IReadOnlyDictionary<string, string[]> children, string root)
    {
        var keys = new List<string>();
        var arity = new List<int>();
        var active = new HashSet<string>();
        var stack = new Stack<(string Key, bool Leaving)>();
        stack.Push((root, false));
        while (stack.TryPop(out var step))
        {
            var key = step.Key;
            if (step.Leaving) { active.Remove(key); continue; }
            if (!children.TryGetValue(key, out var next)) throw new InvalidDataException($"Missing challenge mission {key} under {root}.");
            if (!active.Add(key)) throw new InvalidDataException($"Cycle at challenge mission {key} under {root}.");
            keys.Add(key);
            arity.Add(next.Length);
            stack.Push((key, true));
            for (int i = next.Length - 1; i >= 0; i--) stack.Push((next[i], false));
        }
        return (keys.ToArray(), arity.ToArray());
    }

    internal static (JsonObject Output, int Total) Build(JsonObject catalog, JsonObject oldCatalog, JsonObject old, IEnumerable<string> saves, Action<string> log)
    {
        var missions = catalog["missions"]!.AsObject(); var oldMissions = oldCatalog["missions"]!.AsObject();
        var shapes = new Dictionary<string, JsonNode>();
        foreach (var (key, mission) in missions)
            if (old["missions"]![key] is { } shape && oldMissions[key] is { } before &&
                before["quest"]!.GetValue<uint>() == mission!["quest"]!.GetValue<uint>() && JsonNode.DeepEquals(before["children"], mission["children"]))
                shapes[key] = shape.DeepClone();
        var quests = old["quests"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<byte>());
        var catalogMissions = missions.ToDictionary(p => p.Key, p => p.Value!["children"]!.AsArray().Select(c => c!.GetValue<uint>().ToString(CultureInfo.InvariantCulture)).ToArray());
        var roots = catalog["groups"]!.AsArray().SelectMany(g => g!["quests"]!.AsArray())
            .SelectMany(q => catalog["quests"]![q!.ToString()]!["missions"]!.AsArray()).Select(m => m!.GetValue<uint>()).ToArray();
        var inferredRoots = (old["inferredRoots"]?.AsArray() ?? []).Select(r => r!.ToString()).Where(missions.ContainsKey).ToArray();
        var trees = roots.Select(r => r.ToString(CultureInfo.InvariantCulture)).Concat(inferredRoots).Distinct()
            .ToDictionary(key => key, key => Traverse(catalogMissions, key));
        string[] Walk(string key) => trees[key].Keys;
        var borrowed = inferredRoots.SelectMany(Walk).ToHashSet();
        var usedTags = (old["usedTags"]?.AsArray() ?? []).Select(t => t!.GetValue<uint>()).ToHashSet();
        foreach (string path in saves)
        {
            var document = SaveDocument.Open(path); var progress = document.ReadChallenges(); var saved = document.ReadUsedTags(); int added = 0;
            // What stands after the complete tag the game added on load, so an edited row does not need it.
            foreach (var tags in saved.Values) usedTags.UnionWith(tags.TakeWhile(t => t != CompleteTag));
            foreach (var (key, _) in missions)
                if ((!shapes.ContainsKey(key) || borrowed.Contains(key)) && progress.Mission.GetValueOrDefault(uint.Parse(key, CultureInfo.InvariantCulture)) is { State: 5, Completed: not null } row)
                {
                    shapes[key] = new JsonObject { ["_completeCount"] = row.Count, ["_uiState"] = row.Ui, ["branched"] = row.Branched is not null };
                    borrowed.Remove(key);
                    added++;
                }
            foreach (var group in catalog["groups"]!.AsArray())
                foreach (var quest in group!["quests"]!.AsArray())
                {
                    uint questKey = quest!.GetValue<uint>();
                    bool done = missions.Where(p => p.Value!["quest"]!.GetValue<uint>() == questKey).All(p => progress.Mission.GetValueOrDefault(uint.Parse(p.Key, CultureInfo.InvariantCulture))?.State == 5);
                    if (done && !quests.ContainsKey(quest.ToString()) && progress.Quest.GetValueOrDefault(questKey)?.State is byte state and (2 or 5))
                        quests[quest.ToString()] = state;
                }
            log($"{Path.GetFileName(path)}: {added} completion shapes added");
        }
        // An inferred shape is inferred again, so it follows what the saves now show of its series.
        foreach (string key in borrowed) shapes.Remove(key);
        bool Covered(string key) => Walk(key).All(shapes.ContainsKey);
        // An uncovered root borrows a shape only when every covered sibling with the same checkpoint tree agrees: those of its
        // quest, or of its whole series where the quest has none. A series' older part can differ from what a later version added.
        string Series(string key) => SeriesNumber().Replace(missions[key]!["internalName"]!.GetValue<string>(), "");
        string Quest(string key) => missions[key]!["quest"]!.ToString();
        var covered = roots.Select(r => r.ToString(CultureInfo.InvariantCulture)).Where(Covered).ToArray();
        var inferred = new JsonArray();
        foreach (string root in roots.Select(r => r.ToString(CultureInfo.InvariantCulture)).Where(r => !Covered(r)).ToArray())
        {
            var alike = covered.Where(c => trees[c].Arity.SequenceEqual(trees[root].Arity)).ToArray();
            var siblings = alike.Where(c => Quest(c) == Quest(root)).ToArray();
            if (siblings.Length == 0) siblings = alike.Where(c => Series(c) == Series(root)).ToArray();
            var patterns = siblings.Select(c => string.Join("|", Walk(c).Select(k => shapes[k].ToJsonString()))).Distinct().ToArray();
            if (patterns.Length != 1) continue;
            foreach (var (target, source) in Walk(root).Zip(Walk(siblings[0])))
                shapes.TryAdd(target, shapes[source].DeepClone());
            inferred.Add(uint.Parse(root, CultureInfo.InvariantCulture));
        }
        log($"{inferred.Count} challenges take the completion shape of their series");
        var completable = roots.Where(r => Covered(r.ToString(CultureInfo.InvariantCulture))).ToArray();
        var output = new JsonObject
        {
            ["sourceSha256"] = old["sourceSha256"]!.DeepClone(),
            ["clientSources"] = catalog["sourceSha256"]!.DeepClone(),
            ["roots"] = new JsonArray(completable.Select(r => (JsonNode)r).ToArray()),
            ["missions"] = new JsonObject(missions.Where(p => shapes.ContainsKey(p.Key)).Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key, shapes[p.Key]))),
            ["quests"] = new JsonObject(quests.Where(p => catalog["quests"]![p.Key] is not null).Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key, p.Value)))
        };
        output["usedTags"] = new JsonArray(usedTags.Order().Select(t => (JsonNode)t).ToArray());
        if (inferred.Count > 0) output["inferredRoots"] = inferred;
        return (output, roots.Length);
    }
}
