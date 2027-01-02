using System.Buffers.Binary;

namespace CDSE.Core.Saves;

internal sealed record ScalarValue(string Type, int Size, ulong Value, uint[]? Elements = null)
{
    internal static ScalarValue Remove { get; } = new("", 0, 0);
}
/// <summary>This exact dictionary as a row's change takes the row out of the list.</summary>
internal static class ListRow
{
    internal static Dictionary<string, ScalarValue> Delete { get; } = [];
}
internal sealed record ListEdit(SaveField Field, string Type, string Key, Dictionary<uint, Dictionary<string, ScalarValue>> Changes,
    Func<byte[], ParcType, SaveField, Dictionary<string, ReadOnlyMemory<byte>>>? Salvage = null);

internal static class RecordLists
{
    internal static IEnumerable<(int Start, int End, Func<int, byte[]> Encode)> Regions(byte[] raw, ParcLayout layout, IEnumerable<ListEdit> edits)
    {
        foreach (var edit in edits)
        {
            var field = edit.Field;
            if (!field.Present) throw new InvalidDataException("Cannot edit an absent record list.");
            int index = layout.TypeIndex(edit.Type);
            var type = layout.Types[index];
            // Rewriting nothing must give back the same bytes. Salvaged rows change by design.
            if (edit.Salvage is null && !Encode(raw, edit with { Changes = [] }, type, index, field.StartOffset)
                .AsSpan().SequenceEqual(raw.AsSpan(field.StartOffset, field.EndOffset - field.StartOffset)))
                throw new InvalidDataException("Record list does not round-trip.");
            yield return (field.StartOffset, field.EndOffset, start => Encode(raw, edit, type, index, start));
        }
    }

    internal static byte[] RewriteRegions(byte[] raw, Func<int, byte[]> bufferForEdit, IEnumerable<(int Start, int End, Func<int, byte[]> Encode)> regions)
    {
        var replacements = new List<(int Start, int End, byte[] Value)>();
        int delta = 0, previous = 0;
        foreach (var (start, end, encode) in regions.OrderBy(r => r.Start))
        {
            if (start < previous || end < start || end > raw.Length) throw new InvalidDataException("Invalid replacement boundaries.");
            byte[] value = encode(checked(start + delta));
            replacements.Add((start, end, value));
            delta = checked(delta + value.Length - (end - start)); previous = end;
        }
        return replacements.Count == 0 ? raw : Relocate(raw, replacements, bufferForEdit);
    }

    internal static byte[] Rewrite(byte[] raw, ParcLayout layout, Func<int, byte[]> bufferForEdit, params ListEdit[] edits)
        => RewriteRegions(raw, bufferForEdit, Regions(raw, layout, edits));

