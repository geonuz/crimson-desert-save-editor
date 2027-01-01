using System.IO;
using System.Numerics;
using System.Text;
using CDSE.App;
using CDSE.Core.Archives;
using CDSE.Core.Characters;

namespace CDSE.Tests;

[TestClass]
public sealed class GearModelTests
{
    private const uint Coat = 700;
    private const string Model = "character/model/1_pc/1_phm/armor/9_upperbody/coat.pac", Picture = "character/texture/coat.dds";

    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);
    private static byte[] Counted(string text) => [.. BitConverter.GetBytes(text.Length), .. Text(text)];

    // Bones in a row, each a metre above its parent.
    internal static byte[] Skeleton(params string[] names)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write("PAR \u0001"u8); writer.Write(new byte[21]);
        for (int i = 0; i < names.Length; i++)
        {
            writer.Write(names[i]); writer.Write(i - 1); writer.Write(new byte[0x100]);
            foreach (float f in (float[])[1, 1, 1, 0, 0, 0, 1, 0, 1, 0]) writer.Write(f);
            writer.Write(new byte[4]);
        }
        return data.ToArray();
    }

    private static byte[] Materials(string shader, string parameters) => Text($"""
        <?xml version="1.0" encoding="utf-8"?>
        <Other/>
        <ModelPropertyList><ModelProperty Index="0"><SkinnedMeshMaterialWrapper _subMeshName="Part">
        <Material Name="_other" _materialName="Wrong"/>
        <Material Name="_resourceMaterial" _materialName="{shader}"><Vector Name="_permutations"><MaterialParameterUint _name="_x" _value="1"/></Vector>
        <Vector Name="_parameters">{parameters}</Vector></Material></SkinnedMeshMaterialWrapper></ModelProperty></ModelPropertyList>
        """);

    private static string TextureParameter(string name, string path) => $"""<MaterialParameterTexture _name="{name}"><ResourceReferencePath_ITexture _path="{path}"/></MaterialParameterTexture>""";

    private static void Install(string game)
    {
        byte[] coat = CharacterTests.Model(bone: GameChecksum.Calculate("Bip01 Spine"u8));
        int size = 0x50 + BitConverter.ToInt32(coat, 0x14) + BitConverter.ToInt32(coat, 0x1C);
        // The first block of the picture is clear, the other three are not.
        byte[] clear = [0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF], full = new byte[8];
        byte[] prefab =
        [
            .. "\u0003\0\0\u0008\0\u0001\0\0"u8, .. "CD_Upperbody"u8, 1, 1, 0, 1, 3, .. Counted("character/model/1_PC/1_phm/armor/9_upperbody/coat.pac"),
            .. BitConverter.GetBytes(0.25f), .. Counted("Upperbody"), 0, 0,
        ];
        var files = new Dictionary<string, (byte[], int, byte)>
        {
            [Model] = (coat, size, 1),
            [Model.Replace("/model/", "/modelproperty/") + "_xml"] = Plain(Materials("SkinnedMeshStandard", TextureParameter("_baseColorTexture", "Character/Texture/coat.dds") + TextureParameter("_normalTexture", "character/texture/missing.dds"))),
            [Picture] = Plain(CharacterTests.Texture("DXT1", 8, 1, [], [.. clear, .. full, .. full, .. full])),
            [CharacterBuild.Man.Skeleton] = Plain(Skeleton("Bip01", "Bip01 Spine")),
            [CharacterBuild.Woman.Skeleton] = Plain(Skeleton("Bip01", "Bip01 Pelvis", "Bip01 Spine")),
            ["character/bin__/prefab/cd_phm_coat_s.prefab"] = Plain(prefab),
            ["character/descriptors/partshrinkdesc.xml"] = Plain(Text("""
                <ShrinkDepthBias><!-- <Helm Value="9"/> --><Upperbody Value="0.02"/></ShrinkDepthBias>
                <SkeletonWeight><Bone Name="Bip01 Pelvis" Scale="0.5" ChildDepth="0"/><Bone Name="Bip01" Scale="0.25" ChildDepth="All"/><Bone Name="Bip01 Spine" Y0="1"/></SkeletonWeight>
                <ShrinkTag Name="Cloak"><Shrink>Upperbody</Shrink><Shrink>Hand</></ShrinkTag>
                """)),
            ["character/descriptors/conditionalpartprefab/conditionalpartprefab_postfix.xml"] = Plain(Text("""<PostfixCondition Type="Hide" SourcePartPrefabPostfix="_S"><TargetPart PartName="Beard"/></PostfixCondition>""")),
            ["character/descriptors/boneoffset/boneoffsetsample.xml"] = Plain(Text("""<BoneDesc PrefabName="CD_Hat"><Skeleton Path="1_pc/Body.pabc"><Bone boneName="Bip01 Head" Scale="0.9 0.9 0.9"/></></>""")),
        };
        FakeGame.Write(game, "0009", files);

        byte[] one = [0, 0, 0x80, 0x3F];
        var item = FakeGame.Table(4, Coat, "Coat", [7, .. one, .. one, .. one, .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(GameChecksum.Calculate("cd_phm_coat_s"u8)), 9]);
        byte[] Colouring(string first, byte dirt, byte variant) => [.. Counted(first), .. Counted(""), .. Counted(""), dirt, .. new byte[11], variant];
        var dye = FakeGame.Table(4, 1, "Coat", [.. BitConverter.GetBytes(1), .. Counted("Part"), 0, 255, 255, .. Colouring("cloth", 0, 0), .. BitConverter.GetBytes(1), .. Colouring("Metal", 1, 2), .. Counted("coat.pac")]);
        Tables(game, ("iteminfo", item), ("partprefabdyeslotinfo", dye), Fabric, Colours(9, [new(1, 2, 3), new(4, 5, 6)]));
    }
    private static (byte[], int, byte) Plain(byte[] data) => (data, data.Length, 0);
    private static void Tables(string game, params (string Name, (byte[] Header, byte[] Body) Table)[] tables) =>
        FakeGame.Write(game, "0008", tables.SelectMany(t => new[] { (t.Name + ".staticinfoheader", t.Table.Header), (t.Name + ".staticinfobody", t.Table.Body) })
            .ToDictionary(t => "gamedata/binarystaticinfo__/bin/" + t.Item1, t => Plain(t.Item2)));
    private static (string, (byte[], byte[])) Fabric => ("partprefabdyetexturepalleteinfo", FakeGame.Table(2, DyerMaterial, "Fabric", [.. Counted("metal"), .. Counted("ui/texture/icon/a.dds"), .. Counted("character/texture/b.dds")]));
    private static (string, (byte[], byte[])) Colours(uint group, DyeColour[] shades) =>
        ("dyecolorgroupinfo", FakeGame.Table(4, group, "Dye", [.. new byte[4], .. BitConverter.GetBytes(shades.Length), .. shades.SelectMany(s => (byte[])[s.B, s.G, s.R, 255, .. new byte[18]])]));

    // A dyer with one dye and one material.
    internal const ushort DyerMaterial = 5;
    internal static uint DyerGroup => DyeText.Regions[1];
    internal static DyeParts Dyer(string game)
    {
        Tables(game, ("partprefabdyeslotinfo", FakeGame.Table(4, 1, "Coat", [.. new byte[4], 255, 255, .. Counted("coat.pac")])), Fabric, Colours(DyerGroup, [.. Enumerable.Range(0, 109).Select(i => new DyeColour((byte)i, 1, 2))]));
        return new(new GameFiles(game));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void AnItemBecomesAModelToDraw()
    {
        using var temp = new TempFolder();
        Install(temp.Root);
        var files = new CharacterFiles(temp.Root);
        var prefabs = new PrefabPieces(files, new WearRules(files));
        var items = new ItemModels(new GameFiles(temp.Root), prefabs);
        var dyes = new DyeParts(new GameFiles(temp.Root));

        var piece = items.Of(Coat, CharacterBuild.Man).Single();
        Assert.AreEqual(new Piece("Upperbody", Model, "", 0, "Upperbody", 0.25f, "s"), piece);
        Assert.IsEmpty(items.Of(Coat, CharacterBuild.Woman), "Men's clothes do not fit her.");
        Assert.IsEmpty(items.Of(Coat + 1, CharacterBuild.Man));

        var model = WornModel.Load(files, dyes, piece, CharacterBuild.Man);
        var part = model.Parts.Single();
        Assert.AreEqual(("part", 0, 3, true), (part.Name, part.Start, part.Count, part.Cut));
        CollectionAssert.AreEqual((string?[])[Picture, null, null, null], part.Cloth!.Own.ToArray());
        CollectionAssert.AreEqual((int?[])[0, null, null], part.Dye!.Slots.ToArray());
        Assert.AreEqual(("cloth", false), (part.Dye.Materials[0], part.Dye.Dirt[0]));
        Assert.AreEqual(("metal", true), (dyes.Of(Model, 2)["part"].Materials[0], dyes.Of(Model, 2)["part"].Dirt[0]));
        Assert.AreEqual(("character/texture/b.dds", "ui/texture/icon/a.dds"), (dyes.Fabrics[5]["metal"], dyes.Pictures[5]["metal"]));
        CollectionAssert.AreEqual((DyeColour[])[new(1, 2, 3), new(4, 5, 6)], dyes.Colours[9].ToArray());
        CollectionAssert.AreEqual((uint[])[0, 1, 2], model.Indices);
        var vertex = model.Vertices[1];
        Assert.AreEqual((new Vector3(11, 2, 3), new Vector2(0.5f, 0.25f)), (vertex.Position, vertex.Uv));
        // Both influences are on the one bone of the palette, the second in the skeleton.
        Assert.AreEqual((191, 64, 1, 1), (vertex.Weight0, vertex.Weight1, vertex.Bone0, vertex.Bone1));
        Assert.IsFalse(model.Rigid);
        Assert.AreEqual(2, WornModel.Load(files, dyes, piece, CharacterBuild.Woman).Vertices[0].Bone0);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void RulesForClothesAreRead()
    {
        using var temp = new TempFolder();
        Install(temp.Root);
        var files = new CharacterFiles(temp.Root);
        var rules = new WearRules(files);
        Assert.AreEqual(0.02f, rules.Leads.Single().Value);
        Assert.IsTrue(rules.Presses["Cloak"].SetEquals(["Upperbody", "Hand"]));
        Assert.IsTrue(rules.Hides["s"].SetEquals(["Beard"]));
        Assert.AreEqual(("cd_hat", "1_pc/body.pabc", 0.9f), rules.HeadSizes.Single());
        // The rule of the pelvis is for that bone alone.
        CollectionAssert.AreEqual((float[])[0.25f, 0.5f, 0.25f], rules.LeadShares(files.Skeleton(CharacterBuild.Woman)));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SkeletonBonesStandOnTheirParents()
    {
        var skeleton = CharacterSkeleton.Parse([.. Skeleton("a", "b", "c"), 9, 9]);
        CollectionAssert.AreEqual((string[])["a", "b", "c"], skeleton.Names.ToArray());
        Assert.AreEqual(new Vector3(0, 3, 0), skeleton.Rest[2].Translation);
        Assert.AreEqual(1, skeleton.Find(GameChecksum.Calculate("b"u8)));
        Assert.IsNull(skeleton.Find(1));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterSkeleton.Parse(Skeleton()));
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterSkeleton.Parse(new byte[400]));
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void MaterialsKeepValuesAsTheShaderHasThem()
    {
        var material = CharacterMaterial.Parse(Materials("SkinnedMeshCloth_Ver2", TextureParameter("_overlayColorTexture", "a/NoneTexture.dds") + """
            <MaterialParameterColor _name="_tintColorR" _value="#FF800040"/><MaterialParameterColor _name="_tintColorG" _value=""/>
            <MaterialParameterByte4 _name="_dyeingGlobalOpacity" _value="-1"/><MaterialParameterHalf2 _name="_dyeingBlendTextureTranslation" _value="15360"/>
            <MaterialParameterBitFlag32 _name="_colorBlendingFlag" _value="34"/>
            """), 3)["part"];
        Assert.AreEqual((MaterialKind.Cloth, true, 0), (material.Kind, material.Layered, material.Textures.Count));
        Assert.AreEqual(new Vector4(255, 128, 0, 64), material.Values["_tintColorR"]);
        Assert.IsFalse(material.Values.ContainsKey("_tintColorG"));
        Assert.AreEqual(new Vector4(255), material.Values["_dyeingGlobalOpacity"]);
        Assert.AreEqual(new Vector4(1, 0, 0, 0), material.Values["_dyeingBlendTextureTranslation"]);

        var cloth = ClothMaterial.From(material, path => path.EndsWith("_n.dds", StringComparison.Ordinal));
        Assert.AreEqual(3, cloth.Tiles.Count(t => t is not null), "The layered material has dirt of its own for each layer.");
        Assert.AreEqual(1, BitConverter.SingleToInt32Bits(cloth.Constants[0]));
        Assert.AreEqual(34, BitConverter.SingleToInt32Bits(cloth.Constants[2]));
        Assert.AreEqual(0, cloth.Constants.Length % 4);
        var lamp = new CharacterMaterial(material.Shader, new Dictionary<string, string> { ["_emissiveIntensityTexture"] = "lamp" }, new Dictionary<string, Vector4> { ["_emissiveColor"] = new(255, 51, 0, 255), ["_emissiveIntensity"] = new(2, 0, 0, 0) });
        var lit = ClothMaterial.From(lamp, path => path == "lamp");
        Assert.AreEqual(("lamp", "1 0.2 0 2"), (lit.Tiles[^1], string.Join(' ', lit.Constants[^4..])));
        Assert.AreEqual(0, ClothMaterial.From(lamp, _ => false).Constants[^1], "Without its picture nothing shines.");
        Assert.ThrowsExactly<InvalidDataException>(() => CharacterMaterial.Parse(Text("<ModelPropertyList>"), 0));

        MaterialKind Kind(string shader) => new CharacterMaterial(shader, material.Textures, material.Values).Kind;
        CollectionAssert.AreEqual((MaterialKind[])[MaterialKind.Eye, MaterialKind.EyeCover, MaterialKind.Hair, MaterialKind.Skin, MaterialKind.Cloth],
            (MaterialKind[])[Kind("SkinnedMeshEye"), Kind("SkinnedMeshEyeCover"), Kind("SkinnedMeshAnimalHair"), Kind("SkinnedMeshSkin"), Kind("SkinnedMeshStandard")]);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void SocketsGiveBoneAndPlace()
    {
        var sockets = CharacterSockets.Parse(Text("""
            <Socket Name="Outside"/><SocketList><Socket Name="Hip" Parent="Bip01" Rotation="0 0 0 0" Translation="1 2 3"/><Socket Name="Hip" Parent="Other"/></SocketList>
            """));
        Assert.HasCount(1, sockets);
        Assert.AreEqual(("Bip01", Matrix4x4.CreateTranslation(1, 2, 3)), sockets["Hip"]);
        var carried = CharacterSockets.ParseCarried(Text("""<PartInOutSocket PartName="CD_MainWeapon_Bow" InSocketBone="Back" Visible="Out"/>"""));
        Assert.AreEqual(("Back", null, true), carried["MainWeapon_Bow"]);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void HolesNeedClearAndFullPixels()
    {
        byte[] clear = [0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF], full = new byte[8];
        static bool Holes(string format, params byte[][] blocks) => GameTexture.Parse(CharacterTests.Texture(format, 8, 1, [], blocks)).HasHoles();
        Assert.IsTrue(Holes("DXT1", clear, full, full, full));
        Assert.IsFalse(Holes("DXT1", full, full, full, full));
        Assert.IsFalse(Holes("DXT1", clear, clear, clear, clear));
        // Alpha 0 and 255 with every pixel on the first, then on the second.
        byte[] first = [0, 255, .. new byte[14]], second = [255, 0, .. new byte[14]];
        Assert.IsTrue(Holes("DXT5", first, second, second, second));
        Assert.IsFalse(Holes("DXT5", second, second, second, second));
        Assert.IsFalse(Holes("ATI1", full, full, full, full));
    }

    [TestMethod]
    [TestCategory("Game")]
    public void GearOfTheInstalledGameReads()
    {
        const int step = 20;
        string game = SyncTests.InstalledGame();
        var files = new CharacterFiles(game);
        var rules = new WearRules(files);
        Assert.IsTrue(rules.Presses.Count > 0 && rules.Leads.Count > 0 && rules.Hides.Count > 0 && rules.HeadSizes.Count > 0);
        var prefabs = new PrefabPieces(files, rules);
        var items = new ItemModels(new GameFiles(game), prefabs);
        var dyes = new DyeParts(new GameFiles(game));
        foreach (uint character in CharacterFigure.Characters)
        {
            var figure = new CharacterFigure(character, files, prefabs, rules);
            Assert.IsTrue(figure.Body.ContainsKey("Head") && figure.Outfit.Count > 0 && figure.Carried.Count > 0);
            Parallel.ForEach(figure.Body.Values.Concat(figure.Outfit.Values), piece => WornModel.Load(files, dyes, piece, figure.Build));
        }
        int read = 0, refused = 0;
        Parallel.ForEach(items.Items.Order().Where((_, i) => i % step == 0).SelectMany(i => items.Of(i, CharacterBuild.Man)).Distinct(), piece =>
        {
            // Animals have clothes too, on bones that people do not have.
            try { WornModel.Load(files, dyes, piece, CharacterBuild.Man); Interlocked.Increment(ref read); }
            catch (InvalidDataException) { Interlocked.Increment(ref refused); }
        });
        Assert.IsTrue(read > 0 && refused < read / 10, $"{read} read, {refused} refused");
    }
}
