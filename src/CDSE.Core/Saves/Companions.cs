using System.Buffers.Binary;
using System.Text;

namespace CDSE.Core.Saves;

public sealed record CompanionTypes(Dictionary<uint, uint> Characters, Dictionary<uint, string> Types)
{
    public static CompanionTypes Shared { get; } = Embedded.Load<CompanionTypes>("CompanionTypes.json");
    // Mercenary character key to its work-skill knowledge keys, in game order.
    public Dictionary<uint, uint[]> Skills { get; init; } = [];
    /// <summary>The fish and insects the camp pond and insect enclosure take: one kind per catch item, which is what goes in and
    /// comes back out. Jellyfish have no item; the game breaks on one put in the pond.</summary>
    public Dictionary<uint, ResidentKind> Residents { get; init; } = [];
    /// <summary>The characters the game has one of (CharacterInfo byte 21 is 0): the legendary horses, the phoenix and other unique
    /// pets, the pink and golden sea mounts, the eastern and ghost ships. A roster takes these once and any other kind many times.</summary>
    public HashSet<uint> Single { get; init; } = [];
    /// <summary>Whether a roster may take <paramref name="key"/> again although <paramref name="present"/> holds one.</summary>
    public bool Repeats(uint key, IReadOnlySet<uint> present) => !Single.Contains(key) || !present.Contains(key);
    /// <summary>Shop staff (MercenaryInfo 74): mercenaries a shop employs, which the player does nothing with.</summary>
    public bool ShopStaff(uint key) => Characters.GetValueOrDefault(key) == 74;
    /// <summary>The groups whose order the editor changes (<see cref="SaveDocument.SwapCompanions"/>).</summary>
    public static string[] Orderable { get; } = ["pet", "special", "ship"];
    public string Group(uint key) => Characters.GetValueOrDefault(key) switch
    {
        64 => "playable", 78 => "horse", 67 => "pet", 81 => "special", 79 or 80 or 82 => "dedicated",
        70 or 71 or 72 or 73 or 74 => "mercenary", 68 => "domestic", 69 => "fish", 84 => "insect", 66 => "wagon", 85 => "ship", 83 => "internal", _ => "unknown"
    };
}
/// <summary>Unique: a creature the pond or enclosure keeps one of, outside its limit (golden carp, coelacanth, golden beetles ...).</summary>
public sealed record ResidentKind(uint Item, bool Unique);
public sealed record Companion(ulong Number, uint Key, string? Name)
{
    public string Group => CompanionTypes.Shared.Group(Key);
    public bool Editable => Group != "internal";
}

public sealed partial class SaveDocument
{
    private static SaveField MercenaryList(byte[] raw, ParcLayout layout) => SaveRecords.Read(raw, layout, "MercenaryClanSaveData").Fields.Named("_mercenaryDataList");
    // Adopts the candidate only if it reads back as the expected roster.
    private Companion[] CommitCompanions(byte[] candidate, Companion[] expected, string failure, ulong[]? expectedLinks = null)
    {
        Companion[] after = [];
        Transact(candidate, expectedLinks is null ? ["MercenaryClanSaveData"] : ["MercenaryClanSaveData", QuestBlock], (layout, _) =>
        {
            after = CompanionRecords(candidate, layout).Select(r => r.Value).ToArray();
            if (!after.SequenceEqual(expected)) throw new InvalidDataException(failure);
            if (expectedLinks is not null && !QuestLinks(candidate, layout).Select(l => l.Number).SequenceEqual(expectedLinks)) throw new InvalidDataException(failure);
        });
        return after;
    }