    internal static Dictionary<string, ReadOnlyMemory<byte>>? Fields(byte[] raw, ParcType type, SaveField record)
    {
        var values = new Dictionary<string, ReadOnlyMemory<byte>>();
        int cursor = record.ChildPayloadOffset + 4, end = record.EndOffset - 4;
        for (int i = 0; i < type.Fields.Count; i++)
        {
            var f = type.Fields[i];
            bool present = (raw[record.StartOffset + 2 + i / 8] & (1 << (i % 8))) != 0;
            int size = f.Size;
            if (f.Kind == 3)
            {
                if (cursor >= end || raw[cursor] != (present ? 0 : 1)) return null;
                if (!present) { cursor++; continue; }
                if (cursor + 5 > end) return null;
                long total = 5L + BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(cursor + 1)) * (long)f.Size;
                if (total > end - cursor) return null;
                size = (int)total;
            }
            else if (!present) continue;
            else if (f.Kind is not 0 and not 2 || size <= 0 || cursor + size > end) return null;
            if (!values.TryAdd(f.Name, raw.AsMemory(cursor, size))) throw new InvalidDataException($"{type.Name} names {f.Name} twice.");
            cursor += size;
        }
        return cursor == end ? values : null;
    }

    /// <summary>The elements of a fixed-size array: [0][u32 count][elements]. None when the field is absent.</summary>
    internal static ReadOnlySpan<byte> Elements(byte[] raw, SaveField field, string type, int size)
    {
        if (field.TypeName != type || field.MetaKind != 3 || field.MetaSize != size) throw new InvalidDataException($"Unsupported array field: {field.Name}");
        return field.Present ? Elements(raw.AsSpan(field.StartOffset, field.EndOffset - field.StartOffset), size) : [];
    }

    internal static ReadOnlySpan<byte> Elements(ReadOnlySpan<byte> array, int size)
    {
        if (array.Length < 5 || array[0] != 0) throw new InvalidDataException("Unsupported array field.");
        if (5L + BinaryPrimitives.ReadUInt32LittleEndian(array[1..]) * size != array.Length) throw new InvalidDataException("Array field size mismatch.");
        return array[5..];
    }

    // A block field that was absent also needs its bit in the block's mask.
    internal static (int Start, int End, Func<int, byte[]> Encode) Presence(byte[] raw, ParcLayout layout, string block, SaveField field)
    {
        int at = layout.Blocks.Single(b => b.Name == block).Offset + 2 + field.FieldIndex / 8;
        byte mask = (byte)(raw[at] | 1 << (field.FieldIndex % 8));
        return (at, at + 1, _ => [mask]);
    }

    // The count must head the list and the last row end it, or the count and the new rows would land elsewhere.
    internal static void RequireRows(byte[] raw, SaveField list)
    {
        var rows = list.ListElements;
        if (!list.Present || raw[list.StartOffset] != 0 || BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(list.StartOffset + 1)) != rows.Length ||
            (rows.Length > 0 ? rows[^1].EndOffset : list.StartOffset + ParcReader.ListHeaderSize) != list.EndOffset)
            throw new InvalidDataException($"{list.Name} does not end with its last row.");
    }

    /// <summary>Takes rows out of a present list and adds others after the last one; the rows between stay as they are.</summary>
    internal static List<(int Start, int End, Func<int, byte[]> Encode)> ReplaceRows(byte[] raw, SaveField list, IReadOnlyCollection<SaveField> remove, int added = 0, Func<int, byte[]>? encode = null)
    {
        RequireRows(raw, list);
        byte[] count = BitConverter.GetBytes(list.ListElements.Length - remove.Count + added);
        List<(int Start, int End, Func<int, byte[]> Encode)> regions = [(list.StartOffset + 1, list.StartOffset + 5, _ => count), .. remove.Select(r => (r.StartOffset, r.EndOffset, (Func<int, byte[]>)(_ => [])))];
        if (encode is not null) regions.Add((list.EndOffset, list.EndOffset, encode));
        return regions;
    }

    internal static byte[] ArrayBytes(uint[] elements)
    {
        byte[] bytes = new byte[5 + elements.Length * 4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(1), elements.Length);
        for (int i = 0; i < elements.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(5 + i * 4), elements[i]);
        return bytes;
    }

    private static uint Identity(byte[] raw, SaveField field)
    {
        if (!field.Present) throw new InvalidDataException("Missing record identity.");
        return checked((uint)field.Scalar(raw, field.TypeName, 4));
    }

    private static byte[] Integer(ScalarValue value)
    {
        byte[] bytes = new byte[value.Size is 1 or 2 or 4 or 8 ? value.Size : throw new InvalidDataException("Unsupported record scalar.")];
        switch (value.Size)
        {
            case 1: bytes[0] = checked((byte)value.Value); break;
            case 2: BinaryPrimitives.WriteUInt16LittleEndian(bytes, checked((ushort)value.Value)); break;
            case 4: BinaryPrimitives.WriteUInt32LittleEndian(bytes, checked((uint)value.Value)); break;
            case 8: BinaryPrimitives.WriteUInt64LittleEndian(bytes, value.Value); break;
        }
        return bytes;
    }

    private static byte[] Encode(byte[] raw, ListEdit edit, ParcType type, int typeIndex, int start)
    {
        var field = edit.Field;
        // An indexed list's ids would be lost in rows rebuilt from their fields.
        if (field.MetaKind != 6) throw new InvalidDataException("Unsupported record list.");
        var records = new Dictionary<uint, SaveField?>();
        foreach (var row in field.Elements(type.Name))
            if (!records.TryAdd(Identity(raw, row.ChildFields.Named(edit.Key)), row)) throw new InvalidDataException($"Two {type.Name} rows have one {edit.Key}.");
        foreach (uint key in edit.Changes.Where(p => ReferenceEquals(p.Value, ListRow.Delete)).Select(p => p.Key)) records.Remove(key);
        foreach (uint key in edit.Changes.Where(p => !ReferenceEquals(p.Value, ListRow.Delete)).Select(p => p.Key).Except(records.Keys).Order())
            records.Add(key, null);
        return ListBytes(start, type, typeIndex, records.Select(pair =>
        {
            var (key, record) = pair;
            var values = record is null ? [] : Fields(raw, type, record) ?? edit.Salvage?.Invoke(raw, type, record) ?? throw new InvalidDataException("Unsupported inline record fields.");
            if (edit.Changes.TryGetValue(key, out var changes))
                foreach (var (name, value) in changes)
                {
                    var f = type.Fields.FirstOrDefault(f => f.Name == name) ?? throw new InvalidDataException($"{type.Name} has no field {name}.");
                    if (value == ScalarValue.Remove) { values.Remove(name); continue; }
                    if (f.TypeName != value.Type || f.Size != value.Size || (value.Elements is null ? f.Kind is not 0 and not 2 : f.Kind != 3 || f.Size != 4))
                        throw new InvalidDataException("Record scalar schema changed.");
                    values[name] = value.Elements is null ? Integer(value) : ArrayBytes(value.Elements);
                }
            return values;
        }));
    }

    internal static byte[] ListHeader(int count)
    {
        byte[] header = new byte[ParcReader.ListHeaderSize];
        FillListHeader(header, count);
        return header;
    }

    internal static void WriteListHeader(MemoryStream output, int count)
    {
        Span<byte> header = stackalloc byte[ParcReader.ListHeaderSize];
        FillListHeader(header, count);
        output.Write(header);
    }

    private static void FillListHeader(Span<byte> header, int count)
    {
        header.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(header[1..], checked((uint)count));
    }

    private static void WriteU16(MemoryStream output, int value) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, checked((ushort)value)); output.Write(b); }
    private static void WriteU32(MemoryStream output, long value) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, checked((uint)value)); output.Write(b); }
    private static void WriteU64(MemoryStream output, ulong value) { Span<byte> b = stackalloc byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(b, value); output.Write(b); }

    // The address points at the zero word that starts the payload; the trailing size includes that word.
    internal static long WriteObjectHeader<T>(MemoryStream output, int start, ParcType type, int typeIndex,
        T fields, Func<T, string, bool> present)
    {
        int maskSize = type.MaskSize;
        Span<byte> mask = maskSize <= 64 ? stackalloc byte[maskSize] : new byte[maskSize];
        mask.Clear();
        foreach (var f in type.Fields) if (present(fields, f.Name)) mask[f.Index / 8] |= (byte)(1 << (f.Index % 8));
        WriteU16(output, maskSize); output.Write(mask); WriteU16(output, typeIndex);
        output.WriteByte(0); WriteU64(output, ulong.MaxValue);
        long payload = output.Position + 4;
        WriteU32(output, start + payload);
        WriteU32(output, 0);
        return payload;
    }

    private static void WriteRow(MemoryStream output, int start, ParcType type, int typeIndex, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> values)
    {
        long payload = WriteObjectHeader(output, start, type, typeIndex, values, static (fields, name) => fields.ContainsKey(name));
        for (int i = 0; i < type.Fields.Count; i++)
            if (values.TryGetValue(type.Fields[i].Name, out var value)) output.Write(value.Span);
            else if (type.Fields[i].Kind == 3) output.WriteByte(1);
        WriteU32(output, output.Position - payload);
    }

    // A kind 4 field. The schema field does not name its type.
    internal sealed record Nested(string Type, IReadOnlyDictionary<string, object> Values);

    // Values: bytes for fixed fields, a Nested for objects, a Nested[] for object lists. Absent lists keep their 01 marker.
    internal static byte[] ObjectBytes(ParcLayout layout, Nested value, int start)
    {
        using var output = new MemoryStream();
        WriteObject(output, start, layout, value);
        return output.ToArray();
    }

    private static void WriteObject(MemoryStream output, int start, ParcLayout layout, Nested value)
    {
        int typeIndex = layout.TypeIndex(value.Type);
        var type = layout.Types[typeIndex];
        if (value.Values.Keys.Any(name => !type.Fields.Any(f => f.Name == name))) throw new InvalidDataException($"{value.Type} has no such field.");
        long payload = WriteObjectHeader(output, start, type, typeIndex, value.Values, static (fields, name) => fields.ContainsKey(name));
        foreach (var f in type.Fields)
        {
            if (!value.Values.TryGetValue(f.Name, out var field))
            {
                if (f.Kind is 3 or 6 or 7) output.WriteByte(1);
                continue;
            }
            switch (f.Kind, field)
            {
                case (0 or 2, byte[] bytes) when bytes.Length == f.Size && f.Size > 0: output.Write(bytes); break;
                case (4, Nested nested): WriteObject(output, start, layout, nested); break;
                case (6, Nested[] rows):
                    WriteListHeader(output, rows.Length);
                    foreach (var row in rows) WriteObject(output, start, layout, row);
                    break;
                default: throw new InvalidDataException($"Unsupported value for {value.Type}.{f.Name}.");
            }
        }
        WriteU32(output, output.Position - payload);
    }

    internal static byte[] RowBytes(int start, ParcType type, int typeIndex, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> values)
    {
        using var output = new MemoryStream();
        WriteRow(output, start, type, typeIndex, values);
        return output.ToArray();
    }

    internal static byte[] ListBytes(int start, ParcType type, int typeIndex, IEnumerable<Dictionary<string, ReadOnlyMemory<byte>>> rows)
    {
        using var output = new MemoryStream();
        WriteListHeader(output, 0);
        int count = 0;
        foreach (var row in rows) { WriteRow(output, start, type, typeIndex, row); count++; }
        byte[] bytes = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(1), count);
        return bytes;
    }

    private static int UpperBound(int[] sorted, int value)
    {
        int low = 0, high = sorted.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (sorted[middle] <= value) low = middle + 1; else high = middle;
        }
        return low;
    }

    // Everything after the schema moves, so every record address, block offset and the stream size move with it.
    internal static byte[] AddTypes(byte[] raw, IReadOnlyList<ParcType> types)
    {
        if (types.Count == 0) return raw;
        var layout = ParcLayout.Parse(raw);
        var (pointers, _, _) = ParcReader.Validate(raw, layout);
        byte[] added = types.SelectMany(ParcLayout.TypeBytes).ToArray();
        int shift = added.Length, end = layout.SchemaEnd;
        if (layout.Types.Count + types.Count > ushort.MaxValue || raw.Length > Array.MaxLength - shift) throw new InvalidDataException("Too many schema types.");
        byte[] result = new byte[raw.Length + shift];
        raw.AsSpan(0, end).CopyTo(result);
        added.CopyTo(result, end);
        raw.AsSpan(end).CopyTo(result.AsSpan(end + shift));
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(ParcLayout.TypeCountOffset), (ushort)(layout.Types.Count + types.Count));
        void Move(int position) => BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(position + shift), checked(BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(position)) + shift));
        foreach (int pointer in pointers) Move(pointer);
        for (int i = 0; i < layout.Blocks.Count; i++) Move(end + 12 + 20 * i + 12);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(end + shift + 8), result.Length);
        return result;
    }

    // Table entry: type, two FFFFFFFF, start, size.
    internal static byte[] AddBlock(byte[] raw, string name, string before, Func<int, byte[]> encode)
    {
        var layout = ParcLayout.Parse(raw);
        if (layout.Has(name)) throw new InvalidDataException($"The save already has a {name} block.");
        int type = layout.TypeIndex(name);
        var next = layout.Blocks.FirstOrDefault(b => b.Name == before) ?? throw new InvalidDataException($"The save has no {before} block.");
        var (pointers, _, _) = ParcReader.Validate(raw, layout);
        int table = layout.SchemaEnd + 12, entry = table + 20 * next.Index, at = next.Offset;
        byte[] block = encode(at + 20);
        if (block.Length == 0 || raw.Length > Array.MaxLength - 20 - block.Length) throw new InvalidDataException("Invalid new block.");
        byte[] result = new byte[raw.Length + 20 + block.Length];
        raw.AsSpan(0, entry).CopyTo(result);
        raw.AsSpan(entry, at - entry).CopyTo(result.AsSpan(entry + 20));
        block.CopyTo(result, at + 20);
        raw.AsSpan(at).CopyTo(result.AsSpan(at + 20 + block.Length));
        int Moved(int position) => position < entry ? position : position < at ? position + 20 : position + 20 + block.Length;
        void Write(int position, int value) => BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(position), value);
        foreach (int pointer in pointers) Write(Moved(pointer), Moved(pointer + 4));
        for (int i = 0; i < layout.Blocks.Count; i++) Write(table + 20 * (i < next.Index ? i : i + 1) + 12, Moved(layout.Blocks[i].Offset));
        Write(entry, type); Write(entry + 4, -1); Write(entry + 8, -1); Write(entry + 12, at + 20); Write(entry + 16, block.Length);
        Write(layout.SchemaEnd + 4, layout.Blocks.Count + 1);
        Write(layout.SchemaEnd + 8, result.Length);
        return result;
    }

    // Points every record address, record size, block bound and the stream size at where its target moved.
    internal static byte[] Relocate(byte[] raw, IReadOnlyList<(int Start, int End, byte[] Value)> regions, Func<int, byte[]> bufferForEdit)
    {
        var layout = ParcLayout.Parse(raw);
        var (pointers, sizes, _) = ParcReader.Validate(raw, layout);
        int table = checked(layout.SchemaEnd + 12), cursor = 0;
        int[] starts = new int[regions.Count], ends = new int[regions.Count];
        long[] shifts = new long[regions.Count + 1];
        for (int i = 0; i < regions.Count; i++)
        {
            var (start, end, value) = regions[i];
            if (start < cursor || end < start || end > raw.Length || start < table + 20L * layout.Blocks.Count || (i > 0 && start == starts[i - 1]))
                throw new InvalidDataException("Overlapping or invalid record replacements.");
            (starts[i], ends[i], cursor) = (start, end, end);
            shifts[i + 1] = shifts[i] + value.Length - (end - start);
        }
        long length = raw.Length + shifts[^1];
        if (length <= 0 || length > Array.MaxLength) throw new InvalidDataException("Invalid relocated stream size.");
        byte[] result = bufferForEdit((int)length);
        // An edit that builds on its own candidate may be handed that same buffer back.
        if (ReferenceEquals(result, raw)) result = new byte[length];
        cursor = 0;
        int written = 0;
        for (int i = 0; i < regions.Count; i++)
        {
            var (start, end, value) = regions[i];
            raw.AsSpan(cursor, start - cursor).CopyTo(result.AsSpan(written));
            written += start - cursor;
            value.CopyTo(result, written);
            written += value.Length;
            cursor = end;
        }
        raw.AsSpan(cursor).CopyTo(result.AsSpan(written));

        bool Inside(int position)
        {
            int region = UpperBound(starts, position);
            return region != 0 && position < ends[region - 1];
        }
        int Moved(int position)
        {
            long moved = position + shifts[UpperBound(ends, position)];
            if (moved < 0 || moved > length) throw new InvalidDataException("Invalid relocated address.");
            return (int)moved;
        }
        void Write(int position, int value)
        {
            if (position > length - 4) throw new InvalidDataException("Relocation outside the stream.");
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(position), value);
        }
        for (int i = 0; i < pointers.Length; i++)
        {
            int pointer = pointers[i], payload = pointer + 4, size = sizes[i];
            if ((!Inside(pointer) || !Inside(size)) && Inside(payload)) throw new InvalidDataException("A record reaches into a replaced range.");
            if (!Inside(pointer)) Write(Moved(pointer), Moved(payload));
            if (!Inside(size)) Write(Moved(size), Moved(size) - Moved(payload));
        }
        for (int i = 0; i < layout.Blocks.Count; i++)
        {
            var block = layout.Blocks[i];
            int start = Moved(block.Offset), end = Moved(block.Offset + block.Size), entry = table + 20 * i;
            if (end < start) throw new InvalidDataException("Invalid relocated block size.");
            Write(entry + 12, start);
            Write(entry + 16, end - start);
        }
        Write(layout.SchemaEnd + 8, (int)length);
        return result;
    }
}
