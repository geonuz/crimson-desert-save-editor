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

    internal static bool GameName(string name) => name is { Length: > 0 and <= 128 } && !char.IsAsciiDigit(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>Reads what TypesJson writes. limit bounds the types and each type's fields.</summary>
    internal static ParcType[] ReadTypes(JsonNode? node, int limit, Func<string, bool> allowed, Func<ushort, ushort, bool> shape, string damaged)
    {
        if (node is not JsonObject types || types.Count > limit) throw new InvalidDataException(damaged);
        return types.Select(p =>
        {
            if (!GameName(p.Key) || !allowed(p.Key) || p.Value is not JsonArray { Count: > 0 } fields || fields.Count > limit) throw new InvalidDataException(damaged);
            var read = new List<ParcField>();
            foreach (var f in fields)
            {
                if (f is not JsonArray { Count: 5 } d || !Value(d[0], out string? name) || !Value(d[1], out string? type) || !Value(d[2], out ushort kind) ||
                    !Value(d[3], out ushort size) || !Value(d[4], out uint auxiliary) || !GameName(name) || !GameName(type) || !shape(kind, size) || read.Any(x => x.Name == name))
                    throw new InvalidDataException(damaged);
                read.Add(new(name, type, kind, size, auxiliary, read.Count));
            }
            return new ParcType(p.Key, read);
        }).ToArray();

        static bool Value<T>(JsonNode? n, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? value)
        {
            value = default;
            return n is JsonValue v && v.TryGetValue(out value) && value is not null;
        }
    }

    /// <summary>Every object must name an allowed type and every number be finite. limit bounds the objects.</summary>
    internal static void CheckRows(JsonNode rows, int limit, Func<string, bool> allowed, string tooMany, string unknown, string outOfRange)
    {
        int objects = 0;
        Walk(rows, top: true);
        void Walk(JsonNode? node, bool top = false)
        {
            switch (node)
            {
                case JsonObject o:
                    if (!top && ++objects > limit) throw new InvalidDataException(tooMany);
                    if (!top && (o["$type"] is not JsonValue v || !v.TryGetValue<string>(out var type) || !allowed(type))) throw new InvalidDataException(unknown);
                    foreach (var (_, value) in o) Walk(value);
                    break;
                case JsonArray a: foreach (var item in a) Walk(item); break;
                case JsonValue value when value.TryGetValue<double>(out double number) && !double.IsFinite(number): throw new InvalidDataException(outOfRange);
            }
        }
    }
}
