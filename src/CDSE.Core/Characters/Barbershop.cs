using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using CDSE.Core.Saves;

namespace CDSE.Core.Characters;

// A picture to paint on skin, with its bumps if it has any.
public sealed record FacePicture(string Colour, string? Normal);

// Values for the shaders of one place of a figure. A number of a field is "parameter.field"; colours are 0 to 255.
// A picture that is null was chosen to be none.
public sealed class FaceValues
{
    public Dictionary<string, float> Numbers { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, Vector4> Colours { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, FacePicture?> Pictures { get; } = new(StringComparer.Ordinal);

    public float Number(string name, float otherwise = 0) => Numbers.GetValueOrDefault(name, otherwise);
    // 0 to 1.
    public Vector4 Colour(string name) => Colours.GetValueOrDefault(name) / byte.MaxValue;
}

// What the game's barbershop can change of a character.
public sealed partial class Barbershop
{
    public sealed record Files(string Settings, string Defaults, string Models);
    private enum Kind { Number, InverseByte, Signed, Rotation, Translation, Color, Atlas }
    private sealed record Setting(int Index, string[] Places, string Parameter, string Field, Kind Kind, int Palette, int NeckPalette);

    private const string Folder = "character/descriptors/customizationmeta/";
    private const int ValuesAt = 0x22, ValueCount = 250;
    private readonly List<Setting> settings = [];
    private readonly byte[] defaults;
    private readonly Dictionary<int, string?[]> models = [];
    private readonly Dictionary<int, Vector4[]> colours;
    private readonly Dictionary<int, FacePicture?[]> pictures;

    [GeneratedRegex("<ParamDesc [^>]*>")] private static partial Regex Parameter();
    [GeneratedRegex("<ParamDesc .*?</ParamDesc>", RegexOptions.Singleline)] private static partial Regex ParameterBlock();
    [GeneratedRegex(@"<MeshSet .*?(?:</MeshSet>|/>(?!\s*<MeshList))", RegexOptions.Singleline)] private static partial Regex ModelSet();
    [GeneratedRegex("MeshFileName=\"([^\"]*)\"")] private static partial Regex ModelName();
    [GeneratedRegex("<Data [^>]*>")] private static partial Regex Edited();
    [GeneratedRegex("""<PaletteInfo PaletteIndex="(\d+)">(.*?)</PaletteInfo>""", RegexOptions.Singleline)] private static partial Regex Palette();
    [GeneratedRegex("<Color [^>]*>")] private static partial Regex Colour();
    [GeneratedRegex("""<TexturePalette Index="(\d+)" NormalTexture="(\w+)">(.*?)</TexturePalette>""", RegexOptions.Singleline)] private static partial Regex PicturePalette();
    [GeneratedRegex("<Texture [^>]*>")] private static partial Regex Picture();

    public Barbershop(CharacterFiles files, Files shop)
    {
        string Text(string path) => GameXml.Text(files.Extract(path));
        var parameters = Parameter().Matches(Text($"{Folder}{shop.Settings}.xml")).Select(m => GameXml.Attributes(m.Value)).ToList();
        foreach (var p in parameters)
        {
            string[] places = [.. p.GetValueOrDefault("PartName", "").Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Where(n => n != "None" && !n.Contains('@'))];
            string names = p.GetValueOrDefault("Parameter", "None"), type = p.GetValueOrDefault("Type", "");
            if (names == "None" || places.Length == 0) continue;
            var kind = type.Length == 0 ? Kind.Number : Enum.TryParse<Kind>(type, out var known) ? known : throw new InvalidDataException($"Unknown barbershop setting {type}.");
            foreach (string name in names.Split(','))
            {
                string[] parts = name.Split('.', 2);
                settings.Add(new(Number(p["Index"]), places, parts[0], parts.Length > 1 ? parts[1] : "", kind, Number(p.GetValueOrDefault("PaletteIndex", "0")), Number(p.GetValueOrDefault("HeadTexturePaletteIndex", "0"))));
            }
        }
        defaults = Defaults(files, shop, parameters);
        foreach (Match block in ParameterBlock().Matches(Text($"{Folder}{shop.Models}.xml")))
        {
            string?[] sets = [.. ModelSet().Matches(block.Value).Select(s => ModelName().Match(s.Value) is { Success: true, Groups: var g } && g[1].Length > 0 ? g[1].Value.ToLowerInvariant() : null)];
            if (sets.Length > 0) models[Number(GameXml.Attributes(Parameter().Match(block.Value).Value)["Index"])] = sets;
        }
        colours = Palette().Matches(Text(Folder + "customizationcolorpalette.xml")).ToDictionary(m => Number(m.Groups[1].Value), m => Colour().Matches(m.Groups[2].Value).Select(c =>
        {
            var channels = GameXml.Attributes(c.Value);
            return new Vector4(Number(channels["r"]), Number(channels["g"]), Number(channels["b"]), Number(channels["a"]));
        }).ToArray());
        pictures = PicturePalette().Matches(Text(Folder + "customizationtexturepalette.xml")).ToDictionary(m => Number(m.Groups[1].Value), m => Picture().Matches(m.Groups[3].Value).Select(t =>
        {
            string file = GameXml.Attributes(t.Value).GetValueOrDefault("File", "").ToLowerInvariant(), normal = file.Replace(".dds", "_n.dds", StringComparison.Ordinal);
            return files.Contains(file) ? new FacePicture(file, m.Groups[2].Value == "true" && files.Contains(normal) ? normal : null) : null;
        }).ToArray());
    }

    // What a character looks like before any visit.
    private static byte[] Defaults(CharacterFiles files, Files shop, List<Dictionary<string, string>> parameters)
    {
        byte[] data = files.Extract($"character/binary/customization/cd_pc/{shop.Defaults}.paccd");
        if (data.Length < ValuesAt + ValueCount) throw new InvalidDataException("Truncated barbershop defaults.");
        byte[] result = data[ValuesAt..(ValuesAt + ValueCount)];
        // As edited: the binary may still count the skin colours of an older palette.
        var edited = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var own in Edited().Matches(GameXml.Text(files.Extract($"character/descriptors/customization/cd_pc/{shop.Defaults}.paccd_xml"))).Select(m => GameXml.Attributes(m.Value)))
            if (int.TryParse(own.GetValueOrDefault("Value"), NumberStyles.None, CultureInfo.InvariantCulture, out int value)) edited[own["UIKey"]] = value;
        foreach (var p in parameters)
            // Settings newer than the file are at their own default.
            if (p.GetValueOrDefault("SupportVersion", "").Length > 0) result[Number(p["Index"])] = checked((byte)Number(p["Default"]));
            else if (p.TryGetValue("UIKey", out var key) && edited.TryGetValue(key, out int value)) result[Number(p["Index"])] = checked((byte)value);
        return result;
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    // The model a face has for a setting; false when it keeps the character's own. A choice can also be none.
    public bool Chosen(int setting, FaceSettings? face, out string? prefab)
    {
        prefab = null;
        if (face is null || setting >= face.Models.Length || !models.TryGetValue(setting, out var sets) || face.Models[setting] >= sets.Length) return false;
        prefab = sets[face.Models[setting]];
        return true;
    }

    // By place of a figure.
    public Dictionary<string, FaceValues> Values(FaceSettings? face)
    {
        var result = new Dictionary<string, FaceValues>(StringComparer.Ordinal);
        foreach (var setting in settings)
        {
            int value = face is not null && setting.Index < face.Values.Length && face.Values[setting.Index] != FaceSettings.Untouched ? face.Values[setting.Index] : defaults[setting.Index];
            FacePicture? Look(int palette) => pictures.TryGetValue(palette, out var looks) && value < looks.Length ? looks[value] : null;
            Vector4? colour = setting.Kind == Kind.Color && colours.TryGetValue(setting.Palette, out var palette) && value < palette.Length ? palette[value] : null;
            if (setting.Kind == Kind.Color && colour is null) continue;
            foreach (string place in setting.Places)
            {
                if (!result.TryGetValue(place, out var values)) result[place] = values = new();
                string name = setting.Field.Length > 0 ? $"{setting.Parameter}.{setting.Field}" : setting.Parameter;
                if (colour is { } c) values.Colours[name] = c;
                else if (setting.Kind == Kind.Atlas)
                {
                    values.Pictures[name] = Look(setting.Palette);
                    if (setting.NeckPalette != 0) values.Pictures[setting.Parameter + "Neck"] = Look(setting.NeckPalette);
                }
                else values.Numbers[name] = setting.Kind switch
                {
                    Kind.InverseByte => 1 - value / 100f,
                    Kind.Signed => value / 50f - 1,
                    Kind.Rotation => (value / 50f - 1) * MathF.PI,
                    Kind.Translation => value / 100f - 0.5f,
                    _ => value / 100f,
                };
            }
        }
        return result;
    }
}