    private const string QuestBlock = "QuestSaveData";
    /// <summary>The mercenaries quests name (`_connectCharacterList` entries in QuestSaveData: character key and number), with
    /// where each number is written and the stage it belongs to. Ships, wagons, horses and some special mounts appear there.</summary>
    internal static (int Offset, uint Key, ulong Number, uint Stage)[] QuestLinks(byte[] raw, ParcLayout layout)
    {
        var links = new List<(int, uint, ulong, uint)>();
        void Walk(SaveField field, uint stage)
        {
            if (!field.Present) return;
            if (field.Name == "_connectCharacterList")
                foreach (var entry in field.ListElements)
                {
                    var number = entry.ChildFields.FirstOrDefault(c => c.Name == "_mercenaryNo");
                    var key = entry.ChildFields.FirstOrDefault(c => c.Name == "_characterKey");
                    if (number is not { Present: true } || number.TypeName != "MercenaryNo" || number.MetaSize != 8) continue;
                    links.Add((number.StartOffset, key is { Present: true } ? (uint)key.Scalar(raw, "CharacterKey", 4) : 0, number.Scalar(raw, "MercenaryNo", 8), stage));
                }
            if (field.ChildFields.FirstOrDefault(c => c.Name == "_key") is { Present: true, MetaSize: 4 } own) stage = (uint)own.Scalar(raw, own.TypeName, 4);
            foreach (var child in field.ChildFields) Walk(child, stage);
            foreach (var element in field.ListElements) Walk(element, stage);
        }
        if (layout.Blocks.Any(b => b.Name == QuestBlock))
            foreach (var field in SaveRecords.Read(raw, layout, QuestBlock).Fields) Walk(field, 0);
        return links.ToArray();
    }
    private static (Companion Value, int MaskOffset, int NameIndex, int Start, int End)[] CompanionRecords(byte[] raw, ParcLayout layout)
    {
        var list = MercenaryList(raw, layout);
        var seen = new HashSet<ulong>();
        return list.Elements("MercenarySaveData").Select(row =>
        {
            uint key = (uint)row.ChildFields.Named("_characterKey").Scalar(raw, "CharacterKey", 4);
            ulong number = row.ChildFields.Named("_mercenaryNo").Scalar(raw, "MercenaryNo", 8);
            var name = row.ChildFields.Named("_mercenaryName");
            if (!seen.Add(number) || name.TypeName != "staticstringA" || name.MetaKind != 1)
                throw new InvalidDataException("Unsupported companion record.");
            return (new Companion(number, key, name.Present ? name.Text(raw) : null),
                row.StartOffset + 2 + name.FieldIndex / 8, name.FieldIndex, name.StartOffset, name.EndOffset);
        }).ToArray();
    }
    public Companion[] ReadCompanions() => CompanionRecords(blob, Layout).Select(r => r.Value).ToArray();
    /// <summary>The longest name a companion takes; the game's own names are a few words.</summary>
    public const int MaxCompanionName = 64;
    public Companion[] RenameCompanions(IReadOnlyList<Companion> selected, string? name)
    {
        if (name is not null)
        {
            name = name.Trim();
            if (name.Length == 0 || name.Contains('\0')) throw new ArgumentException("Enter a name.", nameof(name));
            if (name.Length > MaxCompanionName) throw new ArgumentException($"A name has at most {MaxCompanionName} characters.", nameof(name));
        }
        var records = CompanionRecords(blob, Layout);
        var current = records.ToDictionary(r => r.Value.Number);
        if (selected.Count == 0 || selected.Select(r => r.Number).Distinct().Count() != selected.Count ||
            selected.Any(r => !r.Editable || !current.TryGetValue(r.Number, out var found) || found.Value != r))
            throw new InvalidOperationException("The companion selection changed or is read-only.");
        var targets = selected.Where(r => r.Name != name).ToArray();
        if (targets.Length == 0) return records.Select(r => r.Value).ToArray();
        byte[] bytes = name is null ? [] : new UTF8Encoding(false, true).GetBytes(name);
        if (name is not null) bytes = [.. BitConverter.GetBytes(bytes.Length), .. bytes];
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>();
        foreach (var target in targets)
        {
            var row = current[target.Number];
            byte bit = (byte)(1 << (row.NameIndex % 8)), mask = name is not null ? (byte)(blob[row.MaskOffset] | bit) : (byte)(blob[row.MaskOffset] & ~bit);
            regions.Add((row.MaskOffset, row.MaskOffset + 1, _ => [mask]));
            regions.Add((row.Start, row.End, _ => bytes));
        }
        var expected = records.Select(r => targets.Any(t => t.Number == r.Value.Number) ? r.Value with { Name = name } : r.Value).ToArray();
        return CommitCompanions(RecordLists.RewriteRegions(blob, EditBuffer, regions), expected, "Companion name verification failed.");
    }
}

