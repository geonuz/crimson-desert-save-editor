using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

/// <summary>
/// The files CDSE writes share one extension, .cdse: UTF-8 JSON whose "format" names what the file holds (a house, dyes or a
/// shop's decorations) and whose "version" is that format's version. An import reads the format first, so a file of another kind
/// says what it holds instead of reading as damaged.
/// </summary>
public static class CdseFiles
{
    public const string Extension = ".cdse";
    public const string House = "CDSE.House", Dye = "CDSE.Dye", Shop = "CDSE.Shop";

    /// <summary>Accepts a root whose format is the wanted one at a version this CDSE reads.</summary>
    internal static void Expect([System.Diagnostics.CodeAnalysis.NotNull] JsonObject? root, string format, int version, string notThis, string newer)
    {
        string? found = root?["format"] is JsonValue f && f.TryGetValue<string>(out var text) ? text : null;
        if (found != format)
            throw new InvalidDataException(found switch
            {
                House => "This file holds a house.",
                Dye => "This file holds dyes.",
                Shop => "This file holds shop decorations.",
                _ => notThis,
            });
        if (root!["version"] is not JsonValue v || !v.TryGetValue<int>(out int number) || number < 1) throw new InvalidDataException(notThis);
        if (number > version) throw new InvalidDataException(newer);
    }
}
