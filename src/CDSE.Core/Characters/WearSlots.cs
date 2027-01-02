using CDSE.Core.Archives;
using CDSE.Core.Catalogs;
using CDSE.Core.Saves;

namespace CDSE.Core.Characters;

// What a playable character can put on, by slot. The slots are those of the save.
public sealed class WearSlots
{
    public const int MainHand = 0, OffHand = 1, Ranged = 2, Helmet = 3, Armour = 4, Gloves = 5, Boots = 6, Necklace = 9, TwoHanded = 13, Lantern = 15, Cloak = 16;
    // In the order things are put on: what comes later takes the place of what was there.
    public static IReadOnlyList<int> Shown { get; } = [Cloak, Armour, Gloves, Boots, Helmet, Necklace, MainHand, OffHand, Ranged, TwoHanded, Lantern];

    // How the game calls the people of a playable character where it says who can wear something.
    private static readonly Dictionary<uint, string> Tribes = new() { [Playable.Kliff] = "player_1", [Playable.Damiane] = "player_2", [Playable.Oongka] = "player_3" };
    private static readonly string[] TribeEndings = ["_none", "_male", "_female"];
    private readonly Dictionary<uint, uint[][]> slots;
    private readonly Dictionary<uint, uint> types = [];
    private readonly Dictionary<uint, HashSet<string>> tribes = [];

    public WearSlots(GameFiles game)
    {
        var kinds = ClientTables.Records(game.Tables("equiptypeinfo"));
        var sets = ClientTables.Records(game.Tables("equipslotinfo"));
        slots = Tribes.Keys.ToDictionary(character => character, character => ClientTables.EquipSlots(sets[character], kinds));
        var worn = slots.Values.SelectMany(s => Shown.Where(i => i < s.Length).SelectMany(i => s[i])).ToHashSet();
        var lanterns = slots.Values.Where(s => s.Length > Lantern).SelectMany(s => s[Lantern]).ToHashSet();
        // All proper equipment. What is left out is for duels or was never finished.
        var equipment = ClientTables.ItemGroups(game.Tables("itemgroupinfo")).Values.Where(g => g.Internal == "ItemGroup_Equip").SelectMany(g => g.Items).ToHashSet();
        if (equipment.Count == 0) throw new InvalidDataException("The equipment group is missing.");
        var names = new Dictionary<uint, string>();
        foreach (var (key, record) in ClientTables.Records(game.Tables("stringinfo"), emptyNames: true))
            if (new ClientReader(record.Bytes, record.Prefix).Text().ToLowerInvariant() is var name && (Tribes.ContainsValue(name) || TribeEndings.Any(e => name.EndsWith(e, StringComparison.Ordinal)))) names[key] = name;
        foreach (var (key, record) in ClientTables.Records(game.Tables("iteminfo")))
        {
            if (!equipment.Contains(key)) continue;
            uint type = ClientTables.ItemU32(record, ClientTables.ItemEquipType);
            var fields = record.Bytes.Span[record.Prefix..];
            // Lanterns can be carried without the mark that says so.
            if (!worn.Contains(type) || fields[ClientTables.ItemEquipable] != 1 && !lanterns.Contains(type)) continue;
            types[key] = type;
            var people = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i + 4 <= fields.Length; i++)
                if (names.TryGetValue(BitConverter.ToUInt32(fields[i..]), out var name)) people.Add(name);
            if (people.Count > 0) tribes[key] = people;
        }
    }

    public IEnumerable<int> Of(uint character) => Shown.Where(slot => slot < slots[character].Length && slots[character][slot].Length > 0);
    public bool Fits(uint character, int slot, uint item) => slot < slots[character].Length && types.TryGetValue(item, out uint type) && slots[character][slot].Contains(type)
        && (!tribes.TryGetValue(item, out var people) || people.Contains(Tribes[character]));
    public IEnumerable<uint> Items(uint character, int slot) => types.Keys.Where(item => Fits(character, slot, item));
}
