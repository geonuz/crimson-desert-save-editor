using System.Security.Cryptography;
using System.Text.Json.Nodes;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

namespace CDSE.Tools;

// Client tables and string files for one catalog build, layered base first and tagged "" or ".<dlc>" as in the file
// names. Every file read is recorded for the catalog's sourceSha256.
public sealed class ClientSource(Func<string, IEnumerable<(string Tag, byte[] Header, byte[] Body)>> tables,
    Func<string, string, IEnumerable<(string Tag, byte[] Data)>> strings, Func<string, IEnumerable<(string Tag, byte[] Data)>>? misc = null,
    Func<string, byte[]>? ui = null)
{
    private readonly SortedDictionary<string, string> read = new(StringComparer.Ordinal);
    private static string Digest(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    // A batch shares decoded knowledge strings. Each catalog still records only its own inputs.
    private sealed record Translation(IReadOnlyDictionary<string, string> Texts, Dictionary<string, string> Digests);
    private Dictionary<string, Translation>? knowledge;
    internal ClientSource ForCatalog()
    {
        knowledge ??= new();
        return new(tables, strings, misc, ui) { knowledge = knowledge };
    }

    public ClientSource(GameFiles game) : this(game.Tables, (language, name) => game.ReadLayers(
        ClientMetadata.Languages.Values.Single(l => l.Name == language).Group, $"gamedata/stringtable/binary__/{language}/{name}.paloc"), game.Misc,
        path => game.Read("0012", path)) { }

    internal byte[] Ui(string path)
    {
        byte[] data = (ui ?? throw new InvalidOperationException("No UI file source.")).Invoke(path);
        read[path] = Digest(data);
        return data;
    }

    internal List<(string Tag, byte[] Data)> Misc(string name)
    {
        var layers = (misc ?? throw new InvalidOperationException("No misc static-info source.")).Invoke(name).ToList();
        foreach (var (tag, data) in layers) read[$"{name}{tag}.staticinfomisc"] = Digest(data);
        return layers;
    }

    internal List<(string Tag, byte[] Header, byte[] Body)> Tables(string name)
    {
        var layers = tables(name).ToList();
        foreach (var (tag, header, body) in layers)
        {
            read[$"{name}{tag}.staticinfoheader"] = Digest(header);
            read[$"{name}{tag}.staticinfobody"] = Digest(body);
        }
        return layers;
    }

    // Language is the client's folder name (eng, kor, ...); later layers replace earlier strings.
    internal IReadOnlyDictionary<string, string> Strings(string language, string name)
    {
        var cache = name == "knowledge" ? knowledge : null;
        if (cache is null || !cache.TryGetValue(language, out var entry))
        {
            var texts = new Dictionary<string, string>();
            var hashes = new Dictionary<string, string>();
            foreach (var (tag, data) in strings(language, name))
            {
                hashes[$"{language}_{name}{tag}.paloc"] = Digest(data);
                foreach (var (key, text) in ClientTables.Strings(data)) texts[key] = text;
            }
            entry = new(texts, hashes);
            cache?.Add(language, entry);
        }
        foreach (var (file, hash) in entry.Digests) read[file] = hash;
        return entry.Texts;
    }

    internal JsonObject Digests() => new(read.Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key, p.Value)));
}
