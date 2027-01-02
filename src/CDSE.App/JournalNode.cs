using CommunityToolkit.Mvvm.ComponentModel;

namespace CDSE.App;

/// <summary>A group or an entry in the quest and challenge trees. Key is set for an entry; Keys are every entry it stands for.</summary>
public partial class JournalNode(string identity, string name, uint? key, uint[] keys, JournalNode[] children) : ObservableObject
{
    public string Identity { get; } = identity;
    public string Name { get; } = name;
    public uint? Key { get; } = key;
    public uint[] Keys { get; } = keys;
    public JournalNode[] Children { get; } = children;
    [ObservableProperty] private bool expanded;
    [ObservableProperty] private bool selected;
    [ObservableProperty] private string count = "";
    [ObservableProperty] private string status = "";
    [ObservableProperty] private bool done;

    public static IEnumerable<JournalNode> All(IEnumerable<JournalNode> source) => source.SelectMany(n => new[] { n }.Concat(All(n.Children)));

    /// <summary>Opens and selects in a rebuilt tree what was open and selected in the old one; returns the selected node.</summary>
    public static JournalNode? Restore(JournalNode[] nodes, JournalNode[] old, JournalNode? selected)
    {
        var open = All(old).Where(n => n.Expanded).Select(n => n.Identity).ToHashSet();
        foreach (var node in All(nodes))
        {
            node.Expanded |= open.Contains(node.Identity);
            node.Selected = node.Identity == selected?.Identity;
        }
        return All(nodes).FirstOrDefault(n => n.Selected);
    }
}
