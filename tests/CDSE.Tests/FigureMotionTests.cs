using System.IO;
using System.Numerics;
using System.Text;
using CDSE.Core.Archives;
using CDSE.Core.Characters;
using CDSE.Core.Saves;

namespace CDSE.Tests;

[TestClass]
public sealed class FigureMotionTests
{
    private const float Close = 1e-3f;
    private static readonly Dictionary<uint, Matrix4x4> NoShape = [];

    private static uint Bone(string name) => GameChecksum.Calculate(Encoding.UTF8.GetBytes(name));
    private static (byte[], int, byte) Plain(byte[] data) => (data, data.Length, 0);
    private static (byte[], int, byte) Plain(string text) => Plain(Encoding.UTF8.GetBytes(text));
    private static void AreClose(Vector3 expected, Vector3 actual, string what = "") => Assert.IsLessThan(Close, Vector3.Distance(expected, actual), $"{what} {actual}, not {expected}");

    private static byte[] Clip(float seconds, params (string Bone, (ushort Frame, Quaternion Turn)[] Turns, (ushort Frame, Vector3 Move)[] Moves)[] tracks)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write("PAR \u0002"u8); writer.Write(new byte[11]);
        writer.Write(0u); writer.Write(seconds);
        writer.Write((ushort)0); writer.Write((ushort)tracks.Length); writer.Write(0u);
        foreach (var (bone, turns, moves) in tracks)
        {
            writer.Write(Bone(bone)); writer.Write((ushort)0);
            writer.Write((ushort)turns.Length);
            foreach (var (frame, turn) in turns)
            {
                writer.Write(frame);
                foreach (float f in (float[])[turn.X, turn.Y, turn.Z, turn.W]) writer.Write((Half)f);
            }
            writer.Write((ushort)moves.Length);
            foreach (var (frame, move) in moves) { writer.Write(frame); writer.Write((ushort)0); writer.Write(move.X); writer.Write(move.Y); writer.Write(move.Z); }
        }
        return data.ToArray();
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void AClipMovesBonesAndTheirChildren()
    {
        var skeleton = CharacterSkeleton.Parse(GearModelTests.Skeleton("a", "b", "c"));
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        byte[] data = Clip(1, ("b", [(0, quarter), (20, -quarter)], [(0, Vector3.Zero), (20, new(2, 0, 0))]));
        var clip = CharacterClip.Parse(data);
        var world = clip.Bake(skeleton, NoShape, 3);
        Assert.HasCount(3, world);
        AreClose(new(0, 1, 0), world[1][0].Translation);
        AreClose(new(1, 2, 0), world[1][1].Translation);
        AreClose(new(1, 2, 1), world[1][2].Translation, "A turn and its opposite are the same.");

        // The size of a bone stays its own.
        var shaped = clip.Bake(skeleton, new Dictionary<uint, Matrix4x4> { [Bone("b")] = Matrix4x4.CreateScale(2) * Matrix4x4.CreateTranslation(0, 5, 0), [1] = default }, 3)[1];
        AreClose(new(1, 5, -2), shaped[2].Translation);
        Assert.AreEqual((2, 1), (shaped[1].M11, shaped[2].M11));

        var half = clip.Weakened(new Dictionary<uint, float> { [Bone("b")] = 0.5f, [Bone("c")] = 0 }).Bake(skeleton, NoShape, 3)[1];
        AreClose(new(0.5f, 2 + MathF.Sqrt(0.5f), MathF.Sqrt(0.5f)), half[2].Translation);

        Assert.ThrowsExactly<InvalidDataException>(() => CharacterClip.Parse(data.AsSpan(0, data.Length - 1)));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterClip.Parse((byte[])[.. data, 0]));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterClip.Parse(GearModelTests.Skeleton("a")));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterClip.Parse(Clip(float.NaN)));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterClip.Parse(Clip(1, ("b", [], [(5, default), (5, default)]))));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void AFigureLooksAhead()
    {
        // Their fronts point up at rest, so to look ahead the head turns a quarter; the neck takes half of that.
        using var temp = new TempFolder();
        static string Rule(string bone, float weight) => FormattableString.Invariant($"""<Name>{bone}</Name><V _name="_lookatForward">0 1 0</V><V _name="_weight">{weight}</V>""");
        FakeGame.Write(temp.Root, "0009", new Dictionary<string, (byte[], int, byte)>
        {
            ["character/descriptors/ikdesciption/lookatikdescription.xml"] = Plain($"<LookAtConfig><Name>Player_Common</Name>{Rule("Bip01 Neck", 0.5f)}{Rule("Bip01 Head", 1)}</LookAtConfig>"),
        });
        var skeleton = CharacterSkeleton.Parse(GearModelTests.Skeleton("Bip01", "Bip01 Neck", "Bip01 Head", "B_Eyeball_L", "B_Eyeball_R", "Bip_Weapon_Attach_In_02"));
        const int head = 2, eye = 3, other = 4, back = 5;
        const float size = 0.9f;
        var calm = CharacterClip.Parse(Clip(1, ("B_Eyeball_R", [], [(0, Vector3.Zero), (2, Vector3.UnitX), (4, Vector3.Zero)])));
        var sockets = new Dictionary<string, (string, Matrix4x4)> { ["Hat"] = ("Bip01 Head", Matrix4x4.CreateTranslation(0, 1, 0)), ["Tail"] = ("Tail", Matrix4x4.Identity) };
        var motion = new FigureMotion(new(temp.Root), skeleton, CharacterClip.Parse(Clip(1)), calm, NoShape, sockets, size);

        CollectionAssert.AreEqual((string[])["Hat"], motion.Sockets.ToArray());
        Assert.AreEqual((back, new Vector3(0, 6, 0), Vector3.UnitZ), motion.BackCarrier);
        Matrix4x4[] At(double seconds, float headSize = 1)
        {
            var matrices = new Matrix4x4[motion.Bones + motion.Sockets.Count];
            motion.At(seconds, headSize, matrices);
            return matrices;
        }
        var still = At(0);
        var top = new Vector3(0, 2 + MathF.Sqrt(0.5f), -MathF.Sqrt(0.5f));
        AreClose(top, Vector3.Transform(new(0, 3, 0), still[head]));
        AreClose(top - size * Vector3.UnitZ, Vector3.Transform(new(0, 4, 0), still[head]));
        AreClose(top - Vector3.UnitZ, still[motion.Bones].Translation, "A socket does not take the size of its bone.");
        AreClose(top - size / 2 * Vector3.UnitZ, Vector3.Transform(new(0, 4, 0), At(0, 0.5f)[head]));

        // The eyes go four fifths of the way.
        AreClose(top - size * Vector3.UnitZ, Vector3.Transform(new(0, 4, 0), still[eye]));
        var (sine, cosine) = MathF.SinCos(MathF.PI / 2 * 0.2f);
        AreClose(new(0, -sine, -cosine), Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, still[eye])));

        AreClose(Vector3.UnitX * size / 2, Vector3.Transform(new(0, 5, 0), At(0.5 / 15)[other]) - Vector3.Transform(new(0, 5, 0), still[other]));
        AreClose(Vector3.Transform(new(0, 5, 0), At(1.5 / 15)[other]), Vector3.Transform(new(0, 5, 0), At(3 + 1.5 / 15)[other]), "The clips repeat.");
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void TheBarbershopGivesValuesAndModels()
    {
        const string meta = "character/descriptors/customizationmeta/";
        using var temp = new TempFolder();
        byte[] defaults = [.. new byte[0x22], 50, 25, 0, 1, 7, 1, .. new byte[244]];
        FakeGame.Write(temp.Root, "0009", new Dictionary<string, (byte[], int, byte)>
        {
            [meta + "settings.xml"] = Plain("""
                <!-- <ParamDesc Index="0" PartName="Head" Parameter="_old"/> -->
                <ParamDesc Index="0" UIKey="a" PartName="Hair, Hair_UpTail None @Hat" Parameter="_length"/>
                <ParamDesc Index="1" UIKey="b" PartName="Head" Parameter="_skin.Opacity,_skin.Rough" Type="InverseByte"/>
                <ParamDesc Index="2" UIKey="c" PartName="Head" Parameter="_colour" Type="Color" PaletteIndex="7"/>
                <ParamDesc Index="3" UIKey="d" PartName="Head" Parameter="_picture" Type="Atlas" PaletteIndex="8" HeadTexturePaletteIndex="9"/>
                <ParamDesc Index="4" UIKey="e" PartName="Head" Parameter="_turn" Type="Rotation" SupportVersion="2" Default="100"/>
                <ParamDesc Index="5" UIKey="f" PartName="Head" Parameter="None"/>
                """),
            [meta + "models.xml"] = Plain("""
                <ParamDesc Index="2"><MeshSet Name="Long"/> <MeshList><Mesh MeshFileName="CD_Long"/><Mesh MeshFileName="CD_Tail"/></MeshList></MeshSet><MeshSet Name="Bald"/></ParamDesc><ParamDesc Index="4"></ParamDesc>
                """),
            [meta + "customizationcolorpalette.xml"] = Plain("""<PaletteInfo PaletteIndex="7"><Color r="1" g="2" b="3" a="4"/><Color r="5" g="6" b="7" a="8"/></PaletteInfo>"""),
            [meta + "customizationtexturepalette.xml"] = Plain("""
                <TexturePalette Index="8" NormalTexture="true"><Texture File=""/><Texture File="character/texture/Scar.dds"/></TexturePalette>
                <TexturePalette Index="9" NormalTexture="false"><Texture File=""/><Texture File="character/texture/missing.dds"/></TexturePalette>
                """),
            ["character/binary/customization/cd_pc/face.paccd"] = Plain(defaults),
            ["character/descriptors/customization/cd_pc/face.paccd_xml"] = Plain("""<Data UIKey="c" Value="1"/><Data UIKey="a" Value="long"/>"""),
            ["character/texture/scar.dds"] = Plain("-"),
            ["character/texture/scar_n.dds"] = Plain("-"),
        });
        var shop = new Barbershop(new(temp.Root), new("settings", "face", "models"));

        var values = shop.Values(null);
        Assert.IsTrue(values.Keys.ToHashSet().SetEquals(["Hair", "Hair_UpTail", "Head"]));
        Assert.AreEqual(0.5f, values["Hair_UpTail"].Numbers.Single().Value);
        var head = values["Head"];
        Assert.AreEqual((0.75f, 0.75f, MathF.PI), (head.Numbers["_skin.Opacity"], head.Numbers["_skin.Rough"], head.Numbers["_turn"]));
        Assert.AreEqual(new Vector4(5, 6, 7, 8), head.Colours["_colour"]);
        Assert.AreEqual(new FacePicture("character/texture/scar.dds", "character/texture/scar_n.dds"), head.Pictures["_picture"]);
        Assert.IsNull(head.Pictures["_pictureNeck"]);

        // A save leaves what the player did not touch, and may be shorter or point past the end of a palette.
        head = shop.Values(new([], [100, FaceSettings.Untouched, 9, 0]))["Head"];
        Assert.AreEqual((0.75f, 0, true), (head.Numbers["_skin.Opacity"], head.Colours.Count, head.Pictures["_picture"] is null));

        (bool, string?) Chosen(int setting, params byte[] models) => (shop.Chosen(setting, new(models, []), out string? prefab), prefab);
        Assert.AreEqual((true, "cd_long"), Chosen(2, 0, 0, 0));
        Assert.AreEqual((true, null), Chosen(2, 0, 0, 1));
        Assert.AreEqual((false, null), Chosen(2, 0, 0, FaceSettings.Untouched));
        Assert.AreEqual((false, null), Chosen(2, 0));
        Assert.AreEqual((false, null), Chosen(4, 0, 0, 0, 0, 0));
        Assert.IsFalse(shop.Chosen(2, null, out _));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void FacesAreReadFromASave()
    {
        using var temp = new TempFolder();
        string path = temp.Named("faces.save");
        File.WriteAllBytes(path, SaveContainer.Encode(SyntheticSave.Header(), SyntheticSave.Faces([1, 2, 3], Playable.Damiane, [4, 5])));
        var faces = SaveDocument.Open(path).ReadFaces();
        CollectionAssert.AreEquivalent((uint[])[Playable.Kliff, Playable.Damiane], faces.Keys.ToArray());
        Assert.IsEmpty(faces[Playable.Kliff].Models);
        CollectionAssert.AreEqual((byte[])[1, 2, 3], faces[Playable.Kliff].Values);
        CollectionAssert.AreEqual((byte[])[4, 5], faces[Playable.Damiane].Models);
        Assert.IsEmpty(SyntheticSave.Open(temp).ReadFaces());
    }

    [TestMethod]
    [TestCategory("Game")]
    public void CharactersOfTheInstalledGameStandAndLookAhead()
    {
        var files = new CharacterFiles(SyncTests.InstalledGame());
        var rules = new WearRules(files);
        var prefabs = new PrefabPieces(files, rules);
        var shadows = new HairShadows(files, prefabs);
        foreach (uint character in CharacterFigure.Characters)
        {
            var figure = new CharacterFigure(character, files, prefabs, rules);
            var skeleton = files.Skeleton(figure.Build);
            int head = skeleton.Find(Bone("Bip01 Head"))!.Value;
            foreach (var face in (FaceSettings?[])[null, new([1, 1, 1, 1], [])])
            {
                var motion = figure.Motion(face);
                Assert.IsGreaterThan(0, motion.Sockets.Count);
                var matrices = new Matrix4x4[motion.Bones + motion.Sockets.Count];
                for (double at = 0; at < 10; at += 0.7)
                {
                    motion.At(at, 1, matrices);
                    // No bone is further away than a figure is tall.
                    Assert.IsTrue(matrices.Take(motion.Bones).Select((m, i) => Vector3.Transform(skeleton.Rest[i].Translation, m).Length()).All(d => d < 3), $"{character} at {at}");
                    Assert.IsLessThan(-0.9f, Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, matrices[head])).Z, $"{character} at {at}");
                }
                Assert.IsTrue(figure.BodyWith(face).ContainsKey("Head"));
            }
            Assert.IsTrue(figure.Shop.Values(null)["Head"] is { Numbers.Count: > 0, Colours.Count: > 0, Pictures.Count: > 0 });
            Assert.IsNotNull(shadows.Of(figure.Body["Hair"]));
        }
    }
}
