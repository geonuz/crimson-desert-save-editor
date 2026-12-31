using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using CDSE.Core.Archives;
using CDSE.Core.Saves;

namespace CDSE.Core.Characters;

// A skeleton that clothes are made for.
public sealed record CharacterBuild(string Code, string Skeleton)
{
    public static CharacterBuild Man { get; } = new("phm", "character/model/1_pc/1_phm/phm_01.pab");
    public static CharacterBuild Woman { get; } = new("phw", "character/model/1_pc/2_phw/phw_01.pab");
}

// A playable character as the game describes them: their body and what they wear when nothing is equipped.
public sealed partial class CharacterFigure
{
    private const string Looks = "character/appearance/1_pc/", Rules = "character/descriptors/characterdescription/";
    private sealed record Source(CharacterBuild Build, string Look, string Rule, string Clip, Barbershop.Files Shop);
    private static readonly Dictionary<uint, Source> Known = new()
    {
        [Playable.Kliff] = new(CharacterBuild.Man, "1_phm/cd_phm_macduff/cd_phm_macduff_00000", "phm_description_player_kliff", "character/motion/1_pc/1_phm/cd_phm_basic_00_00_nor_std_idle_00.paa",
            new("decorationparam_player", "cd_phm_macduff_customization", "meshparam_example_kliff")),
        [Playable.Damiane] = new(CharacterBuild.Woman, "2_phw/cd_phw_damian/cd_phw_damian_00000", "phw_description_player_001", "character/motion/1_pc/2_phw/cd_phw_basic_00_01_nor_base_std_idle_00.paa",
            new("decorationparam_player_phw", "cd_phw_damian_customization", "meshparam_example_damian")),
        [Playable.Oongka] = new(CharacterBuild.Man, "1_phm/cd_phm_oongka/cd_phm_oongka_00000", "phm_description_player_001", "character/motion/1_pc/1_phm/cd_phm_basic_00_00_nor_std_idle_01.paa",
            new("decorationparam_player", "cd_phm_oongka_customization", "meshparam_example_oongka")),
    };
    // The settings of the barbershop that choose a model, and the places it takes over.
    private static readonly (int Setting, string Places)[] Replaced = [(2, "Hair"), (3, "Beard"), (6, "Eyebrows")];
    private const int BodySetting = 0, HeadSetting = 1;

    private readonly CharacterFiles files;
    private readonly PrefabPieces prefabs;
    private readonly string clip, nude, head;
    private readonly float headScale;

    public static IEnumerable<uint> Characters => Known.Keys;
    internal static IReadOnlyCollection<string> Clips { get; } = [.. Known.Values.Select(k => k.Clip)];
    public CharacterBuild Build { get; }
    public Barbershop Shop { get; }
    public float Scale { get; }
    // Body, head and underclothes by place, then the outfit the character starts with.
    public IReadOnlyDictionary<string, Piece> Body { get; }
    public IReadOnlyDictionary<string, Piece> Outfit { get; }
    // By place of a weapon: where it is carried.
    public IReadOnlyDictionary<string, (string? Socket, string? Own, bool HandOnly)> Carried { get; }
    // The size of the head by the models worn.
    public IReadOnlyDictionary<(string Model, int Variant), float> HeadSizes { get; }

    public CharacterFigure(uint character, CharacterFiles files, PrefabPieces prefabs, WearRules rules)
    {
        (Build, string look, string rule, clip, var shop) = Known[character];
        (this.files, this.prefabs) = (files, prefabs);
        Shop = new(files, shop);
        var parts = (GameXml.Parse(files.Extract(Looks + look + ".app_xml")).Element("Appearance")?.Elements() ?? [])
            .SelectMany(section => section.Descendants("Prefab").Select(p => (Section: section.Name.LocalName, Name: (string?)p.Attribute("Name") ?? "", Element: p))).Where(p => p.Name.Length > 0).ToList();
        (string Prefab, float Scale) Part(string section, string scale) => parts.Find(p => p.Section == section) is { Element: { } element } part
            ? (part.Name, float.Parse((string?)element.Attribute(scale) ?? "1", CultureInfo.InvariantCulture)) : throw new InvalidDataException($"The character has no {section}.");
        (nude, Scale) = Part("Nude", "CharacterScale");
        (head, headScale) = Part("Head", "HeadScale");

        var body = new OrderedDictionary<string, Piece>(StringComparer.Ordinal);
        var outfit = new OrderedDictionary<string, Piece>(StringComparer.Ordinal);
        foreach (var (_, name, element) in parts)
            foreach (var piece in prefabs.Of(name).Where(p => ItemModels.Shows(p) && !p.Name.StartsWith("Bag", StringComparison.Ordinal)))
                (string.IsNullOrEmpty((string?)element.Attribute("Preview")) ? body : outfit)[piece.Name] = piece;
        (Body, Outfit) = (body, outfit);
        Carried = CharacterSockets.ParseCarried(files.Extract(Rules + rule + ".xml"));

        string shape = Named(prefabs.Description(nude), "SkeletonVariationName") ?? "";
        var sizes = new Dictionary<(string, int), float>();
        foreach (var (prefab, only, size) in rules.HeadSizes)
            if (only.Length == 0 || shape.EndsWith(only, StringComparison.Ordinal))
                foreach (var piece in prefabs.Of(prefab)) sizes[(piece.Model, piece.Variant)] = size;
        HeadSizes = sizes;
    }

