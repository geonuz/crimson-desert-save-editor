using System.IO;
using CDSE.Core.Catalogs;

namespace CDSE.App;

public static class CatalogFiles
{
    private static bool enabled;
    public static bool Synced => enabled;
    public static string Resources => Path.Combine(AppContext.BaseDirectory, "resources");
    public static string Cache => Path.Combine(AppContext.BaseDirectory, "game_data");
    public static string Find(string relative)
    {
        string path = Path.Combine(Cache, relative);
        return enabled && File.Exists(path) ? path : Path.Combine(Resources, relative);
    }
    public static void Reload()
    {
        enabled = false;
        try
        {
            if (File.Exists(Path.Combine(Cache, "manifest.json")))
            {
                ItemRules.LoadCache(Cache);
                enabled = true;
            }
        }
        finally
        {
            if (!enabled) ItemRules.Reset();
            Tr.ReloadNames(); ItemCatalog.Reset(); ItemImages.Clear(); GameText.Reset(); KnowledgeText.Reset(); CharacterText.Reset();
        }
    }
    public static void ClearCache()
    {
        if (Directory.Exists(Cache)) Directory.Delete(Cache, recursive: true);
        Reload();
    }
    // At startup a broken cache must not stop the editor: the shipped data stays in use and the reason comes back.
    public static string? TryReload()
    {
        try { Reload(); return null; }
        catch (Exception error) when (error is not OutOfMemoryException) { return ErrorCodes.Describe(error); }
    }
}
