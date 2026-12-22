using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CDSE.Core.Saves;

namespace CDSE.Tools;

internal static partial class ChallengeCompletionBuilder
{
    [GeneratedRegex(@"_(\d+|[IVX]+)$")]
    private static partial Regex SeriesNumber();

    // Preorder plus the number of children at each position identifies an ordered tree.
    // Check the active path only. A shared checkpoint must retain its position in each branch.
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
        // A reviewed shape stays valid while the mission keeps its quest and children.
        foreach (var (key, mission) in missions)
            if (old["missions"]![key] is { } shape && oldMissions[key] is { } before &&
                before["quest"]!.GetValue<uint>() == mission!["quest"]!.GetValue<uint>() && JsonNode.DeepEquals(before["children"], mission["children"]))
                shapes[key] = shape.DeepClone();
        var quests = old["quests"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<byte>());
        var supplements = new JsonArray((old["supplementSha256"]?.AsArray() ?? []).Select(s => s!.DeepClone()).ToArray());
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
            foreach (var tags in saved.Values) usedTags.UnionWith(tags);
            foreach (var (key, _) in missions)
                if ((!shapes.ContainsKey(key) || borrowed.Contains(key)) && progress.Mission.GetValueOrDefault(uint.Parse(key, CultureInfo.InvariantCulture)) is { State: 5, Completed: not null } row)
                {
                    var shape = new JsonObject { ["_completeCount"] = row.Count, ["_uiState"] = row.Ui, ["branched"] = row.Branched is not null };
                    if (saved.TryGetValue(uint.Parse(key, CultureInfo.InvariantCulture), out var tags) && tags.Length > 0 && !tags.Contains(0xEAC5E173)) shape["emptyTag"] = false;
                    shapes[key] = shape; borrowed.Remove(key);
                    added++;
                }
            // A quest's final state is only meaningful once every challenge mission of that quest is complete.
            foreach (var group in catalog["groups"]!.AsArray())
                foreach (var quest in group!["quests"]!.AsArray())
                {
                    uint questKey = quest!.GetValue<uint>();
                    bool done = missions.Where(p => p.Value!["quest"]!.GetValue<uint>() == questKey).All(p => progress.Mission.GetValueOrDefault(uint.Parse(p.Key, CultureInfo.InvariantCulture))?.State == 5);
                    if (done && !quests.ContainsKey(quest.ToString()) && progress.Quest.GetValueOrDefault(questKey)?.State is byte state and (2 or 5))
                        quests[quest.ToString()] = state;
                }
            supplements.Add(Convert.ToHexStringLower(document.SourceFileHash()));
            log($"{Path.GetFileName(path)}: {added} completion shapes added");
        }
        bool Covered(string key) => Walk(key).All(shapes.ContainsKey);
        // A challenge series (same quest, or the same internal name up to its trailing number) shares one completion shape
        // per checkpoint position: on the 374 reviewed 2.03 challenges this predicts 252 of 260 exactly, the rest differing
        // only in _uiState/_branchedTime display fields. An uncovered root borrows the shape only when every covered
        // sibling with the same checkpoint tree agrees.
        // The empty tag varies between missions of one series, so a borrowed shape does not take it.
        JsonObject Shape(string key) { var shape = shapes[key].DeepClone().AsObject(); shape.Remove("emptyTag"); return shape; }
        string Series(string key) => SeriesNumber().Replace(missions[key]!["internalName"]!.GetValue<string>(), "");
        string Quest(string key) => missions[key]!["quest"]!.ToString();
        var covered = roots.Select(r => r.ToString(CultureInfo.InvariantCulture)).Where(Covered).ToArray();
        // Carried shapes keep their origin, so a later run still lists challenges whose shape was inferred.
        var inferred = new JsonArray(inferredRoots.Where(r => Walk(r).Any(borrowed.Contains)).Select(r => (JsonNode)uint.Parse(r, CultureInfo.InvariantCulture)).ToArray());
        foreach (string root in roots.Select(r => r.ToString(CultureInfo.InvariantCulture)).Where(r => !Covered(r)).ToArray())
        {
            var siblings = covered.Where(c => (Quest(c) == Quest(root) || Series(c) == Series(root)) && trees[c].Arity.SequenceEqual(trees[root].Arity)).ToArray();
            var patterns = siblings.Select(c => string.Join("|", Walk(c).Select(k => Shape(k).ToJsonString()))).Distinct().ToArray();
            if (patterns.Length != 1) continue;
            foreach (var (target, source) in Walk(root).Zip(Walk(siblings[0])))
                shapes.TryAdd(target, Shape(source));
            inferred.Add(uint.Parse(root, CultureInfo.InvariantCulture));
        }
        log($"{inferred.Count} challenges take the completion shape of their series");
        var completable = roots.Where(r => Covered(r.ToString(CultureInfo.InvariantCulture))).ToArray();
        var output = new JsonObject
        {
            ["sourceSha256"] = old["sourceSha256"]!.DeepClone(),
            ["clientSources"] = catalog["sourceSha256"]!.DeepClone(),
            ["roots"] = new JsonArray(completable.Select(r => (JsonNode)r).ToArray()),
            ["missions"] = new JsonObject(shapes.Where(p => missions.ContainsKey(p.Key)).Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key, p.Value))),
            ["quests"] = new JsonObject(quests.Where(p => catalog["quests"]![p.Key] is not null).Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key, p.Value)))
        };
        output["usedTags"] = new JsonArray(usedTags.Order().Select(t => (JsonNode)t).ToArray());
        if (supplements.Count > 0) output["supplementSha256"] = supplements;
        if (inferred.Count > 0) output["inferredRoots"] = inferred;
        return (output, roots.Length);
    }
}
