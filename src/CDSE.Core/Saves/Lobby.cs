using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CDSE.Core.Saves;

// After a load the game numbers items from lobby.save's counter without checking the save, so a save that holds higher
// numbers than its lobby gets them handed out again as duplicates.
public sealed partial class SaveDocument
{
    private const string SlotSave = "save.save", SlotLobby = "lobby.save";
    private static readonly string[] CountedBlocks = ["InventorySaveData", "EquipmentSaveData", "MercenaryClanSaveData", "StoreSaveData", "QuestSaveData", "FactionSaveData"];
    private byte[]? lobbyFile;

    private static string? LobbyPath(string save) => Path.GetFileName(save).Equals(SlotSave, StringComparison.OrdinalIgnoreCase)
        ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(save))!, SlotLobby) : null;

    // The save opens even when the lobby beside it is damaged or locked.
    private static byte[]? ReadLobbyBeside(string save)
    {
        if (LobbyPath(save) is not { } path || !File.Exists(path)) return null;
        try
        {
            byte[] file = SaveContainer.ReadFile(path);
            LobbyCounter(file);
            return file;
        }
        catch (Exception error) when (error.IsFileError() || error is InvalidDataException or System.Text.DecoderFallbackException or OverflowException) { return null; }
    }

    private static (byte[] Blob, int Offset, ulong Value) LobbyCounter(byte[] file)
    {
        byte[] blob = SaveContainer.Decode(file).Blob;
        var field = SaveRecords.Read(blob, ParcLayout.Parse(blob), "LobbySaveData").Fields.Named("_generateNo");
        return (blob, field.StartOffset, field.Scalar(blob, "int64", 8));
    }

    public ulong? GeneratedNumber() => lobbyFile is null ? null : Math.Max(LobbyCounter(lobbyFile).Value, HighestNumber());
    // Decorations placed from the inventory keep their numbered item in FieldSaveData.
    private ulong HighestNumber() => ObjectNumbers(CountedBlocks, "_itemNo", "_reserveItemNo", "_mercenaryNo").Concat(PlacedItemNumbers(blob, Layout)).Where(n => n != ulong.MaxValue).DefaultIfEmpty(0ul).Max();

    // Without a lobby: the highest numbers under the top item that the save no longer holds, which the game never hands out again.
    internal ulong[] NewNumbers(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0) return [];
        const string exhausted = "This save has no free number for a new record.";
        if (GeneratedNumber() is ulong generated)
        {
            // The maximum marks an unnumbered item.
            if ((ulong)count >= ulong.MaxValue - generated) throw new InvalidOperationException(exhausted);
            return Enumerable.Range(1, count).Select(i => generated + (ulong)i).ToArray();
        }
        var numbers = new ulong[count];
        ulong number = ObjectNumbers(["InventorySaveData"], "_itemNo").Where(n => n != ulong.MaxValue).DefaultIfEmpty(0ul).Max();
        for (int i = 0; i < count; i++)
        {
            do if (number <= 1 || --number == 0) throw new InvalidOperationException(exhausted);
            while (blob.AsSpan().IndexOf(BitConverter.GetBytes(number)) >= 0);
            numbers[i] = number;
        }
        return numbers;
    }

    // Written before the save, as a counter ahead of its save only skips numbers. It never goes below the lobby on disk.
    private byte[]? WriteLobby(string path, bool samePath, bool backup, int retention)
    {
        const string changed = "The lobby changed on disk. Reopen the save before saving again.";
        byte[]? current;
        try { current = SaveContainer.ReadFile(path); }
        catch (FileNotFoundException) { current = null; }
        if (samePath && lobbyFile is not null && current is null) throw new IOException(changed);
        if ((lobbyFile ?? current) is not { } source) return null;
        var (blob, offset, counter) = LobbyCounter(source);
        ulong next = Math.Max(counter, HighestNumber());
        if (current is not null)
        {
            ulong onDisk = counter;
            if (lobbyFile is not null)
            {
                var disk = LobbyCounter(current);
                // Encryption can change, and our own failed attempt may have advanced only the counter.
                if (samePath && (disk.Offset != offset ||
                    !disk.Blob.AsSpan(0, offset).SequenceEqual(blob.AsSpan(0, offset)) ||
                    !disk.Blob.AsSpan(offset + sizeof(ulong)).SequenceEqual(blob.AsSpan(offset + sizeof(ulong)))))
                    throw new IOException(changed);
                onDisk = disk.Value;
            }
            if (onDisk >= next && (samePath || lobbyFile is null || current.AsSpan().SequenceEqual(lobbyFile))) return current;
            if (samePath) source = current;
            next = Math.Max(next, onDisk);
        }
        BinaryPrimitives.WriteUInt64LittleEndian(blob.AsSpan(offset), next);
        string prepared = Path.Combine(Path.GetDirectoryName(path)!, $".prepared-{Guid.NewGuid():N}.lobby");
        try
        {
            byte[] written = SaveContainer.Write(source, blob, prepared, preserveTrailer: true);
            byte[]? expected = current is null ? null : SHA256.HashData(current);
            if (SaveBackups.ReplacePrepared(prepared, path, expected, backup, retention) is { } copy)
                LobbyBackup = (path, copy);
            return written;
        }
        finally { FileErrors.DeleteQuietly(prepared); }
    }
}
