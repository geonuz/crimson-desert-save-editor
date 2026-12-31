using System.Numerics;
using System.Runtime.InteropServices;
using CDSE.Core.Archives;
using CDSE.Core.Binary;

namespace CDSE.Core.Characters;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct MeshBox(Vector3 Min, Vector3 Size);

// Two nodes in a row are the corners of a box, or of a triangle whose third corner is the next node.
// Link of the first: its triangle's index, -1 for a box; of the second: where to go on, -1 at the end.
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct MeshNode(Vector3 Corner, int Link);

// A vertex as the file has it.
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct MeshVertex
{
    public const int Influences = 6;
    private const double PositionScale = 32767, NormalScale = 511.5;
    private const int SlotBits = 10, SlotMask = 1023, SlotsPerWord = 3, FourInfluences = 63;
    private const uint FacesBack = 0x40000000;

    private readonly ushort x, y, z, unknown;
    public readonly Half U, V, U2, V2;
    private readonly uint normal, slotsLow, slotsHigh;
    private readonly ulong weights;
    public readonly byte Red, Green, Blue;
    private readonly byte pin;

    // In double precision, so that rounding happens once, when a vertex is packed for the graphics card.
    public (double X, double Y, double Z) Position(in MeshBox box) => (
        box.Min.X + x / PositionScale * box.Size.X,
        box.Min.Y + y / PositionScale * box.Size.Y,
        box.Min.Z + z / PositionScale * box.Size.Z);

    public (double X, double Y, double Z) Normal
    {
        get
        {
            double nx = ((normal >> 10) & 1023) / NormalScale - 1, ny = ((normal >> 20) & 1023) / NormalScale - 1;
            double nz = Math.Sqrt(Math.Max(0, 1 - nx * nx - ny * ny));
            return (nx, ny, (normal & FacesBack) != 0 ? -nz : nz);
        }
    }

    // The bones a vertex follows, as indices into the palette of its mesh, and how much; the shares add up to 1.
    public void Skin(Span<int> bones, Span<double> shares)
    {
        int used = (pin & FourInfluences) < FourInfluences ? 4 : Influences;
        int sum = 0;
        for (int i = 0; i < used; i++) sum += Weight(i);
        for (int i = 0; i < Influences; i++)
        {
            int weight = sum == 0 ? (i == 0 ? 1 : 0) : i < used ? Weight(i) : 0;
            uint word = i < SlotsPerWord ? slotsLow : slotsHigh;
            bones[i] = weight == 0 ? 0 : (int)(word >> (SlotBits * (i % SlotsPerWord))) & SlotMask;
            shares[i] = weight / (double)Math.Max(sum, 1);
        }
    }

    private int Weight(int i) => (byte)(weights >> (8 * i));
}

public sealed record MeshPart(string Name, MeshBox Box, MeshVertex[] Vertices, ushort[] Indices);

// A skinned model (.pac). Everything stays in game space: left-handed, Y up, metres.
public sealed class CharacterMesh
{
    private const int HeaderSize = 0x50, SectionTable = 0x10, SectionCount = 8, BoxSize = 24, NodeSize = 16, VertexSize = 40;
    private const uint HasOwnBones = 1, NeverPressed = 0x10, Presses = 0x2000;

    public required IReadOnlyList<MeshPart> Parts { get; init; }
    public required int Levels { get; init; }
    // Checksums of bone names; vertices refer to bones by their place here.
    public required IReadOnlyList<uint> Palette { get; init; }
    // Bones that only this model has, with their matrices at rest (row vectors).
    public required IReadOnlyDictionary<string, Matrix4x4> OwnBones { get; init; }
    // Convex shapes of planes (distance, normal). What other models have inside one is not drawn; inside is dot(normal, p) + distance < 0.
    public required IReadOnlyList<Vector4[]> Cuts { get; init; }
    // Points on the skin below which clothes are not pressed.
    public required IReadOnlyList<MeshNode[]> Points { get; init; }
    // The simple mesh that presses on other models, empty if this one does not.
    public required MeshBox PressBox { get; init; }
    public required MeshNode[] Press { get; init; }
    public required bool Firm { get; init; }