public sealed record CompanionDetail(uint? Level, ulong? Experience, ulong? SkillPoints, ulong? Health, ulong? Mana, bool Main, bool Dead, uint? Workplace);

public sealed partial class SaveDocument
{
    public const uint RobotWorker = 1000006;

    public Dictionary<ulong, CompanionDetail> ReadCompanionDetails() => MercenaryList(blob, Layout).Elements("MercenarySaveData").ToDictionary(r => r.ChildFields.Named("_mercenaryNo").Scalar(blob, "MercenaryNo", 8), r => Detail(r.ChildFields));

    private CompanionDetail Detail(SaveField[] row)
    {
        ulong? Value(string name, string type, int size) => row.Named(name) is { Present: true } f ? f.Scalar(blob, type, size) : null;
        var level = row.Named("_levelData");
        var levels = level.Present ? level.ChildFields : [];
        return new(levels.FirstOrDefault(f => f.Name == "_level" && f.Present)?.Scalar(blob, "TLevel", 4) is ulong l ? (uint)l : null,
            levels.FirstOrDefault(f => f.Name == "_exp" && f.Present)?.Scalar(blob, "TExperience", 8),
            Value("_remainSkillPoint", "TSkillPoint", 2), Value("_currentHp", "TStat", 8), Value("_currentMp", "TStat", 8),
            Value("_isMainMercenary", "bool", 1) == 1, Value("_isDead", "bool", 1) == 1, (uint?)Value("_workPlaceFactionNodeKey", "FactionNodeKey", 4));
    }

    // Matthias joins through a quest, not a festival: he is in every DLC save, with equipment.
    private const uint QuestGuestWorker = 50901;
    /// <summary>How many festival recruits a camp hires at most (the game stops offering them at 100); Grey-0 does not count.</summary>
    public const int GuestWorkerLimit = 100;
    /// <summary>An NPC a festival recruits (MercenaryInfo 73, Mercenary_GuestWorker).</summary>
    public static bool IsGuestWorker(uint key) => key != QuestGuestWorker && CompanionTypes.Shared.Characters.GetValueOrDefault(key) == 73;
    /// <summary>Grey-0 and the NPCs a festival recruits can be added and removed.</summary>
    public static bool IsWorker(uint key) => key == RobotWorker || IsGuestWorker(key);
    /// <summary>The festival recruits in the roster, which <see cref="GuestWorkerLimit"/> counts.</summary>
    public static int GuestWorkerCount(IEnumerable<Companion> roster) => roster.Count(c => IsGuestWorker(c.Key));
    /// <summary>Workers an addition can create: Grey-0 any number of times, each recruitable NPC once while fewer than
    /// <see cref="GuestWorkerLimit"/> are hired, or past it when <paramref name="allowOverLimit"/>.</summary>
    public static uint[] WorkerChoices(IEnumerable<Companion> roster, bool allowOverLimit = false)
    {
        var all = roster as IReadOnlyCollection<Companion> ?? roster.ToArray();
        if (!allowOverLimit && GuestWorkerCount(all) >= GuestWorkerLimit) return [RobotWorker];
        var present = all.Select(c => c.Key).ToHashSet();
        // Festivals are DLC content, so a game without the DLC is offered Grey-0 only.
        return [RobotWorker, .. CompanionTypes.Shared.Characters.Keys.Where(k => !DlcContent.Hidden && k != RobotWorker && IsWorker(k) && !present.Contains(k)).Order()];
    }
    /// <summary>Worker numbers FactionSaveData names (workplace operators, camp spawns); removing one would leave a dangling reference.</summary>
    public HashSet<ulong> FactionWorkers() => ObjectNumbers(["FactionSaveData"], "_mercenaryNo");
    // The values of these number fields anywhere in the named blocks a save has.
    private HashSet<ulong> ObjectNumbers(string[] blocks, params string[] names)
    {
        var found = new HashSet<ulong>();
        void Visit(SaveField f)
        {
            if (!f.Present) return;
            // A number field is an 8-byte scalar; one of another shape under the same name is not a number.
            if (names.Contains(f.Name) && f.MetaKind is 0 or 2 && f.MetaSize == 8) found.Add(f.Scalar(blob, f.TypeName, 8));
            foreach (var c in f.ChildFields) Visit(c);
            foreach (var e in f.ListElements) Visit(e);
        }
        foreach (var block in blocks.Where(b => Layout.Blocks.Any(l => l.Name == b)))
            foreach (var f in SaveRecords.ReadObjects(blob, Layout, block).SelectMany(o => o.Fields)) Visit(f);
        return found;
    }
    /// <summary>Why a mercenary cannot be removed ("quest", "workplace", "spawn"), or null when it can.</summary>
    public static string? RemoveBlock(Companion worker, CompanionDetail? detail, IReadOnlySet<ulong> factionWorkers) =>
        !IsWorker(worker.Key) ? "quest"
        : detail?.Workplace is not null ? "workplace"
        : factionWorkers.Contains(worker.Number) ? "spawn" : null;
    public Companion[] AddWorker(uint key, bool allowOverLimit = false) => EditWorkers(key, null, allowOverLimit);
    public Companion[] RemoveWorker(Companion worker) => EditWorkers(0, worker);

