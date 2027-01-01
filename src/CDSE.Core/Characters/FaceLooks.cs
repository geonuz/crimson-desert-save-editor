using System.Numerics;

namespace CDSE.Core.Characters;

public enum SkinPlace { Face, Neck, Body, Hand }

// Something painted on skin. A picture of make-up tells by its red where it goes, any other by its alpha.
// Size, Shift and Turn place the picture on the sheet: 1 is the whole sheet, up is positive.
public sealed record SkinLayer(FacePicture Picture, bool Makeup, Vector4 Colour, float Opacity, float Roughness)
{
    public Vector2 Size { get; init; } = Vector2.One;
    public Vector2 Shift { get; init; }
    public float Turn { get; init; }
    // Takes on the colour of the skin.
    public bool InSkin { get; init; }
    public bool Ink { get; init; }
    public bool Wet { get; init; }
}

// What a part of the skin looks like. Colours are 0 to 1 with their strength in W; numbers that the barbershop sets are neutral at 0.5.
public sealed class SkinLook
{
    private static readonly (string Name, int Slot)[] Pictures = [("Scar", 1), ("Tattoo", 2), ("Dirt", 3)];
    private static readonly string[] Makeup = ["Shading", "Highlighter", "Cheek", "EyeShadowMain", "EyeShadowDown", "EyeShadowUp", "EyelineGlitter", "EyelineLower", "Eyeline", "Lip", "LipSub"];
    private const int NeckFlag = 1;
    private const float Neutral = 0.5f;

    public SkinPlace Place { get; private init; }
    public string? Colour { get; private init; }
    public string? Normal { get; private init; }
    // Red shine, green roughness, blue how far light spreads inside.
    public string? Surface { get; private init; }
    // Small repeating pictures of the pores, and where they show.
    public string? PoreMask { get; private init; }
    public string? PoreNormal { get; private init; }
    public string? PoreSurface { get; private init; }
    public float PoreSize { get; private init; }
    public float PoreStrength { get; private init; }
    public Vector4 Tint { get; private init; }
    public float Brightness { get; private init; } = Neutral;
    public float Roughness { get; private init; } = Neutral;
    public float Softness { get; private init; } = Neutral;
    // From the lowest to the topmost.
    public IReadOnlyList<SkinLayer> Layers { get; private init; } = [];
    // What the hair darkens.
    public string? Shadow { get; private init; }

    // Without anything of its own the textures of the game will do.
    public bool Painted => Layers.Count > 0 || Shadow is not null || Tint.W > 0 || Brightness != Neutral || Roughness != Neutral || Softness != Neutral;

    // values: of the place of the figure that the model is at.
    public static SkinLook From(CharacterMaterial material, string model, string part, FaceValues? values, (string? Face, string? Head)? shadows, Func<string, bool> exists)
    {
        var place = ((int)material.Number("_skinFlags") & NeckFlag) != 0 ? SkinPlace.Neck : part.Contains("_hand", StringComparison.Ordinal) ? SkinPlace.Hand
            : model.Contains("/head/head/", StringComparison.Ordinal) ? SkinPlace.Face : SkinPlace.Body;
        string? Texture(string name) => material.Textures.TryGetValue(name, out var path) && exists(path) ? path : null;
        values ??= new();
        return new()
        {
            Place = place, Colour = Texture("_baseColorTexture"), Normal = Texture("_normalTexture"), Surface = Texture("_materialTexture"),
            PoreMask = Texture("_skinDetailMaskTexture"), PoreNormal = Texture("_skinDetailNormalTexture"), PoreSurface = Texture("_skinDetailMaterialTexture"),
            PoreSize = material.Number("_skinDetailScale"), PoreStrength = material.Number("_skinDetailOpacity"),
            Tint = values.Colour("_skinBaseColor"), Brightness = values.Number("_skinBaseProperty.Brightness", Neutral),
            Roughness = values.Number("_skinBaseProperty.Roughness", Neutral), Softness = values.Number("_skinBaseSubsurface", Neutral),
            Layers = [.. PicturesOn(place, values), .. MakeupOn(place, values)],
            Shadow = place switch { SkinPlace.Face => shadows?.Face, SkinPlace.Neck => shadows?.Head, _ => null },
        };
    }

    // The pictures are drawn for the sheets of face and body; hands and neck have others.
    private static IEnumerable<SkinLayer> PicturesOn(SkinPlace place, FaceValues values)
        => from p in place is SkinPlace.Face or SkinPlace.Body ? Pictures : []
           let picture = values.Pictures.GetValueOrDefault($"_blendColorTexture{p.Slot}")
           let own = "_skin" + p.Name
           let opacity = values.Number(own + "Property.Opacity")
           where picture is not null && opacity > 0
           select new SkinLayer(picture, false, values.Colour(own + "Color"), opacity, values.Number(own + "Property.Roughness", Neutral))
           {
               Size = new(values.Number(own + "Layout.ScaleX", 1), values.Number(own + "Layout.ScaleY", 1)),
               Shift = new(values.Number(own + "Translation.X"), values.Number(own + "Translation.Y")), Turn = values.Number(own + "Rotation"),
               InSkin = p.Name == "Scar", Ink = p.Name == "Tattoo",
           };