    // The sections are compressed one by one; the result has the same layout with every section uncompressed.
    public static byte[] Unpack(ReadOnlySpan<byte> packed, int length)
    {
        if (packed.Length < HeaderSize || length < HeaderSize) throw new InvalidDataException("Truncated model.");
        byte[] model = new byte[length];
        packed[..SectionTable].CopyTo(model);
        var table = new ByteReader(packed[SectionTable..HeaderSize]);
        var sections = new ByteReader(packed[HeaderSize..]);
        int at = HeaderSize;
        for (int i = 0; i < SectionCount; i++)
        {
            int stored = table.Count(), size = table.Count();
            if (size > length - at) throw new InvalidDataException("Model sections exceed the declared length.");
            BitConverter.TryWriteBytes(model.AsSpan(SectionTable + i * 8 + 4), size);
            if (size == 0) continue;
            var data = sections.Take(stored == 0 ? size : stored);
            Compression.Decode(data, stored == 0 ? 0 : 2, model.AsSpan(at, size));
            at += size;
        }
        if (at != length || sections.Remaining != 0) throw new InvalidDataException("Model length mismatch.");
        return model;
    }

    // bones: checksums of the bone names of the skeletons this model may hang on. head: heads carry more after their physics.
    public static CharacterMesh Parse(ReadOnlySpan<byte> model, IReadOnlySet<uint> bones, bool head, int level = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        var file = new ByteReader(model);
        file.Take(SectionTable + 4);
        int length = file.Count();
        file.Take(HeaderSize - file.Position);
        var section = file.Take(length);

        var reader = new ByteReader(section);
        uint flags = reader.U32();
        int levels = reader.U8();
        if (levels == 0) throw new InvalidDataException("A model without levels of detail.");
        level = Math.Min(level, levels - 1);
        var vertexStarts = new int[levels];
        var indexStarts = new int[levels];
        for (int i = 0; i < levels; i++) vertexStarts[i] = reader.Count();
        for (int i = 0; i < levels; i++) indexStarts[i] = reader.Count();
        var parts = ReadParts(model, ref reader, level, vertexStarts[level], indexStarts[level]);

        int body = reader.Position, bonesAt = -1, after = body;
        var own = new Dictionary<string, Matrix4x4>(StringComparer.Ordinal);
        if ((flags & HasOwnBones) != 0) (bonesAt, after, own) = FindOwnBones(section, body);
        var known = new HashSet<uint>(bones);
        foreach (string name in own.Keys) known.Add(Hash(name));
        var (paletteAt, palette, cuts, points) = FindPalette(section, after, known, head);
        var (box, press) = (flags & Presses) != 0 ? FindPress(section, body, bonesAt < 0 ? paletteAt : bonesAt) : (default, []);
        return new()
        {
            Parts = parts, Levels = levels, Palette = palette, OwnBones = own, Cuts = cuts, Points = points,
            PressBox = box, Press = press, Firm = (flags & NeverPressed) != 0,
        };
    }

    // Whether a tree can be followed to its end.
    public static bool IsWhole(ReadOnlySpan<MeshNode> nodes)
    {
        long at = 0;
        for (int steps = 0; at != -1; steps++)
        {
            if (at < 0 || 2 * at + 1 >= nodes.Length || steps > nodes.Length) return false;
            int leaf = nodes[(int)(2 * at)].Link;
            if (leaf < -1 || leaf >= nodes.Length) return false;
            at = leaf == -1 ? at + 1 : nodes[(int)(2 * at + 1)].Link;
        }
        return true;
    }