    // A pet's record is a recruit's record plus where it stands (90 of 96 pets in eight saves hold nothing else but worn pet
    // gear), and no other block names a pet's number. A new pet stands where one already registered does, so a save needs one.
    // A fish in the camp pond and an insect in the insect storage are the same record, standing in the pond or the storage
    // (2.06 slot with five pond fish, each a few meters from the others); nothing else names their numbers either.
    private static readonly string[] SpawnFields = ["_spawnPosition", "_spawnYaw", "_spawnFieldInfoKey"];
    /// <summary>The groups whose record holds where it stands, so a new one stands where the last one does.</summary>
    public static string[] Residents { get; } = ["pet", "fish", "insect"];
    private SaveField? Home(string group) => MercenaryList(blob, Layout).Elements("MercenarySaveData").LastOrDefault(r =>
        CompanionTypes.Shared.Group((uint)r.ChildFields.Named("_characterKey").Scalar(blob, "CharacterKey", 4)) == group &&
        SpawnFields.All(n => r.ChildFields.Named(n) is { Present: true, MetaKind: 0 or 2 }));
    public bool CanAddPets => CanAddWorkers && Home("pet") is not null;
    /// <summary>Pets an addition can create: any kind, one the game has one of only while not in the roster (or again when
    /// <paramref name="allowOverLimit"/>); DLC ones only with the DLC.</summary>
    public static uint[] PetChoices(IEnumerable<Companion> roster, bool allowOverLimit = false)
    {
        var present = roster.Select(c => c.Key).ToHashSet();
        return CompanionTypes.Shared.Characters.Keys.Where(k => CompanionTypes.Shared.Group(k) == "pet" && (allowOverLimit || CompanionTypes.Shared.Repeats(k, present)) &&
            !(DlcContent.Hidden && DlcContent.Shared.Characters.Contains(k))).Order().ToArray();
    }
    /// <summary>How many fish the pond, or insects the enclosure, holds besides the unique ones (the game shows n / 30; user, 2.06.00).</summary>
    public const int ResidentLimit = 30;
    /// <summary>The fish or insects of <paramref name="group"/> in the roster: those that count toward <see cref="ResidentLimit"/>
    /// (every kind but the unique ones, including kinds the game would not take) and the unique ones.</summary>
    public static (int Counted, int Unique) ResidentCount(string group, IEnumerable<Companion> roster)
    {
        var mine = roster.Where(c => c.Group == group).ToArray();
        int unique = mine.Count(c => CompanionTypes.Shared.Residents.GetValueOrDefault(c.Key)?.Unique == true);
        return (mine.Length - unique, unique);
    }
    /// <summary>Fish the pond or insects the enclosure can take: the kinds the game takes in as items, a kind as often as wanted until
    /// the limit, a unique one once and outside the limit; DLC ones only with the DLC. <paramref name="allowOverLimit"/> lifts the
    /// limit and lets a unique one in again.</summary>
    public static uint[] ResidentChoices(string group, IEnumerable<Companion> roster, bool allowOverLimit = false)
    {
        var all = roster as IReadOnlyCollection<Companion> ?? roster.ToArray();
        var present = all.Select(c => c.Key).ToHashSet();
        bool full = !allowOverLimit && ResidentCount(group, all).Counted >= ResidentLimit;
        return CompanionTypes.Shared.Residents.Where(p => CompanionTypes.Shared.Group(p.Key) == group && (p.Value.Unique ? allowOverLimit || !present.Contains(p.Key) : !full) &&
            !(DlcContent.Hidden && DlcContent.Shared.Characters.Contains(p.Key))).Select(p => p.Key).Order().ToArray();
    }
    public Companion[] AddPet(uint key, bool allowOverLimit = false) => AddResident(key, "pet", PetChoices(ReadCompanions(), allowOverLimit));
    private Companion[] AddResident(uint key, string group, uint[] choices)
    {
        var before = ReadCompanions();
        if (!choices.Contains(key)) throw new InvalidOperationException("This character cannot be added or is already in the roster.");
        if (!CanAddWorkers || Home(group) is not { } home) throw new InvalidOperationException("Register one in the game first.");
        ulong number = NewNumbers(1)[0];
        var record = WorkerRecord(key, number, FieldTime())!;
        var values = new Dictionary<string, object>(record.Values);
        foreach (string name in SpawnFields) { var f = home.ChildFields.Named(name); values[name] = blob[f.StartOffset..f.EndOffset]; }
        return AppendCompanion(before, record with { Values = values }, "Companion verification failed.");
    }

