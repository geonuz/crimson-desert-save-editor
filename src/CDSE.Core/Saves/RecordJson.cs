using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

// ---- a save object as JSON and back, for house and shop files. Fixed and array fields follow their schema type; objects carry
// "$type". What names the file kind in messages ("house", "shop"). Texts adds text (kind 1) and pointed objects (kind 5), which
// a shop's gimmick rows hold and a house never does.
public sealed partial class SaveDocument
{
    internal static JsonObject ObjectJson(byte[] raw, SaveField o, string what, bool texts)
    {
        var json = new JsonObject { ["$type"] = o.ChildTypeName };
        foreach (var c in o.ChildFields.Where(c => c.Present))
            json[c.Name] = c.MetaKind switch
            {
                0 or 2 => ScalarJson(raw.AsSpan(c.StartOffset, c.EndOffset - c.StartOffset), c.TypeName),
                1 when texts => TextJson(raw.AsSpan(c.StartOffset + 4, c.EndOffset - c.StartOffset - 4)),
                3 => ArrayJson(raw.AsSpan(c.StartOffset, c.EndOffset - c.StartOffset), c.TypeName, c.MetaSize),
                4 => ObjectJson(raw, c, what, texts),
                5 when texts => ObjectJson(raw, c, what, texts),
                6 => new JsonArray(c.ListElements.Select(e => (JsonNode)ObjectJson(raw, e, what, texts)).ToArray()),
                _ => throw new InvalidDataException($"Unsupported {what} field {o.ChildTypeName}.{c.Name}."),
            };
        return json;
    }

    // Names and socket names are ASCII in the game; anything else is kept as hex, which a name never starts with.
    private static JsonNode TextJson(ReadOnlySpan<byte> bytes) =>
        bytes.IndexOfAnyExceptInRange((byte)0x20, (byte)0x7E) < 0 && !bytes.StartsWith("hex:"u8) ? Encoding.ASCII.GetString(bytes) : "hex:" + Convert.ToHexString(bytes);

    private static JsonArray ArrayJson(ReadOnlySpan<byte> bytes, string type, int size)
    {
        if (bytes.Length < 5 || bytes[0] != 0) throw new InvalidDataException("Unsupported array field.");
        int count = BinaryPrimitives.ReadInt32LittleEndian(bytes[1..]);
        if (5L + (long)count * size != bytes.Length) throw new InvalidDataException("Array field size mismatch.");
        var a = new JsonArray();
        for (int i = 0; i < count; i++) a.Add(ScalarJson(bytes.Slice(5 + i * size, size), type));
        return a;
    }

    private static readonly Dictionary<string, (int Count, bool Float)> Vectors = new(StringComparer.Ordinal)
    {
        ["int2"] = (2, false), ["int3"] = (3, false), ["int4"] = (4, false),
        ["float2"] = (2, true), ["float3"] = (3, true), ["float4"] = (4, true), ["Transform"] = (10, true),
    };

    private static JsonNode ScalarJson(ReadOnlySpan<byte> b, string type)
    {
        if (Vectors.TryGetValue(type, out var v) && b.Length == v.Count * 4)
        {
            var a = new JsonArray();
            for (int i = 0; i < v.Count; i++)
                a.Add(v.Float ? JsonValue.Create(BinaryPrimitives.ReadSingleLittleEndian(b[(i * 4)..])) : JsonValue.Create(BinaryPrimitives.ReadInt32LittleEndian(b[(i * 4)..])));
            return a;
        }
        if (type == "float" && b.Length == 4) return JsonValue.Create(BinaryPrimitives.ReadSingleLittleEndian(b));
        if (type == "bool" && b.Length == 1 && b[0] <= 1) return JsonValue.Create(b[0] == 1);
        bool signed = type.StartsWith("int", StringComparison.Ordinal);
        return b.Length switch
        {
            1 => signed ? JsonValue.Create((sbyte)b[0]) : JsonValue.Create(b[0]),
            2 => signed ? JsonValue.Create(BinaryPrimitives.ReadInt16LittleEndian(b)) : JsonValue.Create(BinaryPrimitives.ReadUInt16LittleEndian(b)),
            4 => signed ? JsonValue.Create(BinaryPrimitives.ReadInt32LittleEndian(b)) : JsonValue.Create(BinaryPrimitives.ReadUInt32LittleEndian(b)),
            8 => signed ? JsonValue.Create(BinaryPrimitives.ReadInt64LittleEndian(b)) : JsonValue.Create(BinaryPrimitives.ReadUInt64LittleEndian(b)),
            _ => JsonValue.Create("hex:" + Convert.ToHexString(b)),
        };
    }

