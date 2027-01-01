using System.Numerics;

namespace CDSE.Core.Characters;

// The textures and numbers that the cloth shader takes. A null texture stands for the plain one of its place.
public sealed class ClothMaterial
{
    private const string Layers = "RGB";
    private const int EmblemGrey = 16;
    private static readonly Vector4 Place = new(51, 255, 0, 0), Middle = new(127);
    private static readonly string[] Places = ["_dyeingTransformProperty0", "_dyeingTransformProperty1", "_dyeingTransformProperty3"];
    private static readonly string[] LayeredOwn = ["_overlayColorTexture", "_normalTexture", "_detailMaskTexture", "_colorBlendingMaskTexture"];
    private static readonly string[] PaintedOwn = ["_baseColorTexture", "_normalTexture", "_materialTexture", "_maskTexture"];
    private static readonly string[] Repeating = ["_detailDiffuseMask", "_detailNormalMask", "_detailMaterialMask", "_grimeDiffuseTexture", "_grimeNormalTexture", "_grimeMaterialTexture"];
    private static readonly string[] Emblem = ["_detailDiffuseBlend", "_detailNormalBlend", "_detailMaterialBlend"];
    private const string Shine = "_emissiveIntensityTexture";

    // What the shader's description gives a parameter that a material leaves out; any other is zero.
    private static readonly Dictionary<string, Vector4> Defaults = new(StringComparer.Ordinal)
    {
        [Places[0]] = Place, [Places[1]] = Place, [Places[2]] = Place, ["_dyeingTransformProperty4"] = new(255, 255, 0, 0),
        ["_dyeingPropertyBlend"] = Middle,
        ["_grimeBlendingParameterR"] = new(51, 51, 0, 255), ["_grimeBlendingParameterG"] = new(51, 51, 0, 255), ["_grimeBlendingParameterB"] = new(51, 51, 51, 255),
        ["_grimeBlendingOpacityParameter"] = new(0, 255, 0, 255), ["_grimeBlendingOpacityParameter1"] = new(0, 255, 0, 0),
        ["_scratchRoughness"] = Middle, ["_scratchMetallic"] = Middle,
        ["_dyeingCustomGrimeOpacityMaskR"] = Vector4.UnitX, ["_dyeingCustomGrimeOpacityMaskG"] = Vector4.UnitX, ["_dyeingCustomGrimeOpacityMaskB"] = Vector4.UnitX,
    };
    private static readonly Dictionary<string, string> LayeredTextures = new(StringComparer.Ordinal)
    {
        ["_grimeNormalTextureR"] = "character/texture/cd_texturelayer_001_0101_n.dds", ["_grimeMaterialTextureR"] = "character/texture/cd_texturelayer_001_0101_sp.dds",
        ["_grimeNormalTextureG"] = "character/texture/cd_texturelayer_002_0020_n.dds", ["_grimeMaterialTextureG"] = "character/texture/cd_texturelayer_002_0020_sp.dds",
        ["_grimeNormalTextureB"] = "character/texture/cd_texturelayer_003_0101_n.dds", ["_grimeMaterialTextureB"] = "character/texture/cd_texturelayer_003_0101_sp.dds",
    };

    // Colour, normal, surface and layer mask of the part itself.
    public required IReadOnlyList<string?> Own { get; init; }
    // The small repeating textures: diffuse, normal and material of the three layers, the same of their dirt, then of the emblem; last how much light the piece gives by itself.
    public required IReadOnlyList<string?> Tiles { get; init; }
    // In the order of the shader's constant buffer, whole numbers as their bits.
    public required float[] Constants { get; init; }

    // exists: materials also name textures the game does not have.
    public static ClothMaterial From(CharacterMaterial material, Func<string, bool> exists)
    {
        bool layered = material.Layered;
        string? Texture(string name) => (material.Textures.TryGetValue(name, out var path) || layered && LayeredTextures.TryGetValue(name, out path)) && exists(path) ? path : null;
        Vector4 Raw(string name) => material.Values.TryGetValue(name, out var value) ? value : Defaults.GetValueOrDefault(name);
        string?[] own = [.. (layered ? LayeredOwn : PaintedOwn).Select(Texture)];

        var constants = new List<float>();
        void Add(params ReadOnlySpan<float> values) => constants.AddRange(values);
        void Share(string name) { var v = Raw(name) / 255; Add(v.X, v.Y, v.Z, v.W); }
        static float Bits(int value) => BitConverter.Int32BitsToSingle(value);
        static float Turn(float value) => value * 2 * MathF.PI / 255 - MathF.PI;
        static float Signed(float value) => value / 127.5f - 1;

        Vector4 emblem = Raw("_dyeingTransformProperty4"), turns = Raw("_dyeingPropertyBlend"), shift = Raw("_dyeingBlendTextureTranslation");
        Vector4 range = Raw("_grimeBlendingOpacityParameter"), lastRange = Raw("_grimeBlendingOpacityParameter1");
        Vector4 roughness = Raw("_scratchRoughness"), metal = Raw("_scratchMetallic");
        Add(Bits(layered ? 1 : 0), Bits(own[0] is null ? 0 : 1), Bits((int)Raw("_colorBlendingFlag").X), Bits((int)Raw("_colorBlendingOptionBitFlag").X));
        Share("_dyeingGlobalOpacity");
        foreach (char layer in Layers) Share("_dyeingColorMask" + layer);
        foreach (char layer in Layers) Share("_dyeingDetailLayerColorMask" + layer);
        Add(emblem.X / 255, emblem.Y / 255, Signed(emblem.Z), Signed(emblem.W));
        Share("_dyeingDetailLayerColorBlend");
        Add(shift.X, shift.Y, Turn(turns.W), 0);
        foreach (string place in Places) Share(place);
        foreach (char layer in Layers)
        {
            var dirt = Raw("_grimeBlendingParameter" + layer);
            Add(dirt.X / 255, dirt.Y / 255, Turn(dirt.Z), dirt.W / 255);
        }
        foreach (char layer in Layers) Share("_tintColor" + layer);
        foreach (char layer in Layers) Share("_scratchTintColor" + layer);
        for (int i = 0; i < Layers.Length; i++)
            Add(Turn(turns[i]), Raw("_dyeingCustomGrimeOpacityMask" + Layers[i]).X, (int)Raw("_dyeingCustomPropertyMask" + Layers[i]).X >> EmblemGrey & 1, 0);
        ReadOnlySpan<float> ranges = [range.X, range.Y, range.Z, range.W, lastRange.X, lastRange.Y];
        for (int i = 0; i < Layers.Length; i++) Add(ranges[2 * i] / 255, ranges[2 * i + 1] / 255, Signed(roughness[i]), Signed(metal[i]));
        var light = Raw("_emissiveColor") / 255;
        Add(light.X, light.Y, light.Z, Texture(Shine) is null ? 0 : Raw("_emissiveIntensity").X);

        return new()
        {
            Own = own, Constants = [.. constants],
            Tiles = [.. Repeating.SelectMany(name => Layers.Select(layer => Texture(name + layer))), .. Emblem.Select(Texture), Texture(Shine)],
        };
    }
}
