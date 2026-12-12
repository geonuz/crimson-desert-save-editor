namespace CDSE.Core;

public static class FileErrors
{
    /// <summary>A file system failure the user can act on: a locked, missing or read-only file, a full disk, no access.</summary>
    public static bool IsFileError(this Exception error) => error is IOException or UnauthorizedAccessException;

    /// <summary>Removes a temporary file if it is there. A lock (an antivirus scan, Explorer) leaves it behind rather than hiding
    /// the error or result of the work it was part of.</summary>
    internal static void DeleteQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception error) when (error.IsFileError()) { }
    }
}
