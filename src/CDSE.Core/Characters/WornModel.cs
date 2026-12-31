using System.Numerics;
using System.Runtime.InteropServices;
using CDSE.Core.Archives;

namespace CDSE.Core.Characters;

// A vertex as the graphics card takes it. Bones are places in the skeleton of the build.
// Strand: which length setting of the barbershop a strand of hair follows, 0 for none.
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct WornVertex
{
    public Vector3 Position;
    public sbyte NormalX, NormalY, NormalZ;
    public byte Strand;
    public Vector2 Uv;
    public ushort Bone0, Bone1, Bone2, Bone3;
    public byte Weight0, Weight1, Weight2, Weight3;
}

// Cloth: what its shader takes; null for hair, skin and eyes, whose pictures are made. Cut: the texture has holes.
public sealed record WornPart(string Name, CharacterMaterial Material, ClothMaterial? Cloth, DyeLayers? Dye, bool Cut, int Start, int Count);

// A model ready to be drawn on a figure of one build.
public sealed class WornModel
{
    private const int Influences = 4;
    private const string MainBones = "Bip01", Unseen = "_string_line";
    // Weapons taken from enemies hang on a bone of theirs.
    private const string EnemyWeaponBone = "B_Weapon_0001";
    // Hair tells by the red of a vertex which length setting it follows.
    private static readonly double[] StrandSteps = [1 / 255.1, 0.36863, 0.69804];

    public required WornVertex[] Vertices { get; init; }
    public required uint[] Indices { get; init; }
    public required IReadOnlyList<WornPart> Parts { get; init; }
    // Carried at a socket instead of following the bones.
    public required bool Rigid { get; init; }
    // Its own sockets: what brings each to the place it hangs at.
    public required IReadOnlyDictionary<string, Matrix4x4> Sockets { get; init; }
    // The shapes that cut and press other models, and the points clothes keep above.
    public required CharacterMesh Mesh { get; init; }

    public static WornModel Load(CharacterFiles files, DyeParts dyes, Piece piece, CharacterBuild build)
    {
        var skeleton = files.Skeleton(build);
        // Women also wear pieces made on the bones of men.
        var bones = new HashSet<uint>(skeleton.Checksums);
        bones.UnionWith(files.Skeleton(CharacterBuild.Man).Checksums);
        bones.Add(Hash(EnemyWeaponBone));
        var mesh = files.Mesh(piece.Model, bones);
        string properties = piece.Model.Replace("character/model/", "character/modelproperty/", StringComparison.Ordinal) + "_xml";
        var materials = files.Contains(properties) ? CharacterMaterial.Parse(files.Extract(properties), piece.Variant) : [];
        var layers = dyes.Of(piece.Model, piece.Variant);

        ushort[] places = Places(mesh, skeleton);
        MeshPart[] seen = [.. mesh.Parts.Where(p => p.Indices.Length > 0 && !p.Name.Contains(Unseen, StringComparison.OrdinalIgnoreCase))];
        var vertices = new WornVertex[seen.Sum(p => p.Vertices.Length)];
        uint[] indices = new uint[seen.Sum(p => p.Indices.Length)];
        int vertexAt = 0, indexAt = 0;
        var parts = new List<WornPart>();
        foreach (var part in seen)
        {
            string name = part.Name.ToLowerInvariant();
            var material = materials.GetValueOrDefault(name) ?? CharacterMaterial.Plain;
            var cloth = material.Kind == MaterialKind.Cloth ? ClothMaterial.From(material, files.Contains) : null;
            bool cut = cloth?.Own[0] is { } picture && files.HasHoles(picture);
            parts.Add(new(name, material, cloth, material.Kind is MaterialKind.Cloth or MaterialKind.Hair ? layers.GetValueOrDefault(name) : null, cut, indexAt, part.Indices.Length));
            uint first = (uint)vertexAt;
            foreach (ushort index in part.Indices) indices[indexAt++] = first + index;
            foreach (ref readonly var vertex in part.Vertices.AsSpan()) vertices[vertexAt++] = Convert(vertex, part.Box, places, material.Kind == MaterialKind.Hair);
        }
        if (parts.Count == 0) throw new InvalidDataException("A model without anything to draw.");
        return new()
        {
            Vertices = vertices, Indices = indices, Parts = parts, Mesh = mesh,
            Rigid = !mesh.Palette.Any(skeleton.Checksums.Contains) && !piece.Model.Contains("/nude/", StringComparison.Ordinal) && !piece.Model.Contains("/head/", StringComparison.Ordinal),
            Sockets = piece.Sockets.Length > 0 && files.Contains(piece.Sockets) ? OwnSockets(mesh, files.Extract(piece.Sockets)) : new Dictionary<string, Matrix4x4>(),
        };
    }

