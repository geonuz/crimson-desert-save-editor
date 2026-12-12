using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

/// <summary>One item of a dye file: its key, its name when the file was written, and its dyed parts; none for an item in its own colors.</summary>
public sealed record DyeEntry(uint Item, string Name, DyePart[] Parts);

/// <summary>
/// Dye files (.cdse, <see cref="CdseFiles"/>): UTF-8 JSON, one entry per item. A file is data from someone else, so it is only parsed, every value must
/// fit its field, and what an item can take is checked again against the game's tables before it reaches the save
/// (<see cref="SaveDocument.PlanDyes"/>). Any damage reads as InvalidDataException.
/// </summary>
public static class DyeFiles
{
    private const string Format = CdseFiles.Dye;
    private const int Version = 1, MaxBytes = 4 << 20, MaxItems = 1000, MaxName = 200;

    public static void Write(string path, IEnumerable<DyeEntry> entries)
    {
        CdseFiles.Write(path, Json(Writable(entries), Format, indented: true));
    }

    // Only what Read takes back: one to MaxItems entries, grime within the save's int8.
    private static DyeEntry[] Writable(IEnumerable<DyeEntry> entries)
    {
        var list = entries.ToArray();
        if (list.Length is 0 or > MaxItems) throw new ArgumentException($"A dye file holds 1 to {MaxItems} items.", nameof(entries));
        if (list.Any(e => e.Parts.Any(p => p.Grime > sbyte.MaxValue))) throw new ArgumentException("Grime is 0 to 127.", nameof(entries));
        return list;
    }

    /// <summary>
    /// A dye code to paste in a message: the file's JSON without item names, deflated, in Base64 after <see cref="CodePrefix"/>.
    /// </summary>
    public static string ToCode(IEnumerable<DyeEntry> entries)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize))
            deflate.Write(Encoding.UTF8.GetBytes(Json(Writable(entries).Select(e => e with { Name = "" }), Format, indented: false)));
        return CodePrefix + Convert.ToBase64String(packed.ToArray());
    }
    public const string CodePrefix = "CDSE-DYE:";
    // A code is at most MaxBytes once whitespace is gone; a pasted one may be broken over lines, which this allows for twice over.
    private const int MaxCodeText = 2 * MaxBytes;

    /// <summary>Reads a code from <see cref="ToCode"/>; the prefix may be missing and whitespace or line breaks may split it.</summary>
    public static DyeEntry[] FromCode(string text)
    {
        // Bounded before anything is copied: a pasted text far beyond any code is refused as it is.
        if (text.Length > MaxCodeText) throw new InvalidDataException("Not a dye code.");
        string code = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
        if (code.StartsWith(CodePrefix, StringComparison.OrdinalIgnoreCase)) code = code[CodePrefix.Length..];
        if (code.Length is 0 or > MaxBytes) throw new InvalidDataException("Not a dye code.");
        byte[] packed;
        try { packed = Convert.FromBase64String(code); }
        catch (FormatException) { throw new InvalidDataException("Not a dye code."); }
        using var json = new MemoryStream();
        using var deflate = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        byte[] buffer = new byte[81920];
        while (true)
        {
            int read;
            try { read = deflate.Read(buffer); }
            catch (InvalidDataException) { throw new InvalidDataException("Not a dye code."); }
            if (read == 0) break;
            // Like a file, at most MaxBytes once unpacked.
            if (json.Length + read > MaxBytes) throw new InvalidDataException("The dye file is too large.");
            json.Write(buffer, 0, read);
        }
        return Read(json.ToArray());
    }

    private static string Json(IEnumerable<DyeEntry> entries, string format, bool indented)
    {
        var items = entries.Select(e => (JsonNode)new JsonObject
        {
            ["item"] = e.Item, ["name"] = e.Name.Length > 0 ? e.Name : null,
            ["parts"] = new JsonArray(e.Parts.Select(p =>
            {
                var part = new JsonObject { ["part"] = p.Part };
                if (p.Colored) part["color"] = $"#{p.R:X2}{p.G:X2}{p.B:X2}";
                if (p.Group != 0) part["group"] = p.Group;
                if (p.Texture != 0) part["material"] = p.Texture;
                if (p.Grime is byte grime) part["grime"] = grime;
                if (p.HideSymbol) part["hideEmblem"] = true;
                return (JsonNode)part;
            }).ToArray())
        }).ToArray();
        var root = new JsonObject { ["format"] = format, ["version"] = Version, ["items"] = new JsonArray(items) };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = indented, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public static DyeEntry[] Read(string path)
    {
        if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("The dye file is too large.");
        return Read(File.ReadAllBytes(path));
    }

    public static DyeEntry[] Read(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("The dye file is too large.");
        JsonObject? root;
        try { root = JsonNode.Parse(bytes) as JsonObject; }
        catch (JsonException e) { throw new InvalidDataException("Not a dye file.", e); }
        CdseFiles.Expect(root, Format, Version, "Not a dye file.", "This dye file needs a newer CDSE.");
        if (root["items"] is not JsonArray { Count: > 0 and <= MaxItems } items) throw Damaged();
        return items.Select(node =>
        {
            if (node is not JsonObject item || item["parts"] is not JsonArray { Count: <= Catalogs.GearCatalog.DyeParts } parts) throw Damaged();
            string name = Optional(item["name"], "");
            return new DyeEntry(Required<uint>(item["item"]), name.Length > MaxName ? name[..MaxName] : name,
                parts.Select(p => Part(p as JsonObject ?? throw Damaged())).ToArray());
        }).ToArray();
    }

    private static InvalidDataException Damaged() => new("The dye file is damaged.");
    // A value of the field's type; a number out of its range or of another kind is damage.
    private static T Required<T>(JsonNode? node) => node is JsonValue v && v.TryGetValue(out T? value) && value is not null ? value : throw Damaged();
    private static T Optional<T>(JsonNode? node, T missing) => node is null ? missing : Required<T>(node);

    private static DyePart Part(JsonObject part)
    {
        byte[] rgb = [];
        if (part["color"] is { } colorNode)
        {
            string color = Required<string>(colorNode);
            if (color.Length != 7 || color[0] != '#') throw Damaged();
            rgb = new byte[3];
            for (int i = 0; i < 3; i++)
                if (!byte.TryParse(color.AsSpan(1 + 2 * i, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb[i])) throw Damaged();
        }
        int index = Required<int>(part["part"]);
        if (index is < 0 or >= Catalogs.GearCatalog.DyeParts) throw Damaged();
        // The save keeps grime in an int8 (Dye: _grimeOpacity), so 0 to 127.
        byte? grime = part["grime"] is { } grimeNode ? Required<byte>(grimeNode) : null;
        if (grime > sbyte.MaxValue) throw Damaged();
        return new(index, rgb.Length > 0, rgb.ElementAtOrDefault(0), rgb.ElementAtOrDefault(1), rgb.ElementAtOrDefault(2), Optional(part["group"], 0u),
            Optional<ushort>(part["material"], 0), grime, Optional(part["hideEmblem"], false));
    }
}
