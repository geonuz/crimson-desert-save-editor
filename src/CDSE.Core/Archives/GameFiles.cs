namespace CDSE.Core.Archives;

// DLC overlays sit in dlc/<name>/<group>, their files with a ".<name>" infix: iteminfo.dlc_01.staticinfobody.
public sealed class GameFiles(string game, CancellationToken cancel = default)
{
    private readonly Dictionary<string, GameArchive?> archives = new(StringComparer.Ordinal);
    public string Game { get; } = Path.GetFullPath(game);
    public string[] Dlcs { get; } = Directory.Exists(Path.Combine(game, "dlc"))
        ? Directory.GetDirectories(Path.Combine(game, "dlc")).Select(d => Path.GetFileName(d)).Order(StringComparer.Ordinal).ToArray()
        : [];

    public static string GroupDirectory(string game, string? dlc, string group) => dlc is null ? Path.Combine(game, group) : Path.Combine(game, "dlc", dlc, group);
    public GameArchive Archive(string group) => Layer(null, group) ?? throw new FileNotFoundException("Missing game archive group.", group);
    public GameArchive? Layer(string? dlc, string group)
    {
        string directory = GroupDirectory(Game, dlc, group);
        if (!archives.TryGetValue(directory, out var archive))
            archives[directory] = archive = dlc is null || File.Exists(Path.Combine(directory, "0.pamt")) ? new GameArchive(directory) : null;
        return archive;
    }
    public IEnumerable<GameArchive> Layers(string group)
        => Dlcs.Select(d => Layer(d, group)).Prepend(Archive(group)).OfType<GameArchive>();

    public byte[] Read(string group, string path)
    {
        cancel.ThrowIfCancellationRequested();
        return Archive(group).Extract(path);
    }
    public IEnumerable<(string Tag, byte[] Data)> ReadLayers(string group, string path)
    {
        yield return ("", Read(group, path));
        int dot = path.IndexOf('.', path.LastIndexOf('/') + 1);
        foreach (var (tag, files) in Overlays(group, tag => [path.Insert(dot < 0 ? path.Length : dot, tag)])) yield return (tag, files[0]);
    }
    public IEnumerable<(string Tag, byte[] Data)> Misc(string name)
    {
        string root = $"gamedata/binarystaticinfo__/bin/misc/{name}";
        yield return ("", Read("0008", root + ".base.staticinfomisc"));
        foreach (var (tag, files) in Overlays("0008", tag => [$"{root}{tag}.staticinfomisc"])) yield return (tag, files[0]);
    }
    public IEnumerable<(string Tag, byte[] Header, byte[] Body)> Tables(string name)
    {
        string root = $"gamedata/binarystaticinfo__/bin/{name}";
        yield return ("", Read("0008", root + ".staticinfoheader"), Read("0008", root + ".staticinfobody"));
        foreach (var (tag, files) in Overlays("0008", tag => [$"{root}{tag}.staticinfoheader", $"{root}{tag}.staticinfobody"])) yield return (tag, files[0], files[1]);
    }
    // Each DLC that holds every named file. The tag is the infix, dot included.
    private IEnumerable<(string Tag, byte[][] Files)> Overlays(string group, Func<string, string[]> paths)
    {
        foreach (string dlc in Dlcs)
        {
            string tag = "." + dlc;
            string[] names = paths(tag);
            if (Layer(dlc, group) is not { } archive || !names.All(archive.Index.Entries.ContainsKey)) continue;
            cancel.ThrowIfCancellationRequested();
            yield return (tag, Array.ConvertAll(names, archive.Extract));
        }
    }
}
