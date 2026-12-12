using System.Text;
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

    // Check and read the same open file. A replacement at the path cannot bypass the allocation limit.
    internal static byte[] ReadFile(string path, int maximum, string tooLarge)
    {
        using var stream = File.OpenRead(path);
        long length = stream.Length;
        if (length > maximum) throw new InvalidDataException(tooLarge);
        byte[] bytes = new byte[(int)length];
        try { stream.ReadExactly(bytes); }
        catch (EndOfStreamException e) { throw new InvalidDataException("Incomplete CDSE file.", e); }
        return bytes;
    }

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

    /// <summary>Writes the file through a temporary one of its own beside it, flushed to the disk before it takes the file's place, so a
    /// failed write leaves the old file whole and nothing else behind.</summary>
    internal static void Write(string path, string text)
    {
        path = Path.GetFullPath(path);
        string temp = Path.Combine(Path.GetDirectoryName(path) ?? path, $".cdse-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(new UTF8Encoding(false).GetBytes(text));
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { FileErrors.DeleteQuietly(temp); }
    }

    /// <summary>A schema as files keep it: type name to its fields, each [name, type, kind, size, auxiliary].</summary>
    internal static JsonObject TypesJson(IEnumerable<ParcType> types) => new(types.Select(t => KeyValuePair.Create(t.Name, (JsonNode?)new JsonArray(t.Fields.Select(f =>
        (JsonNode)new JsonArray(f.Name, f.TypeName, f.Kind, f.Size, f.Auxiliary)).ToArray()))));
}
