using System.Text;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

namespace CDSE.Core.Characters;

// For the three layers of a part: which dye part of the item colours it (null: none), what it is made of, and whether its dirt can be set.
public sealed record DyeLayers(IReadOnlyList<int?> Slots, IReadOnlyList<string> Materials, IReadOnlyList<bool> Dirt);

public readonly record struct DyeColour(byte R, byte G, byte B);

// What a dyer can do to an item besides colouring it. Dirt: the dye parts whose dirt can be set. Kinds: what the dye parts are made of. Emblem: it has one to hide.
public sealed record DyeChoices(IReadOnlySet<int> Dirt, IReadOnlyDictionary<int, string> Kinds, bool Emblem);

public sealed partial class DyeParts
{
    private const int Layers = 3, Switches = 12, NoSlot = 255, MaxParts = 256, MaxVariants = 16, ColoursAt = 4, ColourSize = 22, MaxColours = 1000;
    private readonly Dictionary<string, ClientRecord> models = new(StringComparer.Ordinal);

    [GeneratedRegex("(cloth|leather|metal)[\0-\u00FF]{4}(ui/texture/icon/[A-Za-z0-9_]+\\.dds)[\0-\u00FF]{4}(character/texture/[A-Za-z0-9_]+\\.dds)")] private static partial Regex Offered();

    public DyeParts(GameFiles game)
    {
        foreach (var record in ClientTables.Records(game.Tables("partprefabdyeslotinfo")).Values) models[record.Name.ToLowerInvariant()] = record;
        var offers = ClientTables.Records16(game.Tables("partprefabdyetexturepalleteinfo")).Where(p => p.Key != 0)
            .ToDictionary(p => p.Key, p => Offered().Matches(Encoding.Latin1.GetString(p.Value.Reader.Take(p.Value.Reader.Remaining))));
        IReadOnlyDictionary<uint, IReadOnlyDictionary<string, string>> ByKind(int group) =>
            offers.ToDictionary(o => o.Key, o => (IReadOnlyDictionary<string, string>)o.Value.ToDictionary(m => m.Groups[1].Value, m => m.Groups[group].Value));
        (Pictures, Fabrics) = (ByKind(2), ByKind(3));
        Colours = ClientTables.Records(game.Tables("dyecolorgroupinfo")).ToDictionary(p => p.Key, p => (IReadOnlyList<DyeColour>)ColoursOf(p.Value));
    }

    // By dye, the colours it can give: nine greys, then ten rows from light to dark, each from pale to full.
    public IReadOnlyDictionary<uint, IReadOnlyList<DyeColour>> Colours { get; }

    private static DyeColour[] ColoursOf(ClientRecord record)
    {
        var reader = new ClientReader(record.Bytes, record.Prefix + ColoursAt);
        var colours = new DyeColour[reader.Count(MaxColours)];
        foreach (ref var colour in colours.AsSpan())
        {
            var entry = reader.Take(ColourSize);
            colour = new(entry[2], entry[1], entry[0]);
        }
        return colours;
    }

    // The materials a dyer offers: for cloth, leather and metal the texture that a layer gets.
    public IReadOnlyDictionary<uint, IReadOnlyDictionary<string, string>> Fabrics { get; }

    // The same, for the picture that the dyer shows of it.
    public IReadOnlyDictionary<uint, IReadOnlyDictionary<string, string>> Pictures { get; }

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
