using System.Globalization;

namespace CDSE.Core.Characters;

// A skeleton that clothes are made for.
public sealed record CharacterBuild(string Code, string Skeleton)
{
    public static CharacterBuild Man { get; } = new("phm", "character/model/1_pc/1_phm/phm_01.pab");
    public static CharacterBuild Woman { get; } = new("phw", "character/model/1_pc/2_phw/phw_01.pab");
}

// A playable character as the game describes them: their body and what they wear when nothing is equipped.
public sealed class CharacterFigure
{
    private const string Looks = "character/appearance/1_pc/", Rules = "character/descriptors/characterdescription/";
    private static readonly Dictionary<uint, (CharacterBuild Build, string Look, string Rule)> Known = new()
    {
        [1] = (CharacterBuild.Man, "1_phm/cd_phm_macduff/cd_phm_macduff_00000", "phm_description_player_kliff"),
        [4] = (CharacterBuild.Woman, "2_phw/cd_phw_damian/cd_phw_damian_00000", "phw_description_player_001"),
        [6] = (CharacterBuild.Man, "1_phm/cd_phm_oongka/cd_phm_oongka_00000", "phm_description_player_001"),
    };

    public static IEnumerable<uint> Characters => Known.Keys;
    public CharacterBuild Build { get; }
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
        (Build, string look, string rule) = Known[character];
        var parts = (GameXml.Parse(files.Extract(Looks + look + ".app_xml")).Element("Appearance")?.Elements() ?? [])
            .SelectMany(section => section.Descendants("Prefab").Select(p => (Section: section.Name.LocalName, Name: (string?)p.Attribute("Name") ?? "", Element: p))).Where(p => p.Name.Length > 0).ToList();
        var nude = parts.Find(p => p.Section == "Nude");
        if (nude.Element is null) throw new InvalidDataException("The character has no body.");
        Scale = float.Parse((string?)nude.Element.Attribute("CharacterScale") ?? "1", CultureInfo.InvariantCulture);

        var body = new OrderedDictionary<string, Piece>(StringComparer.Ordinal);
        var outfit = new OrderedDictionary<string, Piece>(StringComparer.Ordinal);
        foreach (var (_, name, element) in parts)
            foreach (var piece in prefabs.Of(name).Where(p => ItemModels.Shows(p) && !p.Name.StartsWith("Bag", StringComparison.Ordinal)))
                (string.IsNullOrEmpty((string?)element.Attribute("Preview")) ? body : outfit)[piece.Name] = piece;
        (Body, Outfit) = (body, outfit);
        Carried = CharacterSockets.ParseCarried(files.Extract(Rules + rule + ".xml"));

        string shape = ShapeFile(prefabs.Description(nude.Name) ?? "");
        var sizes = new Dictionary<(string, int), float>();
        foreach (var (prefab, only, size) in rules.HeadSizes)
            if (only.Length == 0 || shape.EndsWith(only, StringComparison.Ordinal))
                foreach (var piece in prefabs.Of(prefab)) sizes[(piece.Model, piece.Variant)] = size;
        HeadSizes = sizes;
    }

    private static string ShapeFile(string description)
    {
        const string start = "<SkeletonVariationName FileName=\"";
        int at = description.IndexOf(start, StringComparison.Ordinal);
        return at < 0 ? "" : description[(at + start.Length)..].Split('"', 2)[0].ToLowerInvariant();
    }
}
