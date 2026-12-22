using System.Text;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

public static class CdseFiles
{
    public const string Extension = ".cdse";
    public const string House = "CDSE.House", Dye = "CDSE.Dye", Shop = "CDSE.Shop";

    // Checked and read through one handle, so a replaced file cannot bypass the size limit.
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

    /// <summary>Type name to its fields, each [name, type, kind, size, auxiliary].</summary>
    internal static JsonObject TypesJson(IEnumerable<ParcType> types) => new(types.Select(t => KeyValuePair.Create(t.Name, (JsonNode?)new JsonArray(t.Fields.Select(f =>
        (JsonNode)new JsonArray(f.Name, f.TypeName, f.Kind, f.Size, f.Auxiliary)).ToArray()))));
}
