using CDSE.Core.Archives;
using CDSE.Core.Binary;

namespace CDSE.Core.Characters;

// The models, textures and materials of characters. Unlike the tables of GameFiles, a DLC's version of a file has the same path.
public sealed class CharacterFiles
{
    private const string Group = "0009";
    private const int Parted = 1;
    private readonly GameArchive[] archives;

    public CharacterFiles(string game)
    {
        string?[] layers = [.. new GameFiles(game).Dlcs.Reverse(), null];
        archives = [.. layers.Select(dlc => GameFiles.GroupDirectory(game, dlc, Group))
            .Where((directory, i) => layers[i] is null || File.Exists(Path.Combine(directory, "0.pamt")))
            .AsParallel().AsOrdered().Select(directory => new GameArchive(directory, Keep))];
    }

    // Two thirds of the group are animation clips.
    private static bool Keep(string folder, string extension) => extension != ".paa";

    public IEnumerable<string> Paths => archives.SelectMany(a => a.Index.Entries.Keys).Distinct(StringComparer.Ordinal);
    public bool Contains(string path) => Find(path) is not null;
    public byte[] Extract(string path) => Owner(path).Extract(Normal(path));

    public GameTexture Texture(string path)
    {
        var (entry, data) = Stored(path);
        return GameTexture.Parse(entry.Compression == Parted ? data : Whole(entry, data));
    }

    // skeleton: checksums of the bone names of the skeletons the model may hang on
    public CharacterMesh Mesh(string path, IReadOnlySet<uint> skeleton, int level = 0)
    {
        var (entry, data) = Stored(path);
        byte[] model = entry.Compression == Parted ? CharacterMesh.Unpack(data, ByteReader.ToInt(entry.UncompressedSize)) : Whole(entry, data);
        return CharacterMesh.Parse(model, skeleton, Normal(path).Contains("/head/", StringComparison.Ordinal), level);
    }

    private (ArchiveEntry Entry, byte[] Data) Stored(string path) => Owner(path).ReadStored(Normal(path));
    private static byte[] Whole(ArchiveEntry entry, byte[] data) => Compression.Decode(data, entry.Compression, ByteReader.ToInt(entry.UncompressedSize));
    // Materials name their files in mixed case and with backslashes.
    private static string Normal(string path) => path.Replace('\\', '/').ToLowerInvariant();
    private GameArchive? Find(string path) => Array.Find(archives, a => a.Index.Entries.ContainsKey(Normal(path)));
    private GameArchive Owner(string path) => Find(path) ?? throw new FileNotFoundException("Archive entry not found.", path);
}