    private static byte[] ScalarBytes(JsonNode? node, string type, int size, string where)
    {
        byte[] b = new byte[size];
        try
        {
            if (Vectors.TryGetValue(type, out var v) && size == v.Count * 4)
            {
                var a = node as JsonArray ?? throw new FormatException();
                if (a.Count != v.Count) throw new FormatException();
                for (int i = 0; i < v.Count; i++)
                    if (v.Float) BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(i * 4), a[i]!.GetValue<float>());
                    else BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(i * 4), a[i]!.GetValue<int>());
                return b;
            }
            var value = node as JsonValue ?? throw new FormatException();
            if (type == "float" && size == 4) { BinaryPrimitives.WriteSingleLittleEndian(b, value.GetValue<float>()); return b; }
            if (type == "bool" && size == 1) { b[0] = value.GetValue<bool>() ? (byte)1 : (byte)0; return b; }
            if (value.TryGetValue<string>(out var text))
            {
                if (!text.StartsWith("hex:", StringComparison.Ordinal)) throw new FormatException();
                byte[] raw = Convert.FromHexString(text[4..]);
                if (raw.Length != size) throw new FormatException();
                return raw;
            }
            bool signed = type.StartsWith("int", StringComparison.Ordinal);
            switch (size)
            {
                case 1: b[0] = signed ? unchecked((byte)value.GetValue<sbyte>()) : value.GetValue<byte>(); break;
                case 2: if (signed) BinaryPrimitives.WriteInt16LittleEndian(b, value.GetValue<short>()); else BinaryPrimitives.WriteUInt16LittleEndian(b, value.GetValue<ushort>()); break;
                case 4: if (signed) BinaryPrimitives.WriteInt32LittleEndian(b, value.GetValue<int>()); else BinaryPrimitives.WriteUInt32LittleEndian(b, value.GetValue<uint>()); break;
                case 8: if (signed) BinaryPrimitives.WriteInt64LittleEndian(b, value.GetValue<long>()); else BinaryPrimitives.WriteUInt64LittleEndian(b, value.GetValue<ulong>()); break;
                default: throw new FormatException();
            }
            return b;
        }
        catch (Exception e) when (e is FormatException or InvalidOperationException or OverflowException or ArgumentException or NullReferenceException)
        {
            throw new InvalidDataException($"Value {where} does not fit {type}.");
        }
    }

    internal static byte[] ObjectBytes(ParcLayout layout, JsonObject row, int start, string what, bool texts)
    {
        using var output = new MemoryStream();
        WriteObject(output, start, layout, row, what, texts);
        return output.ToArray();
    }

    private static readonly byte[] ListPadding = new byte[13];

    private static SortedSet<string> UsedTypes(JsonNode? node)
    {
        var used = new SortedSet<string>(StringComparer.Ordinal);
        void Walk(JsonNode? current)
        {
            if (current is JsonObject o)
            {
                if (o["$type"] is JsonValue v && v.TryGetValue<string>(out var type)) used.Add(type);
                foreach (var (_, value) in o) Walk(value);
            }
            else if (current is JsonArray a) foreach (var value in a) Walk(value);
        }
        Walk(node);
        return used;
    }

    // The object layout RecordLists.ObjectBytes writes, with arrays (kind 3) as well: 00, u32 count, the elements.
    private static void WriteObject(MemoryStream s, int start, ParcLayout layout, JsonObject value, string what, bool texts)
    {
        string typeName = value["$type"] is JsonValue typeValue && typeValue.TryGetValue<string>(out var named) ? named : throw new InvalidDataException($"A {what} object has no type.");
        int typeIndex = layout.TypeIndex(typeName);
        var type = layout.Types[typeIndex];
        foreach (var (name, _) in value)
            if (name != "$type" && !type.Fields.Any(f => f.Name == name)) throw new InvalidDataException($"{typeName} has no field {name}.");
        int maskSize = type.MaskSize;
        Span<byte> mask = maskSize <= 64 ? stackalloc byte[maskSize] : new byte[maskSize];
        mask.Clear();
        foreach (var f in type.Fields) if (value.ContainsKey(f.Name)) mask[f.Index / 8] |= (byte)(1 << (f.Index % 8));
        void U16(int x) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, checked((ushort)x)); s.Write(b); }
        void U32(long x) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, checked((uint)x)); s.Write(b); }
        void Object(JsonNode? node, string where) =>
            WriteObject(s, start, layout, node as JsonObject ?? throw new InvalidDataException($"Value {where} is not an object."), what, texts);
        U16(maskSize); s.Write(mask); U16(typeIndex); s.WriteByte(0);
        Span<byte> max = stackalloc byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(max, ulong.MaxValue); s.Write(max);
        long payload = s.Position + 4;
        U32(start + payload); U32(0);
        foreach (var f in type.Fields)
        {
            if (!value.TryGetPropertyValue(f.Name, out var node)) { if (f.Kind is 3 or 6 or 7) s.WriteByte(1); continue; }
            string where = typeName + "." + f.Name;
            switch (f.Kind)
            {
                case 0 or 2 when f.Size > 0: s.Write(ScalarBytes(node, f.TypeName, f.Size, where)); break;
                case 1 when texts:
                    string text = node is JsonValue t && t.TryGetValue<string>(out var x) ? x : throw new InvalidDataException($"Value {where} is not text.");
                    byte[] bytes;
                    try { bytes = text.StartsWith("hex:", StringComparison.Ordinal) ? Convert.FromHexString(text[4..]) : Encoding.ASCII.GetBytes(text); }
                    catch (FormatException) { throw new InvalidDataException($"Value {where} is not text."); }
                    if (f.Size == 0 || bytes.Length % f.Size != 0 || text.Any(c => c > 0x7E)) throw new InvalidDataException($"Value {where} is not text.");
                    U32(bytes.Length / f.Size); s.Write(bytes);
                    break;
                case 3:
                    var items = node as JsonArray ?? throw new InvalidDataException($"Value {where} is not a list.");
                    s.WriteByte(0); U32(items.Count);
                    foreach (var item in items) s.Write(ScalarBytes(item, f.TypeName, f.Size, where));
                    break;
                case 4: Object(node, where); break;
                case 5 when texts: s.WriteByte(1); Object(node, where); break;
                case 6:
                    var rows = node as JsonArray ?? throw new InvalidDataException($"Value {where} is not a list.");
                    s.WriteByte(0); U32(rows.Count); s.Write(ListPadding);
                    foreach (var r in rows) Object(r, where);
                    break;
                default: throw new InvalidDataException($"Unsupported {what} field {where}.");
            }
        }
        U32(s.Position - payload);
    }
}
