using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CDSE.Core.Saves;

// Released versions wrote mission rows without array markers, which crash the game at the title screen.
public sealed partial class SaveDocument
{
    public static List<(string Source, string Backup)> Repair(string path, IReadOnlySet<SaveFix> fixes)
    {
        var made = new List<(string Source, string Backup)>();
        if (fixes.Contains(SaveFix.Integrity) && Reseal(path) is { } resealed) made.Add((path, resealed));
        var document = Open(path);
        if (fixes.Contains(SaveFix.MissionRows)) document.RepairMissionRows();
        if (fixes.Contains(SaveFix.Enchants))
            foreach (int limit in document.Items.Where(CanLowerEnchant).Select(i => i.MaxEnchant).Distinct().ToArray())
                document.SetEnchant(document.Items.Where(i => CanLowerEnchant(i) && i.MaxEnchant == limit), (ushort)limit);
        if (fixes.Contains(SaveFix.ImportantItems)) document.ReleaseCollection();
        if (!document.IsDirty) return made;
        if (document.SaveTo(path) is { } recovery) made.Add((path, recovery));
        if (document.LobbyBackup is { } lobby) made.Add(lobby);
        return made;
    }
    private static bool CanLowerEnchant(InventoryItem item) => SaveCheckup.OverEnchant(item) && item.MaxEnchant > 0;

    private static string? Reseal(string path)
    {
        byte[] file = SaveContainer.ReadFile(path);
        if (SaveContainer.Open(file).SignedBy(file)) return null;
        string prepared = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".prepared-{Guid.NewGuid():N}.save");
        try
        {
            SaveContainer.Reseal(file, prepared);
            return SaveBackups.ReplacePrepared(prepared, path, SHA256.HashData(file), true);
        }
        finally { FileErrors.DeleteQuietly(prepared); }
    }

    public static string? LatestGoodBackup(string path) => SaveBackups.List(path).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(backup =>
    {
        try { return Open(backup).DamagedRows == 0; }
        catch (Exception error) when (error is not OutOfMemoryException) { return false; }
    });

    public static string? RestoreBackup(string path, string backup) => SaveBackups.Restore(path, backup, SaveBackups.Hash(path));

    public int RepairMissionRows()
    {
        var block = SaveRecords.Read(blob, Layout, "QuestSaveData");
        var list = block.Fields.Named("_missionStateList");
        var type = Layout.Types[Layout.TypeIndex("MissionStateData")];
        int damaged = list.ListElements.Count(r => RecordLists.Fields(blob, type, r) is null);
        if (damaged == 0) return 0;
        var before = ChallengeState.Read(blob, block);
        var edit = new ListEdit(list, type.Name, "_key", [], Salvage: Salvage);
        byte[] candidate = RecordLists.Rewrite(blob, Layout, EditBuffer, edit);
        Transact(candidate, ["QuestSaveData"], (layout, _) =>
        {
            var after = SaveRecords.Read(candidate, layout, "QuestSaveData");
            var state = ChallengeState.Read(candidate, after);
            if (after.Fields.Named("_missionStateList").ListElements.Any(r => RecordLists.Fields(candidate, type, r) is null) ||
                !before.Matches(state))
                throw new InvalidDataException("Mission row repair verification failed.");
        });
        return damaged;
    }

    private static Dictionary<string, ReadOnlyMemory<byte>> Salvage(byte[] raw, ParcType type, SaveField record)
    {
        var values = new Dictionary<string, ReadOnlyMemory<byte>>();
        int cursor = record.ChildPayloadOffset + 4, end = record.EndOffset - 4;
        for (int i = 0; i < type.Fields.Count; i++)
        {
            var f = type.Fields[i];
            if ((raw[record.StartOffset + 2 + i / 8] & (1 << (i % 8))) == 0 || f.Name == "_newAlarm") continue;
            if (f.Kind is not 0 and not 2 || f.Size == 0 || cursor + f.Size > end) throw new InvalidDataException("Unsupported damaged mission row.");
            values.Add(f.Name, raw.AsMemory(cursor, f.Size));
            cursor += f.Size;
        }
        if (!values.TryGetValue("_key", out var key) || key.Length != 4) throw new InvalidDataException("Unsupported damaged mission row.");
        values["_newAlarm"] = new byte[1];
        if (values.ContainsKey("_completedTime"))
            values["_usedTagList"] = RecordLists.ArrayBytes(ChallengeCatalog.CompletedTags(BinaryPrimitives.ReadUInt32LittleEndian(key.Span)));
        return values;
    }
}
