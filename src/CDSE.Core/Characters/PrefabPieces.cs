using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;

namespace CDSE.Core.Characters;

// One model of a prefab. Name: the place it fills on a figure; a later piece of the same name replaces an earlier one.
// Sockets: the file of its own sockets, for weapons. Variant: which colouring of the model.
// Tag: what it counts as where clothes press on what lies under them. Reach: how far others may press it in, in metres;
// without one (-1) nothing does, and with 0 it does not press others either. Ending: which places of others it hides (WearRules.Hides).
public sealed record Piece(string Name, string Model, string Sockets, int Variant, string Tag, float Reach, string Ending);

// The prefabs of characters (.prefab): which models an item or a figure is made of.
public sealed partial class PrefabPieces
{
    private const int MaxTag = 23, ReachBeforeTag = 8, HasReach = 8;
    private readonly CharacterFiles files;
    private readonly WearRules rules;
    private readonly HashSet<string> tags;
    private readonly Dictionary<string, string> paths = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, string> names = [];

    // Read as Latin-1, so that a character is a byte.
    [GeneratedRegex("([A-Za-z][A-Za-z0-9_]{1,60})\u0001\u0001\0\u0001\u0003")] private static partial Regex Field();
    // Before a component's name: which of its values are given.
    [GeneratedRegex("\u0003\0(...)\u0001\0\0", RegexOptions.Singleline)] private static partial Regex Given();
    [GeneratedRegex("character/(model|descriptors/socketbonedata)/")] private static partial Regex Reference();
    [GeneratedRegex(@"_index(\d+)")] private static partial Regex VariantName();

    public PrefabPieces(CharacterFiles files, WearRules rules)
    {
        (this.files, this.rules) = (files, rules);
        tags = [.. rules.Presses.Keys, .. rules.Presses.Values.SelectMany(t => t)];
        foreach (string path in files.Paths.Where(p => p.EndsWith(".prefab", StringComparison.Ordinal)))
            if (Path.GetFileNameWithoutExtension(path) is var name && paths.TryAdd(name, path)) names[GameChecksum.Calculate(Encoding.UTF8.GetBytes(name))] = name;
    }

    // Item records name prefabs by checksum.
    public string? Named(uint checksum) => names.GetValueOrDefault(checksum);

    // The descriptor that lies beside a prefab, or null.
    public string? Description(string prefab)
    {
        string path = paths[prefab].Replace("/bin__", "", StringComparison.Ordinal) + "data_xml";
        return files.Contains(path) ? GameXml.Text(files.Extract(path)) : null;
    }

    public IReadOnlyList<Piece> Of(string prefab)
    {
        if (!paths.TryGetValue(prefab, out var path)) return [];
        byte[] data = files.Extract(path);
        string text = Encoding.Latin1.GetString(data);
        var fields = Field().Matches(text);
        var found = new List<(string Name, int Named, string Model, int At, string Sockets)>();
        foreach (Match match in Reference().Matches(text))
        {
            string reference = Counted(data, match.Index).ToLowerInvariant();
            if (reference.EndsWith(".pac", StringComparison.Ordinal))
            {
                var field = fields.LastOrDefault(f => f.Index + f.Length <= match.Index);
                string name = field?.Groups[1].Value ?? "";
                if (name.StartsWith("CD_", StringComparison.Ordinal)) name = name[3..];
                found.Add((name, field is null ? 0 : field.Index + field.Length, reference, match.Index, ""));
            }
            else if (reference.EndsWith(".sockets.xml", StringComparison.Ordinal) && found.Count > 0) found[^1] = found[^1] with { Sockets = reference };
        }
        int variant = VariantName().Match(prefab) is { Success: true } v ? int.Parse(v.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        string ending = prefab[(prefab.LastIndexOf('_') + 1)..];
        if (!rules.Hides.ContainsKey(ending)) ending = "";
        return [.. found.Select((f, i) =>
        {
            var (tag, reach) = Pressing(data, text, f.Named, f.At, i + 1 < found.Count ? found[i + 1].At : data.Length);
            return new Piece(f.Name, f.Model, f.Sockets, variant, tag, reach, ending);
        })];
    }

    private (string Tag, float Reach) Pressing(byte[] data, string text, int named, int from, int to)
    {
        for (int at = from; at < to; at++)
        {
            if (!char.IsAsciiLetterUpper(text[at]) || data[at - 1] != 0) continue;
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at - 4));
            if (length > MaxTag || length > data.Length - at || !tags.Contains(text.Substring(at, (int)length))) continue;
            bool given = Given().Matches(text[..named]).LastOrDefault() is { } values && (values.Groups[1].Value[1] & HasReach) != 0;
            float reach = given ? BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at - ReachBeforeTag)) : -1;
            return (text.Substring(at, (int)length), reach);
        }
        return ("", -1);
    }

    private static string Counted(byte[] data, int at)
    {
        uint length = at < 4 ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at - 4));
        return length <= data.Length - at ? Encoding.UTF8.GetString(data, at, (int)length) : throw new InvalidDataException("Truncated prefab text.");
    }
}
