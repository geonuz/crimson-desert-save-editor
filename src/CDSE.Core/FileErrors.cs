namespace CDSE.Core;

public static class FileErrors
{
    public static bool IsFileError(this Exception error) => error is IOException or UnauthorizedAccessException;
    public static bool IsLocked(this IOException error) => Win32Code(error) is SharingViolation or LockViolation;
    public static bool IsDiskFull(this IOException error) => Win32Code(error) is HandleDiskFull or DiskFull;
    private const int SharingViolation = 32, LockViolation = 33, HandleDiskFull = 39, DiskFull = 112;
    private static int Win32Code(IOException error) => error.HResult & 0xFFFF;

    internal static void DeleteQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception error) when (error.IsFileError()) { }
    }
}
