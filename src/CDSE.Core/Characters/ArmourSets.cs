using System.Text.RegularExpressions;

namespace CDSE.Core.Characters;

public sealed record SetPiece(int Slot, uint Item);

// Armour that belongs together. The game has no list of sets; the internal names tell: <set>_<material>_<piece>, with a number after it for another version of the set.
public static partial class ArmourSets
{
    [GeneratedRegex("(?:^|_)(?:helm(?:et)?|armor|gloves?|boots|cloak|cloth)(?=_|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.RightToLeft)] private static partial Regex Piece();
    [GeneratedRegex("(?:^|_)(?:(plate)(?:armor)?|leather|fabric|chainmail)(?=_|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Material();

    // names: the internal ones. Pieces keep the order in which they come.
    public static IReadOnlyList<IReadOnlyList<SetPiece>> Of(IEnumerable<(int Slot, uint Item, string Name)> names)
    {
        var known = new List<(string Set, string Material, SetPiece Piece)>();
        foreach (var (slot, item, name) in names)
        {
            if (Piece().Match(name) is not { Success: true } piece) continue;
            string rest = name.Remove(piece.Index, piece.Length);
            var material = Material().Match(rest);
            string stuff = material.Groups[1].Success ? material.Groups[1].Value : material.Value.TrimStart('_');
            known.Add(((material.Success ? rest.Remove(material.Index, material.Length) : rest).ToLowerInvariant(), stuff.ToLowerInvariant(), new(slot, item)));
        }
        static bool Clashes(IEnumerable<SetPiece> pieces) => pieces.GroupBy(p => p.Slot).Any(g => g.Count() > 1);
        // A set may mix materials, unless the same name comes in several.
        return [.. known.GroupBy(k => k.Set).SelectMany(set => Clashes(set.Select(k => k.Piece)) ? set.GroupBy(k => k.Material) : set.GroupBy(_ => ""))
            .Select(set => set.Select(k => k.Piece).DistinctBy(p => p.Slot).ToArray()).Where(set => set.Length > 1)];
    }
}
