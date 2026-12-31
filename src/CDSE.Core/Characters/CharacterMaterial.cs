using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace CDSE.Core.Characters;

public enum MaterialKind { Cloth, Hair, Skin, Eye, EyeCover }

// What the game's shader is given for a part of a model. Colours and other four-byte values are 0 to 255; a single number is in X.
public sealed record CharacterMaterial(string Shader, IReadOnlyDictionary<string, string> Textures, IReadOnlyDictionary<string, Vector4> Values)
{
    public static CharacterMaterial Plain { get; } = new("SkinnedMeshStandard", new Dictionary<string, string>(), new Dictionary<string, Vector4>());

    public MaterialKind Kind => Shader.ToLowerInvariant() switch
    {
        var s when s.EndsWith("eye", StringComparison.Ordinal) => MaterialKind.Eye,
        var s when s.EndsWith("eyecover", StringComparison.Ordinal) => MaterialKind.EyeCover,
        var s when s.Contains("hair", StringComparison.Ordinal) => MaterialKind.Hair,
        var s when s.Replace("skinned", "", StringComparison.Ordinal).Contains("skin", StringComparison.Ordinal) => MaterialKind.Skin,
        _ => MaterialKind.Cloth,
    };
    public float Number(string name) => Values.GetValueOrDefault(name).X;
    // 0 to 1.
    public Vector4 Colour(string name) => Values.GetValueOrDefault(name) / byte.MaxValue;
    // The newer material mixes its layers from textures only; the older one lays them over a painted picture.
    public bool Layered => Shader.EndsWith("_Ver2", StringComparison.Ordinal);

    // The materials of a model (.pac_xml) by part. variant: which of its colourings; one that is missing gives the first.
    public static Dictionary<string, CharacterMaterial> Parse(byte[] data, int variant)
    {
        var result = new Dictionary<string, CharacterMaterial>(StringComparer.Ordinal);
        var variants = GameXml.Parse(data).Elements("ModelPropertyList").Elements("ModelProperty").ToList();
        string index = variant.ToString(CultureInfo.InvariantCulture);
        var chosen = variants.Find(v => (string?)v.Attribute("Index") == index) ?? variants.FirstOrDefault();
        foreach (var part in chosen?.Descendants("SkinnedMeshMaterialWrapper") ?? [])
            if (part.Descendants("Material").FirstOrDefault(m => (string?)m.Attribute("Name") == "_resourceMaterial") is { } material)
                result[((string?)part.Attribute("_subMeshName") ?? "").ToLowerInvariant()] = Read(material);
        return result;
    }

    private static CharacterMaterial Read(XElement material)
    {
        var textures = new Dictionary<string, string>(StringComparer.Ordinal);
        var values = new Dictionary<string, Vector4>(StringComparer.Ordinal);
        foreach (var parameter in material.Elements("Vector").Where(v => (string?)v.Attribute("Name") != "_permutations").Elements())
        {
            if ((string?)parameter.Attribute("_name") is not { } name) continue;
            string value = (string?)parameter.Attribute("_value") ?? "";
            switch (parameter.Name.LocalName)
            {
                case "MaterialParameterTexture":
                    string path = ((string?)parameter.Element("ResourceReferencePath_ITexture")?.Attribute("_path") ?? "").ToLowerInvariant();
                    if (path.Length > 0 && !path.Contains("nonetexture", StringComparison.Ordinal)) textures[name] = path;
                    break;
                case "MaterialParameterColor":
                    if (value.Length > 0) values[name] = Hex(value);
                    break;
                case "MaterialParameterByte4":
                    values[name] = Bytes(Whole(value));
                    break;
                case "MaterialParameterHalf2":
                    uint halves = Whole(value);
                    values[name] = new((float)BitConverter.UInt16BitsToHalf((ushort)halves), (float)BitConverter.UInt16BitsToHalf((ushort)(halves >> 16)), 0, 0);
                    break;
                default:
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)) values[name] = new(number, 0, 0, 0);
                    break;
            }
        }
        return new((string?)material.Attribute("_materialName") ?? "", textures, values);
    }

    private static uint Whole(string value) => value.Length == 0 ? 0
        : long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number) ? unchecked((uint)number)
        : throw new InvalidDataException("Invalid material value.");
    private static Vector4 Bytes(uint value) => new((byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24));
    // #RRGGBBAA
    private static Vector4 Hex(string value) => value.Length == 9 && uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint colour)
        ? Bytes(BinaryPrimitives.ReverseEndianness(colour)) : throw new InvalidDataException("Invalid material colour.");
}
