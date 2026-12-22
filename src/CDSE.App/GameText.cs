using System.Text.RegularExpressions;

namespace CDSE.App;

internal static class GameText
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
    internal static string Display(string text) => Regex.Replace(text, @"\{StaticInfo:(Knowledge|Item):([^#{}]+)#([^{}]*)\}",
        m => names.Value.GetValueOrDefault(m.Groups[1].Value.ToLowerInvariant() + ":" + m.Groups[2].Value, m.Groups[3].Value), RegexOptions.IgnoreCase);
}
