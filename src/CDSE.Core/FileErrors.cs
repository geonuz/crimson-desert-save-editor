namespace CDSE.Core;

public static class FileErrors
{
    public static bool IsFileError(this Exception error) => error is IOException or UnauthorizedAccessException;

    internal static void DeleteQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception error) when (error.IsFileError()) { }
    }
}
