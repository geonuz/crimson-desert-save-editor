using System.Globalization;
using System.Text.RegularExpressions;

namespace CDSE.Core.Characters;

// How clothes go together, from the game's descriptors.
public sealed partial class WearRules
{
    private const string Folder = "character/descriptors/";
    private const int Everything = int.MaxValue;
    private readonly Dictionary<string, (float Share, int Below)> bones = new(StringComparer.Ordinal);

    [GeneratedRegex("""<ShrinkTag Name="(\w+)">(.*?)</ShrinkTag>""", RegexOptions.Singleline)] private static partial Regex ShrinkTag();
    [GeneratedRegex(@"<Shrink>(\w+)</")] private static partial Regex Shrink();
    [GeneratedRegex("<ShrinkDepthBias>.*?</ShrinkDepthBias>", RegexOptions.Singleline)] private static partial Regex DepthBias();
    [GeneratedRegex(@"<(\w+) Value=""([\d.]+)""")] private static partial Regex Bias();
    [GeneratedRegex("<SkeletonWeight>.*?</SkeletonWeight>", RegexOptions.Singleline)] private static partial Regex SkeletonWeight();
    [GeneratedRegex("<Bone ([^>]*)/>")] private static partial Regex Bone();
    [GeneratedRegex("""<PostfixCondition Type="Hide" SourcePartPrefabPostfix="(\w+)"\s*>(.*?)</PostfixCondition>""", RegexOptions.Singleline)] private static partial Regex Hiding();
    [GeneratedRegex(@"<TargetPart PartName=""(\w+)""")] private static partial Regex Target();
    [GeneratedRegex("""<BoneDesc PrefabName="([^"]+)">(.*?)</>\s*</>""", RegexOptions.Singleline)] private static partial Regex BoneDescription();
    [GeneratedRegex("""boneName="Bip01 Head"[^/]*?Scale="([\d.]+)""")] private static partial Regex HeadScale();
    [GeneratedRegex("Path=\"([^\"]+)\"")] private static partial Regex ShapePath();

    // By tag: the tags it presses in.
    public IReadOnlyDictionary<string, IReadOnlySet<string>> Presses { get; }
    // By tag: how far it is drawn in front, in metres.
    public IReadOnlyDictionary<string, float> Leads { get; }
    // By the last word of a prefab's name: the places of other pieces it hides.
    public IReadOnlyDictionary<string, IReadOnlySet<string>> Hides { get; }
    // How large the head is while a prefab is worn. Shape: only on the build with this file; empty for all.
    public IReadOnlyList<(string Prefab, string Shape, float Size)> HeadSizes { get; }

    public WearRules(CharacterFiles files)
    {
        string Read(string name) => GameXml.Text(files.Extract(Folder + name + ".xml"));
        static string Section(Match match) => match.Success ? match.Value : throw new InvalidDataException("A rule for clothes is missing.");
        static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
        static IReadOnlySet<string> Words(Regex pattern, string text) => pattern.Matches(text).Select(m => m.Groups[1].Value).ToHashSet();

        string shrink = Read("partshrinkdesc"), hiding = Read("conditionalpartprefab/conditionalpartprefab_postfix"), offsets = Read("boneoffset/boneoffsetsample");
        var presses = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (Match m in ShrinkTag().Matches(shrink)) presses[m.Groups[1].Value] = Words(Shrink(), m.Groups[2].Value);
        var leads = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (Match m in Bias().Matches(Section(DepthBias().Match(shrink)))) leads[m.Groups[1].Value] = Number(m.Groups[2].Value);
        var hides = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (Match m in Hiding().Matches(hiding)) hides[m.Groups[1].Value.Trim('_').ToLowerInvariant()] = Words(Target(), m.Groups[2].Value);
        foreach (Match m in Bone().Matches(Section(SkeletonWeight().Match(shrink))))
        {
            var bone = GameXml.Attributes(m.Groups[1].Value);
            // The thighs have a scale that depends on something else (Y0, Y1); it is left at 1.
            if (!bone.TryGetValue("Scale", out var share)) continue;
            string below = bone.GetValueOrDefault("ChildDepth", "0");
            bones[bone["Name"]] = (Number(share), below == "All" ? Everything : int.Parse(below, CultureInfo.InvariantCulture));
        }
        (Presses, Leads, Hides) = (presses, leads, hides);
        HeadSizes = [.. BoneDescription().Matches(offsets).Select(m => (Prefab: m.Groups[1].Value.ToLowerInvariant(), Head: HeadScale().Match(m.Groups[2].Value), Shape: ShapePath().Match(m.Groups[2].Value)))
            .Where(d => d.Head.Success).Select(d => (d.Prefab, d.Shape.Groups[1].Value.ToLowerInvariant(), Number(d.Head.Groups[1].Value)))];
    }

    // For every bone: which share of its lead the clothing on it gets.
    public float[] LeadShares(CharacterSkeleton skeleton)
    {
        var shares = new float[skeleton.Names.Count];
        for (int i = 0; i < shares.Length; i++)
        {
            shares[i] = 1;
            for (int bone = i, steps = 0; bone >= 0; bone = skeleton.Parents[bone], steps++)
                if (bones.TryGetValue(skeleton.Names[bone], out var rule) && rule.Below >= steps) { shares[i] = rule.Share; break; }
        }
        return shares;
    }
}
