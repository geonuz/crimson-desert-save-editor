using System.Numerics;
using System.Runtime.InteropServices;
using CDSE.Core.Archives;

namespace CDSE.Core.Characters;

// The bones of a build (.pab). Matrices are for row vectors.
public sealed class CharacterSkeleton
{
    private const int HeaderSize = 0x1A, MaxName = 64, RestOffset = 0x104, AfterName = 304;
    private readonly Dictionary<uint, int> places = [];
    private readonly List<string> names = [];
    private readonly List<int> parents = [];
    private readonly List<Matrix4x4> rest = [];

    public IReadOnlyList<string> Names => names;
    // -1 for the root; a parent always comes before its children.
    public IReadOnlyList<int> Parents => parents;
    // Where each bone is while the figure stands as it was modelled.
    public IReadOnlyList<Matrix4x4> Rest => rest;
    public IReadOnlySet<uint> Checksums { get; }

    public static CharacterSkeleton Parse(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith("PAR \u0001"u8)) throw new InvalidDataException("Not a skeleton.");
        return new(data);
    }

    private CharacterSkeleton(ReadOnlySpan<byte> data)
    {
        int at = HeaderSize;
        // Other data follows the bones without a count that tells where they end.
        while (at < data.Length && data[at] is > 0 and <= MaxName and var size && at + size + AfterName - 1 <= data.Length)
        {
            var name = data.Slice(at + 1, size);
            var fields = data[(at + 1 + size)..];
            int parent = MemoryMarshal.Read<int>(fields);
            var local = MemoryMarshal.Read<Local>(fields[RestOffset..]);
            if (name.ContainsAnyExceptInRange((byte)' ', (byte)'~') || parent < -1 || parent >= names.Count || local.Rotation.LengthSquared() is not (> 0.9f and < 1.1f)) break;
            var matrix = Matrix4x4.CreateScale(local.Scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(local.Rotation)) * Matrix4x4.CreateTranslation(local.Position);
            places[GameChecksum.Calculate(name)] = names.Count;
            names.Add(System.Text.Encoding.ASCII.GetString(name));
            parents.Add(parent);
            rest.Add(parent < 0 ? matrix : matrix * rest[parent]);
            at += 1 + size + AfterName;
        }
        if (names.Count == 0) throw new InvalidDataException("A skeleton without bones.");
        Checksums = places.Keys.ToHashSet();
    }

    public int? Find(uint checksum) => places.TryGetValue(checksum, out int place) ? place : null;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private readonly record struct Local(Vector3 Scale, Quaternion Rotation, Vector3 Position);
}