    private static List<MeshPart> ReadParts(ReadOnlySpan<byte> model, ref ByteReader reader, int level, int vertexAt, int indexAt)
    {
        var parts = new List<MeshPart>();
        int count = reader.U16();
        for (int i = 0; i < count; i++)
        {
            string name = ByteReader.Utf8(reader.Take(reader.U8()));
            reader.Take(reader.U8());
            reader.Take(11);
            var box = MemoryMarshal.Read<MeshBox>(reader.Take(BoxSize));
            int levels = reader.U8();
            reader.Take(4);
            var vertexCounts = MemoryMarshal.Cast<byte, ushort>(reader.Take(levels * sizeof(ushort)));
            var indexCounts = MemoryMarshal.Cast<byte, uint>(reader.Take(levels * sizeof(uint)));
            if (level >= levels) continue;
            var vertices = Slice<MeshVertex>(model, vertexAt, vertexCounts[level], VertexSize);
            var indices = Slice<ushort>(model, indexAt, indexCounts[level], sizeof(ushort));
            if (indices.Length % 3 != 0) throw new InvalidDataException("Incomplete model triangle.");
            foreach (ushort index in indices)
                if (index >= vertices.Length) throw new InvalidDataException("Model triangle outside its part.");
            vertexAt += vertices.Length * VertexSize;
            indexAt += indices.Length * sizeof(ushort);
            parts.Add(new(name, box, vertices, indices));
        }
        return parts;
    }

    private static T[] Slice<T>(ReadOnlySpan<byte> data, int at, uint count, int size) where T : struct
    {
        if (at < 0 || at > data.Length || count > (data.Length - at) / size) throw new InvalidDataException("Truncated model geometry.");
        return MemoryMarshal.Cast<byte, T>(data.Slice(at, (int)count * size)).ToArray();
    }

    private static uint Hash(string name) => GameChecksum.Calculate(System.Text.Encoding.UTF8.GetBytes(name));

    // No offset says where the bones, the palette and the pressing mesh are, so each is found by what only it can look like.
    private static (int Start, int End, Dictionary<string, Matrix4x4> Bones) FindOwnBones(ReadOnlySpan<byte> section, int from)
    {
        const int maxBones = 299, maxName = 63, matrixSize = 64, afterName = 300;
        for (int start = from; start <= section.Length - 12; start++)
        {
            var reader = new ByteReader(section[start..]);
            uint count = reader.U32();
            if (count is 0 or > maxBones) continue;
            var bones = new Dictionary<string, Matrix4x4>(StringComparer.Ordinal);
            uint read = 0;
            for (; read < count && reader.Remaining >= 5; read++)
            {
                uint hash = reader.U32();
                int size = reader.U8();
                if (size is 0 or > maxName || size + afterName > reader.Remaining) break;
                var name = reader.Take(size);
                if (GameChecksum.Calculate(name) != hash) break;
                bones[ByteReader.Utf8(name)] = MemoryMarshal.Read<Matrix4x4>(reader.Take(afterName)[4..(4 + matrixSize)]);
            }
            if (read == count) return (start, start + reader.Position, bones);
        }
        throw new InvalidDataException("The model's own bones were not found.");
    }

    // A count and that many bone checksums, followed by the extras up to the end of the section.
    private static (int Start, uint[] Palette, List<Vector4[]> Cuts, List<MeshNode[]> Points) FindPalette(
        ReadOnlySpan<byte> section, int from, HashSet<uint> known, bool head)
    {
        const int maxPalette = 1023, minWithStrangers = 4;
        const double maxStrangers = 0.2;
        (int Start, uint[] Palette, List<Vector4[]>, List<MeshNode[]>)? withStrangers = null, bare = null;
        for (int start = from; start < section.Length - 5; start++)
        {
            int count = section[start] | section[start + 1] << 8;
            if (count is 0 or > maxPalette || count * 4 > section.Length - start - 2) continue;
            var hashes = MemoryMarshal.Cast<byte, uint>(section.Slice(start + 2, count * 4));
            // Some models name a few bones that no skeleton has.
            int allowed = count >= minWithStrangers ? (int)(maxStrangers * count) : 0, strangers = 0;
            for (int i = 0; i < count && strangers <= allowed; i++)
                if (!known.Contains(hashes[i])) strangers++;
            if (strangers > allowed || strangers > 0 && withStrangers is not null) continue;
            var extras = ReadExtras(section[(start + 2 + count * 4)..], head);
            if (strangers == 0 && extras is var (cuts, points)) return (start, hashes.ToArray(), cuts, points);
            if (strangers == 0) bare ??= (start, hashes.ToArray(), [], []);
            else if (extras is var (c, p)) withStrangers = (start, hashes.ToArray(), c, p);
        }
        return withStrangers ?? bare ?? throw new InvalidDataException("The model's bone palette was not found.");
    }

