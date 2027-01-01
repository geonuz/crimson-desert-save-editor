using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;

namespace CDSE.App;

public static class ItemImages
{
    private const int Capacity = 512;
    private static readonly Dictionary<(string, uint, bool), BitmapSource?> cache = new();
    private static readonly Queue<(string, uint, bool)> order = new();
    private static readonly HashSet<string> missing = [];
    internal static void Clear() { cache.Clear(); order.Clear(); missing.Clear(); }
    public static BitmapSource? Get(uint key, uint size) => GetCached("items", $"{key}.webp", size);

    internal static BitmapSource? GetCached(string group, string name, uint size, bool trim = false) =>
        CatalogFiles.Synced ? GetFile(Path.Combine(CatalogFiles.Cache, "images", group, name), size, trim) : null;

    public static BitmapSource? Read(byte[] data, uint size)
    {
        try { using var image = new MagickImage(data); return Small(image, size); }
        catch (MagickException) { return null; }
    }
    private static BitmapSource? Small(MagickImage image, uint size)
    {
        image.Thumbnail(size, size);
        image.Depth = 8;
        int width = (int)image.Width, height = (int)image.Height;
        if (width <= 0 || height <= 0) return null;
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, image.ToByteArray(MagickFormat.Bgra), width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    public static BitmapSource? GetFile(string path, uint size, bool trim = false)
    {
        if (cache.TryGetValue((path, size, trim), out var cached)) return cached;
        if (missing.Contains(path)) return null;
        if (!File.Exists(path)) { missing.Add(path); return null; }
        BitmapSource? bitmap = null;
        try
        {
            // WPF cannot read WebP everywhere.
            using var image = new MagickImage(path, new MagickReadSettings { BackgroundColor = MagickColors.Transparent });
            if (trim) { image.Trim(); image.ResetPage(); }
            bitmap = Small(image, size);
        }
        catch (Exception error) when (error.IsFileError() || error is MagickException) { }
        if (cache.Count >= Capacity) cache.Remove(order.Dequeue());
        cache[(path, size, trim)] = bitmap;
        order.Enqueue((path, size, trim));
        return bitmap;
    }
}
