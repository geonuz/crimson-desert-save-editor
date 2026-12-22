using System.IO;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CDSE.App;

internal sealed record KnowledgeText(string Name, string InternalName, string Description)
{
    internal sealed record Entry(uint Key, string Name, string InternalName);
    private static Lazy<Entry[]> entries = new(LoadEntries);
    private static Lazy<Dictionary<uint, KnowledgeText>> texts = new(LoadTexts);
    internal static Entry[] Entries => entries.Value;
    internal static void Reset() { entries = new(LoadEntries); texts = new(LoadTexts); }
    internal static KnowledgeText Get(uint key) => texts.Value[key];
    internal static KnowledgeText? Find(uint key) => texts.Value.GetValueOrDefault(key);
    private static Entry[] LoadEntries()
    {
        using var names = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(CatalogFiles.Resources, "data", "knowledge_keys_all.json")));
        return names.RootElement.EnumerateArray().Select(e =>
        {
            uint key = e.GetProperty("key").GetUInt32();
            return new Entry(key, Tr.Name("knowledge", key.ToString(), e.GetProperty("display_name").GetString()!), e.GetProperty("name").GetString()!);
        }).ToArray();
    }
    private static Dictionary<uint, KnowledgeText> LoadTexts()
    {
        using var details = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(CatalogFiles.Resources, "data", "knowledge_details.json")));
        string field = Tr.Language == "ko" ? "descriptionKo" : "description";
        var descriptions = details.RootElement.GetProperty("items").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.TryGetProperty(field, out var text) ? text.GetString() ?? "" : "");
        return Entries.ToDictionary(e => e.Key, e =>
        {
            string key = e.Key.ToString();
            string description = Tr.Name("knowledge_descriptions", key, descriptions.GetValueOrDefault(key, ""));
            description = Regex.Replace(description, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            return new KnowledgeText(e.Name, e.InternalName, GameText.Display(WebUtility.HtmlDecode(Regex.Replace(description, "<[^>]*>", ""))));
        });
    }
}

