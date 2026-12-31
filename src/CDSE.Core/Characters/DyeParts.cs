using System.Text;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

namespace CDSE.Core.Characters;

// For the three layers of a part: which dye part of the item colours it (null: none), what it is made of, and whether its dirt can be set.
public sealed record DyeLayers(IReadOnlyList<int?> Slots, IReadOnlyList<string> Materials, IReadOnlyList<bool> Dirt);

public sealed partial class DyeParts
{
    private const int Layers = 3, Switches = 12, NoSlot = 255, MaxParts = 256, MaxVariants = 16;
    private readonly Dictionary<string, ClientRecord> models = new(StringComparer.Ordinal);

    [GeneratedRegex("(cloth|leather|metal)[\0-\u00FF]{4}ui/texture/icon/[A-Za-z0-9_]+\\.dds[\0-\u00FF]{4}(character/texture/[A-Za-z0-9_]+\\.dds)")] private static partial Regex Offered();

    public DyeParts(GameFiles game)
    {
        foreach (var record in ClientTables.Records(game.Tables("partprefabdyeslotinfo")).Values) models[record.Name.ToLowerInvariant()] = record;
        Fabrics = ClientTables.Records16(game.Tables("partprefabdyetexturepalleteinfo")).Where(p => p.Key != 0).ToDictionary(p => p.Key, p =>
            (IReadOnlyDictionary<string, string>)Offered().Matches(Encoding.Latin1.GetString(p.Value.Reader.Take(p.Value.Reader.Remaining))).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value));
    }

    // The materials a dyer offers: for cloth, leather and metal the texture that a layer gets.
    public IReadOnlyDictionary<uint, IReadOnlyDictionary<string, string>> Fabrics { get; }

    public Dictionary<string, DyeLayers> Of(string model, int variant)
    {
        var result = new Dictionary<string, DyeLayers>(StringComparer.Ordinal);
        if (!models.TryGetValue(Path.GetFileNameWithoutExtension(model), out var record)) return result;
        var reader = new ClientReader(record.Bytes, record.Prefix);
        (string[] Materials, byte[] Switches, byte Variant) Colouring() => ([.. Enumerable.Range(0, Layers).Select(_ => reader.Text().ToLowerInvariant())], reader.Take(Switches).ToArray(), reader.U8());
        for (int left = reader.Count(MaxParts); left > 0; left--)
        {
            string part = reader.Text().ToLowerInvariant();
            byte[] slots = reader.Take(Layers).ToArray();
            var first = Colouring();
            var others = Enumerable.Range(0, reader.Count(MaxVariants)).Select(_ => Colouring()).ToList();
            var (materials, switches, _) = others.Prepend(first).Where(c => c.Variant == variant).DefaultIfEmpty(first).First();
            if (slots.Any(s => s != NoSlot))
                result[part] = new([.. slots.Select(s => s == NoSlot ? (int?)null : s)], materials, [.. slots.Select(s => s != NoSlot && switches[s] != 0)]);
        }
        return result;
    }
}