    // The fields a recruited worker's record holds, as the game writes it (slot pair 106 → 105, 2026-11-11).
    private static readonly (string Name, string Type, int Kind, int Size)[] WorkerFields =
        [("_characterKey", "CharacterKey", 0, 4), ("_mercenaryNo", "MercenaryNo", 0, 8), ("_levelData", "ReflectObject", 4, 8),
         ("_lastPaidTime", "uint64", 0, 8), ("_lastBreedingTime", "uint64", 0, 8), ("_isInitialize", "bool", 0, 1)];
    /// <summary>Whether this save's schema has every type a new worker record needs. Saves from before the first companion may not.</summary>
    public bool CanAddWorkers => Layout.Blocks.Any(b => b.Name == "MercenaryClanSaveData") && WorkerRecord(0, 0, 0) is not null;

    // A recruit's record as the game writes it: key, number, an experience record holding only its empty daily counters, and
    // pay and breeding times both set to the field time of the recruitment. Null when the schema lacks a type it needs.
    private RecordLists.Nested? WorkerRecord(uint key, ulong number, ulong time)
    {
        var types = Layout.Types.ToDictionary(t => t.Name);
        if (!types.TryGetValue("MercenarySaveData", out var mercenary) || !types.TryGetValue("ExperienceLevelSaveData", out var level) ||
            !types.TryGetValue("FriendlyDailyCountSaveData", out _))
            return null;
        if (!WorkerFields.All(w => mercenary.Fields.Any(f => (f.Name, f.TypeName, (int)f.Kind, (int)f.Size) == w))) return null;
        // Every object field of the experience record is a daily counter, and the game writes each one, empty.
        var counters = level.Fields.Where(f => f.Kind == 4).ToArray();
        if (counters.Length == 0 || counters.Any(f => !f.Name.EndsWith("DailyCountData", StringComparison.Ordinal))) return null;
        return new("MercenarySaveData", new Dictionary<string, object>
        {
            ["_characterKey"] = BitConverter.GetBytes(key), ["_mercenaryNo"] = BitConverter.GetBytes(number),
            ["_levelData"] = new RecordLists.Nested("ExperienceLevelSaveData",
                counters.ToDictionary(f => f.Name, object (_) => new RecordLists.Nested("FriendlyDailyCountSaveData", new Dictionary<string, object>()))),
            ["_lastPaidTime"] = BitConverter.GetBytes(time), ["_lastBreedingTime"] = BitConverter.GetBytes(time), ["_isInitialize"] = new byte[] { 1 }
        });
    }

