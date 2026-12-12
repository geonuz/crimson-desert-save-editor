using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;

namespace CDSE.App;

public static class ItemImages
{
    // Up to Capacity icons, the oldest let go first, so scrolling a long table decodes only the rows coming into view.
    private const int Capacity = 512;
    private static readonly Dictionary<(string, uint, bool), BitmapSource?> cache = new();
    private static readonly Queue<(string, uint, bool)> order = new();
    // Paths found missing, kept apart so they do not use up the image cache. A sync clears both.
    private static readonly HashSet<string> missing = [];
    internal static void Clear() { cache.Clear(); order.Clear(); missing.Clear(); }
    // Items without a game image show nothing; the Theme style collapses an Image whose Source is null.
    public static BitmapSource? Get(uint key, uint size) => GetCached("items", $"{key}.webp", size);

    internal static BitmapSource? GetCached(string group, string name, uint size, bool trim = false) =>
        CatalogFiles.Synced ? GetFile(Path.Combine(CatalogFiles.Cache, "images", group, name), size, trim) : null;

    public static BitmapSource? GetFile(string path, uint size, bool trim = false)
    {
        // Rows re-request icons on every scroll; answer cached paths without touching the disk.
        if (cache.TryGetValue((path, size, trim), out var cached)) return cached;
        if (missing.Contains(path)) return null;
        if (!File.Exists(path)) { missing.Add(path); return null; }
        BitmapSource? bitmap = null;
        try
        {
            // WPF cannot read WebP everywhere, so Magick.NET decodes it and hands over the pixels as they are.
            using var image = new MagickImage(path, new MagickReadSettings { BackgroundColor = MagickColors.Transparent });
            if (trim) { image.Trim(); image.ResetPage(); }
            image.Thumbnail(size, size);
            image.Depth = 8;
            int width = (int)image.Width, height = (int)image.Height;
            if (width > 0 && height > 0)
            {
                bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, image.ToByteArray(MagickFormat.Bgra), width * 4);
                bitmap.Freeze();
            }
        }
        catch (Exception error) when (error.IsFileError() || error is MagickException) { }
        if (cache.Count >= Capacity) cache.Remove(order.Dequeue());
        cache[(path, size, trim)] = bitmap;
        order.Enqueue((path, size, trim));
        return bitmap;
    }
}
