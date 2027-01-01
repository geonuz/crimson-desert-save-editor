using System.Numerics;
using CDSE.App.Preview;
using CDSE.Core.Characters;
using Vortice.Direct3D11;

namespace CDSE.Tests;

[TestClass]
public sealed class FacePaintTests
{
    private const string HeadModel = "character/model/1_pc/1_phm/head/head/a.pac", BodyModel = "character/model/1_pc/1_phm/nude/a.pac";
    private static readonly Dictionary<string, string> SkinTextures = new() { ["_baseColorTexture"] = "skin", ["_normalTexture"] = "normal", ["_materialTexture"] = "surface" };

    private static CharacterMaterial Material(Dictionary<string, string> textures, params (string Name, Vector4 Value)[] values)
        => new("SkinnedMeshSkin", textures, values.ToDictionary(v => v.Name, v => v.Value));

    private static FaceValues Shop(Action<FaceValues> set) { var values = new FaceValues(); set(values); return values; }

    [TestMethod]
    [TestCategory("Unit")]
    public void SkinTakesWhatIsMeantForItsPlace()
    {
        var values = Shop(v =>
        {
            foreach (string name in (string[])["Scar", "Dirt"]) v.Numbers[$"_skin{name}Property.Opacity"] = 1;
            v.Numbers["_skinTattooProperty.Opacity"] = 0;
            for (int slot = 1; slot <= 3; slot++) v.Pictures[$"_blendColorTexture{slot}"] = new($"picture{slot}", null);
            v.Numbers["_skinScarLayout.ScaleX"] = 0.5f; v.Numbers["_skinScarTranslation.Y"] = 0.25f; v.Numbers["_skinScarRotation"] = 1;
            foreach (string name in (string[])["Shading", "Lip"]) { v.Pictures[$"_face{name}Texture"] = new(name, null); v.Numbers[$"_face{name}Property.Opacity"] = 0.7f; }
            v.Pictures["_faceShadingTextureNeck"] = new("neck", null); v.Pictures["_faceCheekTexture"] = null; v.Numbers["_faceCheekProperty.Opacity"] = 1;
        });
        SkinLook Look(string model, string part, params (string, Vector4)[] own) => SkinLook.From(Material(SkinTextures, own), model, part, values, ("before", "behind"), path => path != "normal");
        static string[] Pictures(SkinLook look) => [.. look.Layers.Select(l => l.Picture.Colour)];

        var face = Look(HeadModel, "head");
        Assert.AreEqual((SkinPlace.Face, "skin", null, "before"), (face.Place, face.Colour, face.Normal, face.Shadow));
        CollectionAssert.AreEqual((string[])["picture1", "picture3", "Shading", "Lip"], Pictures(face), "Nothing is left of a drawing that cannot be seen or was not chosen.");
        Assert.AreEqual((new Vector2(0.5f, 1), new Vector2(0, 0.25f), 1f, false), (face.Layers[0].Size, face.Layers[0].Shift, face.Layers[0].Turn, face.Layers[0].Makeup));

        var neck = Look(BodyModel, "head_01", ("_skinFlags", Vector4.UnitX));
        Assert.AreEqual((SkinPlace.Neck, "behind"), (neck.Place, neck.Shadow));
        CollectionAssert.AreEqual((string[])["neck"], Pictures(neck));
        var hand = Look(BodyModel, "nude_hand");
        Assert.AreEqual((SkinPlace.Hand, 0, null, false), (hand.Place, hand.Layers.Count, hand.Shadow, hand.Painted));
        CollectionAssert.AreEqual((string[])["picture1", "picture3"], Pictures(Look(BodyModel, "nude")));
        Assert.IsFalse(SkinLook.From(Material(SkinTextures), BodyModel, "nude", null, null, _ => true).Painted);
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void EyesAndHairFallBackToTheirMaterial()
    {
        var eye = Material(new() { ["_irisDiffuseTexture"] = "iris" }, ("_eyeProperty0", new(51, 0, 255, 255)), ("_pupilColor", new(255, 0, 0, 255)));
        Assert.AreEqual((null, "iris", 1f, 0.2f, 0.5f, new Vector4(1, 0, 0, 1)), Eye(null));
        Assert.AreEqual((null, "iris", 0.4f, 0.1f, 0.75f, Vector4.UnitW), Eye(Shop(v =>
        {
            v.Numbers["_eyeProperty0.IrisSize"] = 0.4f; v.Numbers["_eyeProperty0.PupilStretchMinSize"] = 0.1f; v.Numbers["_eyeProperty0.PupilStretchMaxSize"] = 0.5f; v.Numbers["_eyeProperty0.PupilSize"] = 0; v.Numbers["_irisBrightness"] = 0.75f; v.Colours["_pupilColor"] = new(0, 0, 0, 255);
        })));
        Assert.AreEqual((0.5f, 0f), (EyeLook.From(eye, null, _ => true).Contrast, EyeLook.From(Material([], ("_eyeProperty2", default)), null, _ => true).Contrast));
        (string?, string?, float, float, float, Vector4) Eye(FaceValues? values) => EyeLook.From(eye, values, _ => true) is var e ? (e.Ball, e.Iris, e.IrisSize, e.PupilSize, e.Brightness, e.PupilColour) : default;

        var hair = Material([], ("_hairDyeingColor", new(0, 255, 0, 255)), ("_hairDyeingProperty", new(51, 102, 0, 0)));
        var own = HairLook.From(hair, null, _ => true);
        Assert.AreEqual((Vector4.UnitY + Vector4.UnitW, 0.2f, 0.4f, Vector3.One), (own.Dye, own.Roughness, own.Opacity, own.Lengths));
        var dyed = HairLook.From(hair, Shop(v =>
        {
            v.Colours["_hairDyeingColor"] = new(255); v.Colours["_hairTailColor"] = new(255, 0, 0, 255); v.Numbers["_hairInnerTailProperty.TailOpacity"] = 0.5f; v.Numbers["_hairLengthRatio1"] = 0.3f;
        }), _ => true);
        Assert.AreEqual((Vector4.One, new Vector4(1, 0, 0, 0.5f), 0f, new Vector3(1, 0.3f, 1)), (dyed.Dye, dyed.Tail, dyed.Inner.W, dyed.Lengths));
    }

    // Only a build with the shaders can paint.
    internal static PreviewDevice Software()
    {
        if (!PreviewDevice.HasShaders) Assert.Inconclusive("Built without the shaders of the preview.");
        return new(software: true);
    }

    private const int Side = 64;
    private static GameTexture Plain(params byte[] colour) => new(TextureFormat.Rgba8, Side, Side, [Enumerable.Repeat(colour, Side * Side).SelectMany(c => c).ToArray()]);

    // The pixel at a place of the sheet, 0 to 1.
    private static unsafe byte[] Pixel(PreviewDevice gpu, ID3D11ShaderResourceView view, float x, float y)
    {
        using var resource = view.Resource;
        using var texture = resource.QueryInterface<ID3D11Texture2D>();
        var description = texture.Description with { Usage = ResourceUsage.Staging, BindFlags = BindFlags.None, CPUAccessFlags = CpuAccessFlags.Read, MiscFlags = ResourceOptionFlags.None };
        using var copy = gpu.Device.CreateTexture2D(description);
        gpu.Context.CopyResource(copy, texture);
        var data = gpu.Context.Map(copy, 0, MapMode.Read);
        int size = description.Format == Vortice.DXGI.Format.R8G8_UNorm ? 2 : 4;
        byte[] pixel = new ReadOnlySpan<byte>((byte*)data.DataPointer + (int)(y * description.Height) * (int)data.RowPitch + (int)(x * description.Width) * size, size).ToArray();
        gpu.Context.Unmap(copy, 0);
        return pixel;
    }

    private static void AreClose(byte[] actual, params byte[] expected)
        => Assert.IsTrue(actual.Zip(expected).All(p => Math.Abs(p.First - p.Second) <= 2), $"{string.Join(", ", actual)}, not {string.Join(", ", expected)}");

    [TestMethod]
    [TestCategory("Unit")]
    public void SkinIsPaintedInLayers()
    {
        // Middle grey takes on exactly the colour it is given.
        var textures = new Dictionary<string, GameTexture>
        {
            ["skin"] = Plain(128, 128, 128, 255), ["surface"] = Plain(0, 102, 0, 255), ["normal"] = Plain(128, 128, 255, 255),
            ["drawing"] = Plain(128, 128, 128, 255), ["bumps"] = Plain(255, 128, 0, 255), ["lips"] = Plain(255, 0, 0, 255), ["shadow"] = Plain(128, 128, 128, 255), ["ink"] = Plain(0, 0, 0, 255),
        };
        using var gpu = Software();
        var held = new Dictionary<(string, bool), ID3D11ShaderResourceView>();
        using var painter = new FacePainter(gpu);
        ID3D11ShaderResourceView? Held(string path, bool colour) => held.TryGetValue((path, colour), out var view) ? view : textures.TryGetValue(path, out var texture) ? held[(path, colour)] = gpu.Load(texture, colour) : null;
        void IsRough(PaintedSkin skin, byte roughness, float x = 0.5f, float y = 0.5f) => AreClose(Pixel(gpu, skin.Surface, x, y), 0, roughness, 0, 255);
        PaintedSkin Paint(FaceValues values, string? shadow = null) => painter.Paint(SkinLook.From(Material(SkinTextures), HeadModel, "head", values, (shadow, null), _ => true), Held);

        using (var tinted = Paint(Shop(v => { v.Colours["_skinBaseColor"] = new(200, 100, 50, 255); v.Numbers["_skinBaseProperty.Roughness"] = 0.6f; })))
        {
            AreClose(Pixel(gpu, tinted.Colour, 0.5f, 0.5f), 200, 100, 50);
            IsRough(tinted, 153);
            Assert.IsNull(tinted.Normal);
        }
        // A quarter of the sheet, up and to the right.
        using (var drawn = Paint(Shop(v =>
        {
            v.Pictures["_blendColorTexture2"] = new("drawing", "bumps"); v.Colours["_skinTattooColor"] = new(0, 0, 255, 255); v.Numbers["_skinTattooProperty.Opacity"] = 1;
            v.Numbers["_skinTattooLayout.ScaleX"] = v.Numbers["_skinTattooLayout.ScaleY"] = 0.25f; v.Numbers["_skinTattooTranslation.X"] = v.Numbers["_skinTattooTranslation.Y"] = 0.25f;
        })))
        {
            AreClose(Pixel(gpu, drawn.Colour, 0.75f, 0.25f), 0, 0, 255);
            AreClose(Pixel(gpu, drawn.Colour, 0.25f, 0.75f), 128, 128, 128);
            AreClose(Pixel(gpu, drawn.Normal!, 0.75f, 0.25f), 255, 128);
            AreClose(Pixel(gpu, drawn.Normal!, 0.25f, 0.75f), 128, 128);
        }
        using (var made = Paint(Shop(v => { v.Pictures["_faceLipTexture"] = new("lips", null); v.Colours["_faceLipColor"] = new(255, 0, 0, 255); v.Numbers["_faceLipProperty.Opacity"] = 1; v.Numbers["_faceLipProperty.Roughness"] = 0.4f; })))
        {
            AreClose(Pixel(gpu, made.Colour, 0.5f, 0.5f), 255, 0, 0);
            var surface = Pixel(gpu, made.Surface, 0.5f, 0.5f);
            Assert.IsTrue(surface[0] > 100 && Math.Abs(surface[1] - 51) <= 2, "Lips shine.");
        }
        // A shadow holds back that share of the light, not of what a screen shows.
        using (var dark = Paint(new(), "shadow")) AreClose(Pixel(gpu, dark.Colour, 0.5f, 0.5f), 92, 92, 92);
        // Half of a black tattoo leaves half of what a screen shows, half of black dirt leaves half of the light.
        foreach (var (slot, name, left) in ((int, string, byte)[])[(2, "Tattoo", 64), (3, "Dirt", 92)])
        {
            using var inked = Paint(Shop(v => { v.Pictures[$"_blendColorTexture{slot}"] = new("ink", null); v.Numbers[$"_skin{name}Property.Opacity"] = 0.5f; }));
            AreClose(Pixel(gpu, inked.Colour, 0.5f, 0.5f), left, left, left);
        }
        // A scar takes on the colour of the skin, what is drawn on the skin does not.
        foreach (var (slot, name, colour) in ((int, string, byte[])[])[(1, "Scar", [200, 100, 50]), (3, "Dirt", [128, 128, 128])])
        {
            using var drawn = Paint(Shop(v => { v.Colours["_skinBaseColor"] = new(200, 100, 50, 255); v.Pictures[$"_blendColorTexture{slot}"] = new("drawing", null); v.Numbers[$"_skin{name}Property.Opacity"] = 1; }));
            AreClose(Pixel(gpu, drawn.Colour, 0.5f, 0.5f), colour);
        }
        // Without a surface skin is as smooth as can be, and the barbershop makes it rougher.
        textures.Remove("surface");
        foreach (var view in held.Values) view.Dispose();
        held.Clear();
        using (var smooth = Paint(Shop(v => v.Numbers["_skinBaseProperty.Roughness"] = 0.6f))) IsRough(smooth, 51);
        textures["surface"] = Plain(0, 102, 0, 255);
        // A picture that the game does not have leaves nothing.
        using (var missing = Paint(Shop(v => { v.Pictures["_blendColorTexture1"] = new("missing", null); v.Numbers["_skinScarProperty.Opacity"] = 1; }))) AreClose(Pixel(gpu, missing.Colour, 0.5f, 0.5f), 128, 128, 128);
        foreach (var view in held.Values) view.Dispose();
    }

    [TestMethod]
    [TestCategory("Unit")]
    public void AnEyeHasItsPupilInTheMiddle()
    {
        using var gpu = Software();
        // The pupil fills a tenth of its picture, across.
        var dot = Enumerable.Range(0, Side * Side).SelectMany(i => new byte[] { 0, 0, 0, (byte)(Math.Abs(i % Side - Side / 2) < Side / 20 && Math.Abs(i / Side - Side / 2) < Side / 20 ? 255 : 0) }).ToArray();
        using ID3D11ShaderResourceView ball = gpu.Load(Plain(200, 200, 200, 255), true), iris = gpu.Load(Plain(0, 0, 100, 255), true), pupil = gpu.Load(new(TextureFormat.Rgba8, Side, Side, [dot]), false);
        using var painter = new FacePainter(gpu);
        using var eye = painter.Paint(new EyeLook("ball", "iris", "pupil", null, 0.25f, 0.1f, 0.5f, 0, new(1, 0, 0, 1)), (path, _) => path switch { "ball" => ball, "iris" => iris, "pupil" => pupil, _ => null });
        AreClose(Pixel(gpu, eye, 0.5f, 0.5f), 255, 0, 0, 255);
        AreClose(Pixel(gpu, eye, 0.3f, 0.5f), 0, 0, 100, 255);
        AreClose(Pixel(gpu, eye, 0.1f, 0.5f), 200, 200, 200, 255);
    }

    [TestMethod]
    [TestCategory("Game")]
    public void FacesOfTheInstalledGamePaint()
    {
        var files = new CharacterFiles(SyncTests.InstalledGame());
        var rules = new WearRules(files);
        var prefabs = new PrefabPieces(files, rules);
        var shadows = new HairShadows(files, prefabs);
        using var gpu = Software();
        foreach (uint character in CharacterFigure.Characters)
        {
            var figure = new CharacterFigure(character, files, prefabs, rules);
            var values = figure.Shop.Values(null);
            var held = new List<ID3D11ShaderResourceView>();
            using var painter = new FacePainter(gpu);
            ID3D11ShaderResourceView Held(string path, bool colour) { var view = gpu.Load(files.Texture(path), colour); held.Add(view); return view; }
            var materials = figure.Body.Values.Where(p => p.Name is "Head" or "EyeLeft").SelectMany(piece => CharacterMaterial.Parse(files.Extract(piece.Model.Replace("/model/", "/modelproperty/", StringComparison.Ordinal) + "_xml"), piece.Variant).Select(m => (Piece: piece, Part: m.Key, Material: m.Value))).ToList();
            var (head, part, material) = materials.Single(m => m.Material.Kind == MaterialKind.Skin);
            var look = SkinLook.From(material, head.Model, part, values[head.Name], shadows.Of(figure.Body["Hair"]), files.Contains);
            Assert.IsTrue(look is { Place: SkinPlace.Face, Painted: true, Colour: not null, Normal: not null, Shadow: not null }, $"{character} {look.Place} {look.Colour} {look.Normal} {look.Shadow}");
            using var skin = painter.Paint(look, Held);
            using var eye = painter.Paint(EyeLook.From(materials.Single(m => m.Material.Kind == MaterialKind.Eye).Material, values["EyeLeft"], files.Contains), Held);
            // The middle of a face is not dark, that of an eye is.
            Assert.IsGreaterThan(30, Pixel(gpu, skin.Colour, 0.5f, 0.5f)[0]);
            Assert.IsLessThan(30, Pixel(gpu, eye, 0.5f, 0.5f)[0]);
            foreach (var view in held) view.Dispose();
        }
    }
}