    // Of the make-up only the shading reaches the neck.
    private static IEnumerable<SkinLayer> MakeupOn(SkinPlace place, FaceValues values)
        => from name in place switch { SkinPlace.Face => Makeup, SkinPlace.Neck => Makeup[..1], _ => [] }
           let picture = values.Pictures.GetValueOrDefault($"_face{name}Texture{(place == SkinPlace.Neck ? "Neck" : "")}")
           let opacity = values.Number($"_face{name}Property.Opacity")
           where picture is not null && opacity > 0
           select new SkinLayer(picture, true, values.Colour($"_face{name}Color"), opacity, values.Number($"_face{name}Property.Roughness", Neutral)) { Wet = name.StartsWith("Lip", StringComparison.Ordinal) };
}

// An eye: a ball with an iris and a pupil on it. IrisSize and Brightness are neutral at 0.5; PupilSize is the radius of the pupil, the sheet being 2 wide.
// Contrast: how much the iris gains.
public sealed record EyeLook(string? Ball, string? Iris, string? Pupil, string? Depth, float IrisSize, float PupilSize, float Brightness, float Contrast, Vector4 PupilColour)
{
    private const string Sizes = "_eyeProperty0";
    // It goes with how bright it is. At the middle of that the pupil is as wide as the player set it.
    private const float ContrastByDay = 0.5f;

    public static EyeLook From(CharacterMaterial material, FaceValues? values, Func<string, bool> exists)
    {
        string? Texture(string name) => material.Textures.TryGetValue(name, out var path) && exists(path) ? path : null;
        var own = material.Values.TryGetValue(Sizes, out var sizes) ? sizes / byte.MaxValue : new(0.5f, 0.15f, 0.45f, 0.5f);
        values ??= new();
        float pupil = float.Lerp(values.Number(Sizes + ".PupilStretchMinSize", own.Y), values.Number(Sizes + ".PupilStretchMaxSize", own.Z), values.Number(Sizes + ".PupilSize", own.X));
        return new(Texture("_baseColorTexture"), Texture("_irisDiffuseTexture"), Texture("_pupilTexture"), Texture("_irisHeightTexture"),
            values.Number(Sizes + ".IrisSize", own.W), pupil, values.Number("_irisBrightness", 0.5f), material.Values.TryGetValue("_eyeProperty2", out var second) && second.Y == 0 ? 0 : ContrastByDay,
            values.Colours.ContainsKey("_pupilColor") ? values.Colour("_pupilColor") : material.Colour("_pupilColor"));
    }
}

// Hair, beard, brows or lashes. Inner is the colour at the roots, Tail at the tips: their strength in W, and how far they reach.
public sealed record HairLook(string? Colour, string? Surface, string? Mask, string? Flow, Vector4 Dye, Vector4 Inner, float InnerReach, Vector4 Tail, float TailReach,
    float Opacity, float Roughness, float Brightness, Vector3 Lengths)
{
    private const int FurFlag = 2;
    // How much it looks like a solid thing instead of single strands. Fur lies as the surface under it does.
    public float Thickness { get; private init; }
    public bool Fur { get; private init; }

    public static HairLook From(CharacterMaterial material, FaceValues? values, Func<string, bool> exists)
    {
        const string property = "_hairDyeingProperty", ends = "_hairInnerTailProperty.";
        string? Texture(string name) => material.Textures.TryGetValue(name, out var path) && exists(path) ? path : null;
        var own = material.Values.TryGetValue(property, out var set) ? set / byte.MaxValue : new(0.5f, 1, 0, 0);
        values ??= new();
        Vector4 End(string name) => values.Colour($"_hair{name}Color") with { W = values.Number($"{ends}{name}Opacity") };
        return new(Texture("_baseColorTexture"), Texture("_materialTexture"), Texture("_maskTexture"), Texture("_flowTexture"),
            values.Colours.ContainsKey("_hairDyeingColor") ? values.Colour("_hairDyeingColor") : material.Colour("_hairDyeingColor"),
            End("Inner"), values.Number(ends + "InnerArea", 0.5f), End("Tail"), values.Number(ends + "TailArea", 0.5f),
            own.Y * values.Number(property + ".AlphaScale", 1), values.Number(property + ".Roughness", own.X), values.Number("_hairBrightness", 0.5f),
            new(values.Number("_hairLengthRatio0", 1), values.Number("_hairLengthRatio1", 1), values.Number("_hairLengthRatio2", 1)))
        {
            Fur = ((int)material.Number("_hairFlag") & FurFlag) != 0, Thickness = ((int)material.Number("_hairFlag") & FurFlag) != 0 ? 1 : material.Number("_hairThickness"),
        };
    }
}

// The shade that the lids throw on an eye. Strength: what is left of it where the texture has nothing.
public sealed record LidLook(string? Shade, float Strength)
{
    // Some heads do not name the texture that all others name.
    private const string Common = "character/texture/phw_00_eyecovermaterial_0001_sp.dds";
    private const float Full = 127.5f;

    public static LidLook From(CharacterMaterial material, Func<string, bool> exists)
    {
        string path = material.Textures.GetValueOrDefault("_materialTexture", Common);
        return new(exists(path) ? path : null, material.Values.TryGetValue("_eyeCoverDiffuseParameter", out var strength) ? strength.X / Full : 1);
    }
}
