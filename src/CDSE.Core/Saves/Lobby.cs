using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CDSE.Core.Saves;

// A slot folder holds save.save and lobby.save. The lobby keeps the game's last handed-out item and mercenary number
// (LobbySaveData._generateNo); after a load the game numbers from there without checking the save, so a save.save that
// holds higher numbers than its lobby gets them handed out again as duplicates.
public sealed partial class SaveDocument
{
    private const string SlotSave = "save.save", SlotLobby = "lobby.save";
    // Blocks whose item and mercenary numbers the counter has passed. Field drops carry numbers from elsewhere, above it.
    private static readonly string[] CountedBlocks = ["InventorySaveData", "EquipmentSaveData", "MercenaryClanSaveData", "StoreSaveData", "QuestSaveData", "FactionSaveData"];
    private byte[]? lobbyFile;

    private static string? LobbyPath(string save) => Path.GetFileName(save).Equals(SlotSave, StringComparison.OrdinalIgnoreCase)
        ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(save))!, SlotLobby) : null;

    // A lobby that does not read leaves the document without one, as for a save outside a slot: a damaged one, and one the game
    // holds locked or removes while it is read. The save beside it opens either way.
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

    /// <summary>The last number the game handed out: the lobby's counter, or a higher number this save already holds. Null without a lobby.</summary>
    public ulong? GeneratedNumber() => lobbyFile is null ? null : Math.Max(LobbyCounter(lobbyFile).Value, HighestNumber());
    // Decorations placed from the inventory keep their item, numbered from the counter, in FieldSaveData (a shop import numbers them anew).
    private ulong HighestNumber() => ObjectNumbers(CountedBlocks, "_itemNo", "_reserveItemNo", "_mercenaryNo").Concat(PlacedItemNumbers(blob, Layout)).Where(n => n != ulong.MaxValue).DefaultIfEmpty(0ul).Max();

    // Items and mercenaries share one number sequence whose counter sits in the slot's lobby.save, so new records take the
    // next numbers as the game would hand them out, and saving raises the lobby past them. Without a lobby they take the
    // highest numbers below the top inventory item that no bytes in the save hold: ones items used up, below any counter
    // that matches the save, so the game never hands them out again.
    internal ulong[] NewNumbers(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0) return [];
        const string exhausted = "This save has no free number for a new record.";
        if (GeneratedNumber() is ulong generated)
        {
            // The maximum is reserved. Check the whole batch before adding to the counter.
            if ((ulong)count >= ulong.MaxValue - generated) throw new InvalidOperationException(exhausted);
            return Enumerable.Range(1, count).Select(i => generated + (ulong)i).ToArray();
        }
        var numbers = new ulong[count];
        // An inventory with no numbered item leaves nothing to count down from.
        ulong number = ObjectNumbers(["InventorySaveData"], "_itemNo").Where(n => n != ulong.MaxValue).DefaultIfEmpty(0ul).Max();
        for (int i = 0; i < count; i++)
        {
            do if (number <= 1 || --number == 0) throw new InvalidOperationException(exhausted);
            while (blob.AsSpan().IndexOf(BitConverter.GetBytes(number)) >= 0);
            numbers[i] = number;
        }
        return numbers;
    }

    // Writes the lobby beside a slot's save.save before the save itself: a counter ahead of its save only skips numbers.
    // A save from another slot brings its own lobby; one from outside a slot raises the lobby already there. The counter
    // never goes below what the lobby on disk holds, in case the game saved there since this document was read.
    private byte[]? WriteLobby(string path, bool samePath, bool backup, int retention)
    {
        const string changed = "The lobby changed on disk. Reopen the save before saving again.";
        // Opening can tolerate an unreadable lobby. Saving must know its counter before replacing it.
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
                // Encryption can change, and our own previous attempt may have advanced only the counter.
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