    // null: these bytes are something else
    private static (List<Vector4[]> Cuts, List<MeshNode[]> Points)? ReadExtras(ReadOnlySpan<byte> data, bool head)
    {
        if (data.Length == 4) return ([], []);
        return ReadExtras(data, head, BoxSize) ?? ReadExtras(data, head, 2 * BoxSize);
    }

    private static (List<Vector4[]> Cuts, List<MeshNode[]> Points)? ReadExtras(ReadOnlySpan<byte> data, bool head, int boxes)
    {
        const int shapeSize = 70, planeSize = 16, cutTriangleSize = 12, plainEnd = 1, longEnd = 13;
        var reader = new ByteReader(data);
        bool Skip(ref ByteReader r, long size)
        {
            if (size > r.Remaining) return false;
            r.Take((int)size);
            return true;
        }
        if (!Skip(ref reader, boxes) || reader.Remaining < 2) return null;
        for (int left = reader.U16(); left > 0; left--)
        {
            if (reader.Remaining < shapeSize) return null;
            int sizes = reader.Take(shapeSize)[^1] switch { 1 or 5 => 12, 2 => 8, _ => -1 };
            if (sizes < 0 || !Skip(ref reader, sizes)) return null;
        }
        if (reader.Remaining < 1) return null;
        List<Vector4[]> cuts = [];
        for (int left = reader.U8(); left > 0; left--)
        {
            if (reader.Remaining < 1) return null;
            int planes = reader.U8() * planeSize;
            if (planes > reader.Remaining) return null;
            cuts.Add(MemoryMarshal.Cast<byte, Vector4>(reader.Take(planes)).ToArray());
        }
        // The cuts again as triangles, then Havok physics.
        if (reader.Remaining < 4 || !Skip(ref reader, (long)reader.U32() * cutTriangleSize)) return null;
        if (reader.Remaining < 4 || !Skip(ref reader, reader.U32())) return null;
        if (reader.Remaining < 3) return null;
        reader.U8();
        List<MeshNode[]> points = [];
        for (int left = reader.U16(); left > 0; left--)
        {
            if (reader.Remaining < 2) return null;
            int nodes = reader.U16() * NodeSize;
            if (nodes > reader.Remaining) return null;
            if (nodes > 0) points.Add(MemoryMarshal.Cast<byte, MeshNode>(reader.Take(nodes)).ToArray());
        }
        return reader.Remaining is plainEnd or longEnd || head && reader.Remaining > longEnd ? (cuts, points) : null;
    }

    // A box, nodes and a box for every part, ending where the bones begin.
    private static (MeshBox Box, MeshNode[] Nodes) FindPress(ReadOnlySpan<byte> section, int from, int end)
    {
        for (int start = from; start < end - 28; start++)
        {
            var rest = section[(start + BoxSize)..end];
            int count = rest[0] | rest[1] << 8, after = 2 + count * NodeSize;
            if (count == 0 || after + 2 > rest.Length || after + 2 + BoxSize * (rest[after] | rest[after + 1] << 8) != rest.Length) continue;
            var nodes = MemoryMarshal.Cast<byte, MeshNode>(rest.Slice(2, count * NodeSize));
            if (IsWhole(nodes)) return (MemoryMarshal.Read<MeshBox>(section[start..]), nodes.ToArray());
        }
        throw new InvalidDataException("The mesh the model presses with was not found.");
    }
}
