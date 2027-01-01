namespace CDSE.Core.Saves;

public sealed record LearnPathCatalog(Dictionary<uint, Dictionary<string, int>> Knowledge)
{
    public const string NoRecord = "-";
    internal static readonly (string Source, string Path)[] Priority =
    [
        ("item", "None"), ("read", "Read"), ("zoom", "Zoom"), ("region", "Region"), ("node", NoRecord), ("character", "None"),
        ("meditation", "Meditation")
    ];
    public static LearnPathCatalog Shared { get; } = Load();
    private Dictionary<uint, Dictionary<string, int>> Groups { get; init; } = [];
    internal Dictionary<uint, string[]> Sources { get; init; } = [];

    private sealed record SourceCatalog(Dictionary<uint, string[]> Knowledge);

    private static LearnPathCatalog Load()
    {
        var catalog = Embedded.Load<LearnPathCatalog>("LearnPaths.json");
        if (catalog.Knowledge.Count == 0 || catalog.Knowledge.Values.Any(c => c.Count == 0 || c.Any(p => p.Value < 1 ||
            p.Key != NoRecord && (!Enum.TryParse<LearnFrom>(p.Key, out var from) || !Enum.IsDefined(from) || from.ToString() != p.Key))))
            throw new InvalidDataException("Invalid learn path catalog.");
        var sources = Embedded.Load<SourceCatalog>("LearnSources.json").Knowledge;
        if (sources.Count == 0 || sources.Values.Any(s => s.Length == 0 || s.Any(k => !Priority.Any(p => p.Source == k))))
            throw new InvalidDataException("Invalid learn source catalog.");
        var groups = new Dictionary<uint, Dictionary<string, int>>();
        foreach (var (key, counts) in catalog.Knowledge)
            foreach (uint group in KnowledgeCatalog.Shared.ItemPaths.GetValueOrDefault(key, []))
            {
                var sum = groups.TryGetValue(group, out var g) ? g : groups[group] = [];
                foreach (var (path, count) in counts) sum[path] = sum.GetValueOrDefault(path) + count;
            }
        return catalog with { Groups = groups, Sources = sources };
    }

    /// <summary>Null for skill knowledge: its record follows how the skill was learned (SkillState.Observe).</summary>
    public uint? Choose(uint key)
    {
        if (SkillCatalog.Shared.Skills.ContainsKey(key)) return null;
        uint[] groups = KnowledgeCatalog.Shared.ItemPaths.GetValueOrDefault(key, []);
        string? path = Held(Knowledge.GetValueOrDefault(key))
            ?? (groups.Length > 0 ? Held(Groups.GetValueOrDefault(groups[^1])) : null)
            ?? Client(key)
            ?? groups.Reverse().Skip(1).Select(g => Held(Groups.GetValueOrDefault(g))).FirstOrDefault(p => p is not null);
        return path is null or NoRecord ? null : (uint)Enum.Parse<LearnFrom>(path);
    }

    internal string? Client(uint key) => Sources.TryGetValue(key, out var kinds) ? Priority.First(p => kinds.Contains(p.Source)).Path : null;

    private static string? Held(Dictionary<string, int>? counts)
        => counts?.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).First().Key;

    public uint? Among(uint key, params LearnFrom[] among)
    {
        string? held = Knowledge.GetValueOrDefault(key, []).Where(p => p.Key != NoRecord && among.Contains(Enum.Parse<LearnFrom>(p.Key)))
            .OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key).FirstOrDefault();
        return held is null ? null : (uint)Enum.Parse<LearnFrom>(held);
    }
}
