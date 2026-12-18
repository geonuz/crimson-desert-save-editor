using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CDSE.Core.Saves;

public static class SaveBackups
{
    // The game empties a slot folder when it saves there, so a slot's backups sit beside the slot folders, one folder per slot.
    public static string DirectoryFor(string source)
    {
        string folder = Folder(source);
        return Slot(folder) is { } parent ? Path.Combine(parent, "backups", Path.GetFileName(folder)) : Path.Combine(folder, "backups");
    }
    public static string PristinePath(string source) => Path.Combine(DirectoryFor(source), Path.GetFileName(source) + ".PRISTINE.bak");
    // Named after the account and slot folders so a person can find a slot's copies; other saves add a short hash of their folder.
    public static string MirrorDirectory(string source, string appDirectory)
    {
        string folder = Folder(source);
        return Path.Combine(appDirectory, "backups", Slot(folder) is { } parent
            ? Path.Combine(Path.GetFileName(parent), Path.GetFileName(folder)) : Path.GetFileName(folder) + "_" + HashName(folder)[..8]);
    }
    private static string Folder(string source) => Path.GetDirectoryName(Path.GetFullPath(source))!;
    private static string? Slot(string folder)
    {
        string name = Path.GetFileName(folder);
        return name.Length > 4 && name.StartsWith("slot", StringComparison.OrdinalIgnoreCase) && name[4..].All(char.IsAsciiDigit)
            ? Path.GetDirectoryName(folder) : null;
    }
    private static string HashName(string path) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant()))).ToLowerInvariant();
    public static string[] List(string source) => Directory.Exists(DirectoryFor(source))
        ? Directory.EnumerateFiles(DirectoryFor(source)).Where(p => Path.GetFileName(p).StartsWith(Path.GetFileName(source) + ".", StringComparison.Ordinal)
            && p.EndsWith(".bak", StringComparison.Ordinal)).OrderDescending(StringComparer.Ordinal).ToArray() : [];
    public static byte[] Hash(string path) { using var stream = File.OpenRead(path); return SHA256.HashData(stream); }

    public static string? Create(string source, string? directory = null, int retention = 10)
    {
        if (!File.Exists(source)) return null;
        directory ??= DirectoryFor(source);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Path.GetFileName(source)}.{DateTime.Now:yyyyMMdd_HHmmss_ffffff}_{Guid.NewGuid().ToString("N")[..8]}.bak");
        CopyVerified(source, path);
        Prune(directory, Path.GetFileName(source), retention);
        return path;
    }

    public static void Mirror(string source, string backup, string appDirectory, int retention = 10)
    {
        string directory = OpenMirror(source, appDirectory);
        CopyVerified(backup, Path.Combine(directory, Path.GetFileName(backup)));
        Prune(directory, Path.GetFileName(source), retention);
    }

    public static string OpenMirror(string source, string appDirectory)
    {
        string directory = MirrorDirectory(source, appDirectory);
        // Older versions named the folder by a hash of the save path.
        string old = Path.Combine(appDirectory, "backups", HashName(Path.GetFullPath(source))[..12]);
        if (!Directory.Exists(directory) && Directory.Exists(old))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(directory)!);
            Directory.Move(old, directory);
        }
        Directory.CreateDirectory(directory);
        return directory;
    }

    // Older versions kept backups in the slot folder, where the game deletes them the next time it saves there.
    private static void Adopt(string source)
    {
        string old = Path.Combine(Folder(source), "backups"), current = DirectoryFor(source);
        if (old.Equals(current, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(old)) return;
        Directory.CreateDirectory(current);
        foreach (string file in Directory.GetFiles(old, "*.save.*.bak"))
        {
            string target = Path.Combine(current, Path.GetFileName(file));
            if (!File.Exists(target)) File.Move(file, target);
        }
        if (!Directory.EnumerateFileSystemEntries(old).Any()) Directory.Delete(old);
    }

    private static void Prune(string directory, string sourceName, int retention)
    {
        if (retention <= 0) return;
        var pattern = new Regex("^" + Regex.Escape(sourceName) + @"\.\d{8}_\d{6}(?:_\d{6}_[0-9a-f]{8})?\.bak$");
        foreach (string old in Directory.EnumerateFiles(directory).Where(p => pattern.IsMatch(Path.GetFileName(p))).OrderDescending(StringComparer.Ordinal).Skip(retention).ToArray())
            // The save or restore this follows is already done; a backup held open is left for the next one to remove.
            try { File.Delete(old); }
            catch (Exception error) when (error.IsFileError()) { }
    }

    // On opening, a reference lost beside the save comes back from the app folder rather than from the file now there.
    public static void Pristine(string source, bool replace = false, string? appDirectory = null)
    {
        Adopt(source);
        string target = PristinePath(source);
        string? kept = null;
        // A read-only app folder only loses the copy there, which MirrorPristine reports.
        if (appDirectory is not null)
            try { kept = Path.Combine(OpenMirror(source, appDirectory), Path.GetFileName(target)); }
            catch (Exception error) when (error.IsFileError()) { }
        if (!replace && File.Exists(target)) return;
        Place(!replace && File.Exists(kept) ? kept! : source, target);
    }

    public static void MirrorPristine(string source, string appDirectory, bool replace = false)
    {
        string target = PristinePath(source), copy = Path.Combine(OpenMirror(source, appDirectory), Path.GetFileName(target));
        if (File.Exists(target) && (replace || !File.Exists(copy))) Place(target, copy);
    }

    private static void Place(string from, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            CopyVerified(from, temporary);
            SaveContainer.Check(temporary);
            if (File.Exists(target)) File.Replace(temporary, target, null);
            else File.Move(temporary, target);
        }
        finally { FileErrors.DeleteQuietly(temporary); }
    }

    public static string? Restore(string source, string backup, byte[] expectedHash)
    {
        if (!List(source).Contains(Path.GetFullPath(backup), StringComparer.OrdinalIgnoreCase))
            throw new IOException("Select a backup belonging to this save.");
        string temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(source))!, $".restore_{Guid.NewGuid():N}.save");
        try
        {
            CopyVerified(backup, temporary);
            SaveContainer.Check(temporary);
            return ReplacePrepared(temporary, source, expectedHash, true);
        }
        finally { FileErrors.DeleteQuietly(temporary); }
    }

    private const string DestinationChanged = "The destination changed on disk. Reload it before saving or restoring.";

    // Reject an existing conflict before touching the companion lobby. ReplacePrepared checks again at commit.
    internal static void CheckDestination(string destination, byte[]? expectedHash, bool transferringLobby)
    {
        if (expectedHash is not null)
        {
            // A reader can allow hashing but deny the delete access needed by File.Replace.
            // Probe that access before copying a different slot's lobby, without modifying the save.
            using var current = transferringLobby
                ? new FileInfo(destination).Create(FileMode.Open, FileSystemRights.Read | FileSystemRights.Delete,
                    FileShare.Read | FileShare.Delete, 4096, FileOptions.None, null)
                : File.OpenRead(destination);
            if (!SHA256.HashData(current).AsSpan().SequenceEqual(expectedHash)) throw new IOException(DestinationChanged);
            return;
        }
        try { File.GetAttributes(destination); }
        catch (FileNotFoundException) { return; }
        throw new IOException(DestinationChanged);
    }

    internal static string? ReplacePrepared(string temporary, string destination, byte[]? expectedHash, bool backup, int retention = 10)
    {
        if (expectedHash is null) { File.Move(temporary, destination); return null; }
        // Keep ordinary writers out while checking, backing up and replacing the file.
        using var current = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (!SHA256.HashData(current).AsSpan().SequenceEqual(expectedHash))
            throw new IOException(DestinationChanged);
        string? recovery = backup ? Create(destination, retention: retention) : null;
        if (!Hash(destination).AsSpan().SequenceEqual(expectedHash)) throw new IOException("The destination changed during backup.");
        File.Replace(temporary, destination, null);
        return recovery;
    }

    private static void CopyVerified(string source, string destination)
    {
        bool created = false;
        try
        {
            using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { created = true; input.CopyTo(output); output.Flush(true); }
            input.Position = 0;
            if (!SHA256.HashData(input).AsSpan().SequenceEqual(Hash(destination))) throw new IOException("Backup verification failed.");
            File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source));
        }
        catch { if (created) FileErrors.DeleteQuietly(destination); throw; }
    }
}
