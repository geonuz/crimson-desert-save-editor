using System.Buffers.Binary;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

namespace CDSE.Core.Characters;

// Which models an item puts on a figure.
public sealed partial class ItemModels
{
    private const int MaxPrefabs = 8, SizeBytes = 12;
    private readonly PrefabPieces prefabs;
    // By item: its sets of prefabs, one for each build that can wear it, as worn or held first.
    private readonly Dictionary<uint, string[][]> sets = [];

    [GeneratedRegex(@"^(Item_Hair|Upperbody|Lowerbody|Hand|Foot|Helm|Cloak|Shoulder|Necklace|Earring|Glasses|Mask|MainWeapon|TwoHandWeapon|Lantern$|Bag|p\d$)")] private static partial Regex Worn();
    [GeneratedRegex("Tooth|Nude_Hair|flight|For_Dock|HyperspacePlug|Wagon_|Arw_Line|MainWeapon_Arw$|Ring|PartHide", RegexOptions.IgnoreCase)] private static partial Regex Unseen();
    [GeneratedRegex("/13_hel/|necklace|earring")] private static partial Regex FitsEveryBuild();

    public ItemModels(GameFiles game, PrefabPieces prefabs)
    {
        this.prefabs = prefabs;
        foreach (var (key, record) in ClientTables.Records(game.Tables("iteminfo")))
            if (Sets(record.Bytes.Span) is { Count: > 0 } found) sets[key] = [.. found];
    }

    public IEnumerable<uint> Items => sets.Keys;
    public static bool Shows(Piece piece) => !Unseen().IsMatch(piece.Name);

    // Empty if nothing of the item can be seen on this build, or if it does not fit.
    public IReadOnlyList<Piece> Of(uint item, CharacterBuild build)
    {
        if (!sets.TryGetValue(item, out var all)) return [];
        string prefix = "cd_" + build.Code;
        // The sets have no fixed order, except that what lies on the ground comes last.
        string[] chosen = all.Select(set => set.Where(p => p.StartsWith(prefix, StringComparison.Ordinal)).ToArray()).FirstOrDefault(set => set.Length > 0)
            ?? [.. all[0].Where(p => !p.StartsWith("cd_" + CharacterBuild.Woman.Code, StringComparison.Ordinal))];
        Piece[] pieces = [.. chosen.SelectMany(prefabs.Of).Where(p => Worn().IsMatch(p.Name) && Shows(p))];
        bool mens = pieces.Any(p => p.Model.Contains("/1_phm/armor/", StringComparison.Ordinal) && !FitsEveryBuild().IsMatch(p.Model));
        return build == CharacterBuild.Woman && mens ? [] : pieces;
    }

    // A set follows the size it is shown at, always 1, 1, 1: a count and the checksums of its prefabs.
    private List<string[]> Sets(ReadOnlySpan<byte> record)
    {
        ReadOnlySpan<byte> size = [0, 0, 0x80, 0x3F, 0, 0, 0x80, 0x3F, 0, 0, 0x80, 0x3F];
        var result = new List<string[]>();
        for (int at = 0; record[at..].IndexOf(size) is >= 0 and var next; at += 4)
        {
            at += next;
            var after = record[(at + SizeBytes)..];
            if (after.Length < 4) break;
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(after);
            if (count is 0 or > MaxPrefabs || 4 + 4 * count > after.Length) continue;
            var names = new string[count];
            int found = 0;
            while (found < count && prefabs.Named(BinaryPrimitives.ReadUInt32LittleEndian(after[(4 + 4 * found)..])) is { } name) names[found++] = name;
            if (found == count) result.Add(names);
        }
        return result;
    }
}