    // Grey-0 robots and festival recruits hold only their key, number, pay times and flags. Only FactionSaveData names them
    // elsewhere (workplace operators, camp spawns), so an addition, or a removal of one it does not name, touches only this list.
    private Companion[] EditWorkers(uint add, Companion? remove, bool allowOverLimit = false)
    {
        var before = ReadCompanions();
        if (remove is not null && (!IsWorker(remove.Key) || !before.Contains(remove)))
            throw new InvalidOperationException("The mercenary selection changed. Load the save again.");
        if (remove is null && (!IsWorker(add) || add != RobotWorker && before.Any(c => c.Key == add)))
            throw new InvalidOperationException("This character cannot be added or is already in the roster.");
        if (remove is null && !allowOverLimit && IsGuestWorker(add) && GuestWorkerCount(before) >= GuestWorkerLimit)
            throw new InvalidOperationException("The guest worker limit has been reached.");
        if (remove is null) DlcContent.Refuse(add != RobotWorker);
        if (!MercenaryList(blob, Layout).Present) throw new InvalidOperationException("This save has no companion list yet.");
        if (remove is null)
        {
            if (!CanAddWorkers) throw new InvalidOperationException("This save's format has no room for a new worker yet. Recruit one in game first.");
            // The game appends a recruit and stamps it with the current field time.
            return AppendCompanion(before, WorkerRecord(add, NewNumbers(1)[0], FieldTime())!, "Worker verification failed.");
        }
        if (FactionWorkers().Contains(remove.Number)) throw new InvalidOperationException("A workplace or camp spawn record still names this worker, so it cannot be removed.");
        return CommitCompanions(RecordLists.RewriteRegions(blob, EditBuffer, RosterRegions([], remove)), before.Where(c => c.Number != remove.Number).ToArray(), "Worker verification failed.");
    }

    // Every object and list element in a record points at its own payload with an absolute u32 just before it, and list
    // headers hold only counts, so a record moves by shifting those pointers and nothing else.
    private byte[] MovedRecord(SaveField record, int start, ulong number)
    {
        byte[] copy = blob.AsSpan(record.StartOffset, record.EndOffset - record.StartOffset).ToArray();
        void Walk(SaveField field)
        {
            if (!field.Present) return;
            if (field.ChildPayloadOffset != 0)
                BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(field.ChildPayloadOffset - 4 - record.StartOffset), checked((uint)(field.ChildPayloadOffset + start - record.StartOffset)));
            foreach (var child in field.ChildFields) Walk(child);
            foreach (var element in field.ListElements) Walk(element);
        }
        Walk(record);
        BinaryPrimitives.WriteUInt64LittleEndian(copy.AsSpan(record.ChildFields.Named("_mercenaryNo").StartOffset - record.StartOffset), number);
        return copy;
    }

    // The game lists pets, special mounts and ships in acquisition order, which is both their list order and their number
    // order, so two of them trade places by exchanging everything except the number. Outside their own records only quests
    // name them (`_connectCharacterList`: ships, a few special mounts), by character key and number; such an entry follows its
    // character to the other number.
    public Companion[] SwapCompanions(Companion first, Companion second)
    {
        var before = ReadCompanions();
        if (first.Number == second.Number || first.Group != second.Group || !CompanionTypes.Orderable.Contains(first.Group) || !before.Contains(first) || !before.Contains(second))
            throw new InvalidOperationException("The order cannot change or the selection changed. Load the save again.");
        SaveField a = CompanionRow(first), b = CompanionRow(second);
        var regions = new List<(int Start, int End, Func<int, byte[]> Encode)>
            { (a.StartOffset, a.EndOffset, start => MovedRecord(b, start, first.Number)), (b.StartOffset, b.EndOffset, start => MovedRecord(a, start, second.Number)) };
        var links = QuestLinks(blob, Layout);
        ulong Moved((int Offset, uint Key, ulong Number, uint Stage) l) => l.Number == first.Number && l.Key == first.Key ? second.Number
            : l.Number == second.Number && l.Key == second.Key ? first.Number : l.Number;
        foreach (var link in links.Where(l => Moved(l) != l.Number))
            regions.Add((link.Offset, link.Offset + 8, _ => BitConverter.GetBytes(Moved(link))));
        byte[] candidate = RecordLists.RewriteRegions(blob, EditBuffer, regions);
        var expected = before.Select(c => c.Number == first.Number ? second with { Number = first.Number } : c.Number == second.Number ? first with { Number = second.Number } : c).ToArray();
        return CommitCompanions(candidate, expected, "Companion order verification failed.",
            regions.Count > 2 ? links.Select(Moved).ToArray() : null);
    }
}
