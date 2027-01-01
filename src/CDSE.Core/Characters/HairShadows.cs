using System.Text.RegularExpressions;

namespace CDSE.Core.Characters;

// The shadow a hair throws on the face and on the back of the head, as textures.
public sealed partial class HairShadows
{
    private readonly Dictionary<(string Model, int Variant), (string? Face, string? Head)> shadows = [];

    [GeneratedRegex("""<PartPrefab PrefabName="([^"]+)">(.*?)</PartPrefab>""", RegexOptions.Singleline)] private static partial Regex Prefab();
    [GeneratedRegex("<MaterialParameter [^>]*>")] private static partial Regex Parameter();

    public HairShadows(CharacterFiles files, PrefabPieces prefabs)
    {
        foreach (Match m in Prefab().Matches(GameXml.Text(files.Extract("character/descriptors/conditionalmaterialparameter/hairao.xml"))))
        {
            var textures = Parameter().Matches(m.Groups[2].Value).Select(p => GameXml.Attributes(p.Value)).ToDictionary(p => p["ParameterName"], p => p["Value"].Replace('\\', '/').ToLowerInvariant());
            string? Texture(string name) => textures.TryGetValue(name, out var path) && files.Contains(path) ? path : null;
            foreach (var piece in prefabs.Of(m.Groups[1].Value.ToLowerInvariant()).Where(p => p.Name.Contains("Hair", StringComparison.Ordinal)))
                shadows[(piece.Model, piece.Variant)] = (Texture("_faceAOTexture"), Texture("_headAOTexture"));
        }
    }

    public (string? Face, string? Head)? Of(Piece piece) => shadows.TryGetValue((piece.Model, piece.Variant), out var found) ? found : null;
}
