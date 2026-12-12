using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace CDSE.Core.Saves;

/// <summary>One entry per slot. A content match avoids decoding the entire save on refresh.</summary>
public sealed class SaveVersionCache
{
    private readonly ConcurrentDictionary<string, (DateTime Modified, long Length, byte[] Hash, uint Version)> entries = new(StringComparer.OrdinalIgnoreCase);

    public uint? Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            bool known = entries.TryGetValue(info.FullName, out var cached);
            if (known && cached.Length == info.Length)
            {
                try
                {
                    using var stream = File.OpenRead(info.FullName);
                    if (stream.Length == cached.Length && SHA256.HashData(stream).AsSpan().SequenceEqual(cached.Hash))
                        return cached.Version;
                }
                // Keep the last display value during a sharing violation, never use it to open the slot.
                catch (IOException e) when ((e.HResult & 0xffff) is 32 or 33 && cached.Modified == info.LastWriteTimeUtc)
                { return cached.Version; }
            }
            entries.TryRemove(info.FullName, out _);
            byte[] file = SaveContainer.ReadFile(info.FullName);
            uint version = new SaveDocument.Preview(info.FullName, file).Version;
            byte[] hash = SHA256.HashData(file);
            entries[info.FullName] = (info.LastWriteTimeUtc, file.Length, hash, version);
            return version;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return null; }
    }
}
