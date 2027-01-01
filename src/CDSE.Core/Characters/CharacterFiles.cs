using System.Collections.Concurrent;
using CDSE.Core.Archives;
using CDSE.Core.Binary;

namespace CDSE.Core.Characters;

// The models, textures and materials of characters. Unlike the tables of GameFiles, a DLC's version of a file has the same path.
public sealed class CharacterFiles
{
    private const string Group = "0009", Clip = ".paa", CalmFaces = "/99_facial/99_emotion";
    private const int Parted = 1;
    private readonly GameArchive[] archives;
    private readonly ConcurrentDictionary<string, CharacterSkeleton> skeletons = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> holes = new(StringComparer.Ordinal);

    public string Game { get; }

    public CharacterFiles(string game)
    {
        Game = game;
        string?[] layers = [.. new GameFiles(game).Dlcs.Reverse(), null];
        archives = [.. layers.Select(dlc => GameFiles.GroupDirectory(game, dlc, Group))
            .Where((directory, i) => layers[i] is null || File.Exists(Path.Combine(directory, "0.pamt")))
            .AsParallel().AsOrdered().Select(directory => new GameArchive(directory, Keep, KeepPath))];
    }

    // Most of the group is animation clips and physics. Of the clips only how a figure stands and the calm faces are needed.
    private static bool Keep(string folder, string extension) => extension switch
    {
        ".pac" or ".pac_xml" or ".dds" or ".pab" or ".pabc" or ".prefab" or ".prefabdata_xml" or ".app_xml" or ".xml" => true,
        ".paccd" or ".paccd_xml" => folder.EndsWith("/cd_pc", StringComparison.Ordinal),
        Clip => folder.StartsWith("character/motion/1_pc/", StringComparison.Ordinal) && folder.EndsWith(CalmFaces, StringComparison.Ordinal) || CharacterFigure.Clips.Any(c => c.LastIndexOf('/') == folder.Length && c.StartsWith(folder, StringComparison.Ordinal)),
        _ => false,
    };
    private static bool KeepPath(string path) => !path.EndsWith(Clip, StringComparison.Ordinal) || path.Contains(CalmFaces, StringComparison.Ordinal) || CharacterFigure.Clips.Contains(path);

    public IEnumerable<string> Paths => archives.SelectMany(a => a.Index.Entries.Keys).Distinct(StringComparer.Ordinal);
    public bool Contains(string path) => Find(path) is not null;
    public byte[] Extract(string path) => Owner(path).Extract(Normal(path));

    // largest: no mip with a longer side than that.
    public GameTexture Texture(string path, int largest = int.MaxValue)
    {
        var (entry, data) = Stored(path);
        return GameTexture.Parse(entry.Compression == Parted ? data : Whole(entry, data), largest);
    }

    public bool HasHoles(string texture) => holes.GetOrAdd(texture, path => Texture(path, GameTexture.EnoughForHoles).HasHoles());

    public CharacterSkeleton Skeleton(CharacterBuild build) => skeletons.GetOrAdd(build.Skeleton, path => CharacterSkeleton.Parse(Extract(path)));

    // skeleton: checksums of the bone names of the skeletons the model may hang on
    public CharacterMesh Mesh(string path, IReadOnlySet<uint> skeleton)
    {
        var (entry, data) = Stored(path);
        byte[] model = entry.Compression == Parted ? CharacterMesh.Unpack(data, ByteReader.ToInt(entry.UncompressedSize)) : Whole(entry, data);
        return CharacterMesh.Parse(model, skeleton, Normal(path).Contains("/head/", StringComparison.Ordinal));
    }

    private (ArchiveEntry Entry, byte[] Data) Stored(string path) => Owner(path).ReadStored(Normal(path));
    private static byte[] Whole(ArchiveEntry entry, byte[] data) => Compression.Decode(data, entry.Compression, ByteReader.ToInt(entry.UncompressedSize));
    // Materials name their files in mixed case and with backslashes.
    private static string Normal(string path) => path.Replace('\\', '/').ToLowerInvariant();
    private GameArchive? Find(string path) => Array.Find(archives, a => a.Index.Entries.ContainsKey(Normal(path)));
    private GameArchive Owner(string path) => Find(path) ?? throw new FileNotFoundException("Archive entry not found.", path);
}
