using System.Net;
using System.Text.RegularExpressions;

namespace CDSE.App;

internal static partial class GameText
{
    internal static void Reset() => names = CreateNames();
    private static Lazy<Dictionary<string, string>> names = CreateNames();
    private static Lazy<Dictionary<string, string>> CreateNames() => new(() =>
    {
        var result = new Dictionary<string, string>();
        foreach (var entry in KnowledgeText.Entries) result["knowledge:" + entry.InternalName] = entry.Name;
        foreach (var item in ItemCatalog.Shared.Choices.Where(c => c.InternalName.Length > 0))
            result["item:" + item.InternalName] = item.Name;
        return result;
    });
    internal static string Display(string text) => NameReference().Replace(text,
        m => names.Value.GetValueOrDefault(m.Groups[1].Value.ToLowerInvariant() + ":" + m.Groups[2].Value, m.Groups[3].Value));
    internal static string WithoutTags(string html) => WebUtility.HtmlDecode(Tag().Replace(LineBreak().Replace(html, "\n"), ""));

    [GeneratedRegex(@"\{StaticInfo:(Knowledge|Item):([^#{}]+)#([^{}]*)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NameReference();
    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineBreak();
    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();
}
