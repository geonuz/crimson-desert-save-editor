using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using System.Text;
using CDSE.Core.Archives;
using CDSE.Core.Characters;
using K4os.Compression.LZ4;

namespace CDSE.Tests;

[TestClass]
public sealed class CharacterTests
{
    private const uint End = uint.MaxValue;

    internal static byte[] Pack(byte[] data)
    {
        byte[] packed = new byte[LZ4Codec.MaximumOutputSize(data.Length)];
        return packed[..LZ4Codec.Encode(data, packed)];
    }

    internal static byte[] Texture(string format, int side, int mips, uint[] stored, params byte[][] body)
    {
        byte[] header = new byte[128];
        "DDS "u8.CopyTo(header);
        void Set(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(at), value);
        Set(12, (uint)side); Set(16, (uint)side); Set(28, (uint)mips);
        for (int i = 0; i < stored.Length; i++) Set(32 + i * 4, stored[i]);
        Encoding.ASCII.GetBytes(format).CopyTo(header, 84);
        return [.. header, .. body.SelectMany(b => b)];
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TextureMipsUnpackOneByOne()
    {
        byte[] large = new byte[2048], small = [.. Enumerable.Range(0, 512).Select(i => (byte)(i * 7))];
        byte[] packed = Pack(large);
        byte[] file = Texture("DXT1", 64, 2, [(uint)packed.Length, 512], packed, small);
        var texture = GameTexture.Parse(file);
        Assert.AreEqual((TextureFormat.Bc1, 64, 64), (texture.Format, texture.Width, texture.Height));
        CollectionAssert.AreEqual(large, texture.Mips[0].ToArray());
        CollectionAssert.AreEqual(small, texture.Mips[1].ToArray());

        // What is too large is left out, down to the last mip there is.
        foreach (int largest in (int[])[32, 63, 1])
        {
            var less = GameTexture.Parse(file, largest);
            Assert.AreEqual((32, 32, 1), (less.Width, less.Height, less.Mips.Count));
            CollectionAssert.AreEqual(small, less.Mips[0].ToArray());
        }
        Assert.HasCount(2, GameTexture.Parse(file, 64).Mips);

        // Without compression the sizes in the header mean nothing.
        CollectionAssert.AreEqual(large, GameTexture.Parse(Texture("DXT1", 64, 2, [1, 1], large, small)).Mips[0].ToArray());

        Assert.ThrowsExactly<InvalidDataException>(() => GameTexture.Parse(file.AsMemory(0, file.Length - 1)));
        Assert.ThrowsExactly<InvalidDataException>(() => GameTexture.Parse((byte[])[.. file, 0]));
        Assert.ThrowsExactly<InvalidDataException>(() => GameTexture.Parse(file.AsMemory(0, 100)));
        Assert.ThrowsExactly<InvalidDataException>(() => GameTexture.Parse(Texture("DXT1", 64, 8, [], large)));
        Assert.ThrowsExactly<InvalidDataException>(() => GameTexture.Parse(Texture("DXT1", 0, 1, [], large)));
        Assert.ThrowsExactly<NotSupportedException>(() => GameTexture.Parse(Texture("WHAT", 64, 1, [], large)));
    }

    // One triangle on one bone, a cut of one plane, a body point and, on request, a bone of its own and a mesh to press with.
    internal static byte[] Model(bool own = false, bool press = false, uint bone = 0, string end = "")
    {
        using var section = new MemoryStream();
        using var writer = new BinaryWriter(section);
        void Node(uint link) { writer.Write(1f); writer.Write(2f); writer.Write(3f); writer.Write(link); }
        writer.Write((own ? 1u : 0) | (press ? 0x2000u : 0)); writer.Write((byte)1);
        long starts = section.Position;
        writer.Write(0u); writer.Write(0u);
        writer.Write((ushort)1);
        writer.Write("part"); writer.Write("skin"); writer.Write(new byte[11]);
        foreach (float f in (float[])[1, 2, 3, 10, 20, 30]) writer.Write(f);
        writer.Write((byte)1); writer.Write(0u); writer.Write((ushort)3); writer.Write(3u);
        if (press)
        {
            foreach (float f in (float[])[1, 2, 3, 4, 5, 6]) writer.Write(f);
            writer.Write((ushort)2); Node(0); Node(End);
            writer.Write((ushort)1); writer.Write(new byte[24]);
        }
        if (own)
        {
            writer.Write(1u); writer.Write(GameChecksum.Calculate("Own"u8)); writer.Write("Own");
            writer.Write(new byte[4]);
            for (int i = 0; i < 16; i++) writer.Write((float)i);
            writer.Write(new byte[232]);
        }
        writer.Write((ushort)1); writer.Write(own ? GameChecksum.Calculate("Own"u8) : bone);
        writer.Write(new byte[24]); writer.Write((ushort)0);
        writer.Write((byte)1); writer.Write((byte)1); foreach (float f in (float[])[4, 0, 1, 0]) writer.Write(f);
        writer.Write(0u); writer.Write(0u);
        writer.Write((byte)0); writer.Write((ushort)1); writer.Write((ushort)1); Node(End);
        writer.Write((byte)0); writer.Write(Encoding.ASCII.GetBytes(end));

        byte[] head = section.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan((int)starts), 0x50 + head.Length);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan((int)starts + 4), 0x50 + head.Length + 3 * 40);
        using var geometry = new MemoryStream();
        using var vertex = new BinaryWriter(geometry);
        for (int i = 0; i < 3; i++)
        {
            vertex.Write((ushort)32767); vertex.Write((ushort)0); vertex.Write((ushort)0); vertex.Write((ushort)0);
            vertex.Write((Half)0.5); vertex.Write((Half)0.25); vertex.Write(0u);
            vertex.Write(1023u << 10 | 0x40000000);
            vertex.Write(1u << 10 | 2u << 20); vertex.Write(3u | 4u << 10 | 5u << 20);
            vertex.Write((byte[])[3, 1, 0, 0, 200, 0, 0, 0]);
            vertex.Write((byte[])[9, 0, 0, 0]);
        }
        foreach (ushort i in (ushort[])[0, 1, 2]) vertex.Write(i);