    // The body with the hair, beard and brows that the barbershop gave them. face: from a save; null for how they start.
    public IReadOnlyDictionary<string, Piece> BodyWith(FaceSettings? face)
    {
        var result = new OrderedDictionary<string, Piece>(Body, StringComparer.Ordinal);
        foreach (var (setting, places) in Replaced)
        {
            if (!Shop.Chosen(setting, face, out string? prefab)) continue;
            foreach (string place in result.Keys.Where(p => p.StartsWith(places, StringComparison.Ordinal)).ToList()) result.Remove(place);
            foreach (var piece in prefab is null ? [] : prefabs.Of(prefab)) result[piece.Name] = piece;
        }
        return result;
    }

    // How they stand and look. Another body or head of the barbershop is the same model on bones of other lengths.
    public FigureMotion Motion(FaceSettings? face)
    {
        string body = Shop.Chosen(BodySetting, face, out string? otherBody) && otherBody is not null ? otherBody : nude;
        string front = Shop.Chosen(HeadSetting, face, out string? otherHead) && otherHead is not null ? otherHead : head;
        string about = prefabs.Description(body) ?? "", aboutHead = prefabs.Description(front) ?? throw new InvalidDataException("The head has no description.");
        var shape = new Dictionary<uint, Matrix4x4>();
        foreach (string? file in (string?[])[Named(about, "SkeletonVariationName"), Named(aboutHead, "SkeletonVariationName")])
            if (file is not null && files.Contains(FigureMotion.Shapes + file))
                foreach (var (bone, place) in FigureMotion.Shape(files.Extract(FigureMotion.Shapes + file))) shape[bone] = place;
        var sockets = FigureMotion.SocketsOf(files, Build.Skeleton["character/model/".Length..] + ".sockets.xml", Named(about, "SocketFileName"));
        return new(files, files.Skeleton(Build), CharacterClip.Parse(files.Extract(clip)), Calm(aboutHead), shape, sockets, headScale);
    }

    // The clip a face plays when nothing happens, blinks and all, with the strength it has on each bone.
    private CharacterClip Calm(string aboutHead)
    {
        string table = GameXml.Text(files.Extract("character/descriptors/emotiontable.xml"));
        string set = Named(aboutHead, "EmotionAnimationSet", "Name", keepCase: true) ?? throw new InvalidDataException("The head has no expressions.");
        string mask = Named(aboutHead, "FacialAnimationIntensityMask") ?? throw new InvalidDataException("The head has no expression strengths.");
        string expressions = Regex.Match(table, $"<{Regex.Escape(set)}>(.*?)</{Regex.Escape(set)}>", RegexOptions.Singleline).Value;
        string calm = Named(expressions, "normal", "Name") ?? throw new InvalidDataException("The head has no calm expression.");
        var strengths = new Dictionary<uint, float>();
        foreach (Match bone in Strength().Matches(GameXml.Text(files.Extract("character/descriptors/bonemask/" + mask))))
            strengths[GameChecksum.Calculate(Encoding.UTF8.GetBytes(bone.Groups[1].Value))] = float.Parse(bone.Groups[2].Value, CultureInfo.InvariantCulture);
        return CharacterClip.Parse(files.Extract("character/motion/" + calm)).Weakened(strengths);
    }

    [GeneratedRegex(@"<Bone Name=""(\w+)""\s+Value=""([\d.]+)""")] private static partial Regex Strength();

    private static string? Named(string? text, string element, string attribute = "FileName", bool keepCase = false)
        => Regex.Match(text ?? "", $"<{element} [^>]*>") is { Success: true } tag && GameXml.Attributes(tag.Value).TryGetValue(attribute, out var value) ? keepCase ? value : value.ToLowerInvariant() : null;
}