    // How much the surface bends at each vertex, in 1/m: along every edge, how far the normal turns.
    public float[] Bends()
    {
        const float shortest = 1e-10f;
        var sum = new float[Vertices.Length];
        var edges = new int[Vertices.Length];
        for (int i = 0; i < Indices.Length; i++)
        {
            uint a = Indices[i], b = Indices[i % 3 == 2 ? i - 2 : i + 1];
            var (from, to) = (Vertices[a], Vertices[b]);
            var edge = to.Position - from.Position;
            float length = edge.LengthSquared();
            if (length < shortest) continue;
            float turn = MathF.Abs(Vector3.Dot(edge, new(to.NormalX - from.NormalX, to.NormalY - from.NormalY, to.NormalZ - from.NormalZ))) / sbyte.MaxValue / length;
            sum[a] += turn; sum[b] += turn;
            edges[a]++; edges[b]++;
        }
        for (int i = 0; i < sum.Length; i++) sum[i] /= Math.Max(1, edges[i]);
        return sum;
    }

    private static uint Hash(string name) => GameChecksum.Calculate(System.Text.Encoding.UTF8.GetBytes(name));

    // A bone that only the model has goes to the nearest of the main bones; one that nobody knows to the root.
    private static ushort[] Places(CharacterMesh mesh, CharacterSkeleton skeleton)
    {
        var own = mesh.OwnBones.ToDictionary(b => Hash(b.Key), b => b.Value.Translation);
        int[] main = [.. Enumerable.Range(0, skeleton.Names.Count).Where(i => skeleton.Names[i].StartsWith(MainBones, StringComparison.Ordinal))];
        return [.. mesh.Palette.Select(checksum => (ushort)(skeleton.Find(checksum)
            ?? (own.TryGetValue(checksum, out var at) ? main.MinBy(i => Vector3.DistanceSquared(skeleton.Rest[i].Translation, at)) : 0)))];
    }

    private static WornVertex Convert(in MeshVertex vertex, in MeshBox box, ushort[] places, bool hair)
    {
        Span<int> bones = stackalloc int[MeshVertex.Influences];
        Span<double> shares = stackalloc double[MeshVertex.Influences];
        vertex.Skin(bones, shares);
        // The four strongest, in whole steps that add up to 255.
        Span<int> order = [0, 1, 2, 3, 4, 5];
        for (int i = 1; i < order.Length; i++)
            for (int k = i; k > 0 && shares[order[k]] > shares[order[k - 1]]; k--) (order[k], order[k - 1]) = (order[k - 1], order[k]);
        double sum = 0;
        foreach (int i in order[..Influences]) sum += shares[i];
        Span<int> weights = stackalloc int[Influences];
        Span<ushort> followed = stackalloc ushort[Influences];
        int left = 255;
        for (int i = 0; i < Influences; i++) left -= weights[i] = (int)Math.Round(shares[order[i]] / sum * 255);
        weights[0] += left;
        for (int i = 0; i < Influences; i++) followed[i] = weights[i] > 0 && places.Length > 0 ? places[Math.Min(bones[order[i]], places.Length - 1)] : (ushort)0;

        var (x, y, z) = vertex.Position(box);
        var (nx, ny, nz) = vertex.Normal;
        double pale = 1 - vertex.Red / 255.0;
        byte strand = 0;
        while (hair && strand < StrandSteps.Length && pale >= StrandSteps[strand]) strand++;
        return new()
        {
            Position = new((float)x, (float)y, (float)z), Uv = new((float)vertex.U, (float)vertex.V),
            NormalX = (sbyte)Math.Round(nx * 127), NormalY = (sbyte)Math.Round(ny * 127), NormalZ = (sbyte)Math.Round(nz * 127),
            Strand = strand,
            Bone0 = followed[0], Bone1 = followed[1], Bone2 = followed[2], Bone3 = followed[3],
            Weight0 = (byte)weights[0], Weight1 = (byte)weights[1], Weight2 = (byte)weights[2], Weight3 = (byte)weights[3],
        };
    }

    private static Dictionary<string, Matrix4x4> OwnSockets(CharacterMesh mesh, byte[] file) => CharacterSockets.Parse(file).ToDictionary(s => s.Key, s =>
    {
        var place = mesh.OwnBones.TryGetValue(s.Value.Bone, out var bone) ? s.Value.Place * bone : s.Value.Place;
        return Matrix4x4.Invert(place, out var inverse) ? inverse : throw new InvalidDataException("Invalid model socket.");
    });
}
