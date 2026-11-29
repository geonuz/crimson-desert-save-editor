namespace CDSE.Core;

public static class FileErrors
{
    /// <summary>A file system failure the user can act on: a locked, missing or read-only file, a full disk, no access.</summary>
    public static bool IsFileError(this Exception error) => error is IOException or UnauthorizedAccessException;
}