        using var file = new MemoryStream();
        using var packed = new BinaryWriter(file);
        byte[] first = Pack(head), second = geometry.ToArray();
        packed.Write(new byte[16]);
        packed.Write(first.Length); packed.Write(head.Length); packed.Write(0); packed.Write(second.Length); packed.Write(new byte[48]);
        packed.Write(first); packed.Write(second);
        return file.ToArray();
    }

    private static byte[] Unpacked(byte[] file) => CharacterMesh.Unpack(file, 0x50 + BitConverter.ToInt32(file, 0x14) + BitConverter.ToInt32(file, 0x1C));

    [TestMethod]
    [TestCategory("Unit")]
    public void ModelGivesGeometrySkinAndPhysics()
    {
        const uint bone = 0x12345678;
        var mesh = CharacterMesh.Parse(Unpacked(Model(press: true, bone: bone)), new HashSet<uint> { bone }, false);
        var part = mesh.Parts.Single();
        Assert.AreEqual("part", part.Name);
        CollectionAssert.AreEqual((ushort[])[0, 1, 2], part.Indices);
        var vertex = part.Vertices[2];
        Assert.AreEqual((11, 2, 3), vertex.Position(part.Box));
        Assert.AreEqual((1, -1, 0), (vertex.Normal.X, vertex.Normal.Y, Math.Abs(vertex.Normal.Z)));
        Assert.AreEqual((0.5, 0.25, 9), ((double)vertex.U, (double)vertex.V, vertex.Red));
        // The fifth weight does not count: the vertex says it has four.
        int[] bones = new int[MeshVertex.Influences];
        double[] shares = new double[MeshVertex.Influences];
        vertex.Skin(bones, shares);
        CollectionAssert.AreEqual((int[])[0, 1, 0, 0, 0, 0], bones);
        CollectionAssert.AreEqual((double[])[0.75, 0.25, 0, 0, 0, 0], shares);

        CollectionAssert.AreEqual((uint[])[bone], mesh.Palette.ToArray());
        Assert.AreEqual(new Vector4(4, 0, 1, 0), mesh.Cuts.Single().Single());
        Assert.AreEqual(new Vector3(1, 2, 3), mesh.Points.Single().Single().Corner);
        Assert.AreEqual(new MeshBounds(new(1, 2, 3), new(4, 5, 6)), mesh.PressBox);
        Assert.HasCount(2, mesh.Press);
        Assert.IsFalse(mesh.Firm);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void ModelBringsItsOwnBones()
    {
        var mesh = CharacterMesh.Parse(Unpacked(Model(own: true, press: true)), new HashSet<uint>(), false);
        Assert.AreEqual(new Vector3(12, 13, 14), mesh.OwnBones["Own"].Translation);
        CollectionAssert.AreEqual((uint[])[GameChecksum.Calculate("Own"u8)], mesh.Palette.ToArray());
        Assert.HasCount(2, mesh.Press);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void DamagedModelsAreRefused()
    {
        const uint bone = 0x12345678;
        var known = new HashSet<uint> { bone };
        byte[] file = Model(bone: bone), model = Unpacked(file);
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterMesh.Unpack(file.AsSpan(0, 40), model.Length));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterMesh.Unpack(file.AsSpan(0, file.Length - 1), model.Length));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterMesh.Unpack(file, model.Length - 1));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterMesh.Unpack(file, model.Length + 1));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterMesh.Parse(model.AsSpan(0, model.Length - 1), known, false));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterMesh.Parse(model, new HashSet<uint>(), false));
        byte[] outside = [.. model];
        outside[^2] = 3;
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterMesh.Parse(outside, known, false));
        // Only heads have more after their physics; elsewhere the palette stands, but what follows it is not read.
        byte[] more = Unpacked(Model(bone: bone, end: "more than thirteen"));
        Assert.HasCount(1, CharacterMesh.Parse(more, known, true).Cuts);
        Assert.IsEmpty(CharacterMesh.Parse(more, known, false).Cuts);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TreesThatLoopOrLeaveAreNotWhole()
    {
        static MeshNode[] Tree(params int[] links) => [.. links.Select(l => new MeshNode(default, l))];
        Assert.IsTrue(CharacterMesh.IsWhole(Tree(-1, -1, 0, -1)));
        Assert.IsFalse(CharacterMesh.IsWhole(Tree(0, 0)));
        Assert.IsFalse(CharacterMesh.IsWhole(Tree(0, 5)));
        Assert.IsFalse(CharacterMesh.IsWhole(Tree(0, -2)));
        Assert.IsFalse(CharacterMesh.IsWhole(Tree(2, -1)));
        Assert.IsFalse(CharacterMesh.IsWhole([]));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TheLatestDlcHasTheFile()
    {
        using var temp = new TempFolder();
        string Group(string? dlc, string content, string kind = ".xml")
        {
            string folder = Directory.CreateDirectory(GameFiles.GroupDirectory(temp.Root, dlc, "0009")).FullName;
            File.WriteAllBytes(Path.Combine(folder, "0.pamt"), ArchiveTests.Index(extension: 1, kind: kind));
            File.WriteAllText(Path.Combine(folder, "0.paz"), content);
            return folder;
        }
        string Read() => Encoding.UTF8.GetString(new CharacterFiles(temp.Root).Extract("AB.xml"));
        Group(null, "old");
        Assert.AreEqual("old", Read());
        Directory.CreateDirectory(Path.Combine(temp.Root, "dlc", "dlc_03"));
        Group("dlc_01", "one"); Group("dlc_02", "two");
        Assert.AreEqual("two", Read());
        Group("dlc_02", "two", ".paa");
        Assert.AreEqual("one", Read());
        Assert.IsFalse(new CharacterFiles(temp.Root).Contains("ab.paa"));
        Assert.ThrowsExactly<FileNotFoundException>(() => new CharacterFiles(temp.Root).Mesh("missing.pac", new HashSet<uint>()));
    }

    [TestMethod]
    [TestCategory("Game")]
    public void TexturesOfTheInstalledGameRead()
    {
        const int step = 20;
        var files = new CharacterFiles(SyncTests.InstalledGame());
        string[] textures = [.. files.Paths.Where(p => p.EndsWith(".dds", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Where((_, i) => i % step == 0)];
        Assert.IsNotEmpty(textures);
        Parallel.ForEach(textures, path => Assert.IsNotEmpty(files.Texture(path).Mips, path));
    }
}
