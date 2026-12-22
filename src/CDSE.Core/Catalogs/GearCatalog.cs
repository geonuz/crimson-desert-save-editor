using CDSE.Core.Saves;

namespace CDSE.Core.Catalogs;

/// <summary>Dye: a letter per dye part (- none, c cloth, l leather, m metal, n no choice, x differs between models).
/// Mounts: tribe and slot set. Slots: the types each slot takes. Wearables: type and tribes, none listed for any.</summary>
public sealed record GearCatalog(Dictionary<uint, string> Dye, Dictionary<uint, Dictionary<string, string>> ColorGroups, Dictionary<uint, Dictionary<string, string>> EquipTypes,
    Dictionary<string, uint[]> Addable, Dictionary<uint, uint[]> Mounts, Dictionary<uint, uint[][]> Slots, Dictionary<uint, uint[]> Wearables,
    Dictionary<uint, uint> Parts, Dictionary<uint, uint[]> Comes, HashSet<uint> Services)
{
    public static GearCatalog Shared { get; } = Embedded.Load<GearCatalog>("Gear.json");
    public OutfitCatalog Outfits { get; init; } = new(0, [], []);
    public const int Textures = 10, DyeParts = 12;

    public bool CanDye(uint item) => Dye.ContainsKey(item);
    public int[] PartsOf(uint item) => Dye.TryGetValue(item, out var parts) ? Enumerable.Range(0, parts.Length).Where(i => parts[i] != '-').ToArray() : [];
    public char MaterialOf(uint item, int part) => Dye.TryGetValue(item, out var parts) && part >= 0 && part < parts.Length ? parts[part] : '-';

    public uint[][] SlotsOf(uint character) => Mounts.TryGetValue(character, out var mount) && Slots.TryGetValue(mount[1], out var slots) ? slots : [];
    public bool CanWear(uint character, int slot, uint item) => SlotsOf(character) is var slots && slot >= 0 && slot < slots.Length &&
        Wearables.TryGetValue(item, out var wearable) && slots[slot].Contains(wearable[0]) &&
        (wearable.Length == 1 || wearable.AsSpan(1).Contains(Mounts[character][0]));
    public bool CanMake(uint item) => ItemRules.CanAdd(item) || Parts.ContainsKey(item) && !(DlcContent.Hidden && DlcContent.Shared.Items.Contains(item));
    public uint[] WearablesFor(uint character, int slot) => Wearables.Keys.Where(k => CanWear(character, slot, k)).Order().ToArray();
    public bool CanDress(uint character, int slot, uint item) => Outfits.Characters.TryGetValue(character, out uint tribe) && Outfits.Slots.Contains(slot) &&
        Slots.TryGetValue(Outfits.Set, out var slots) && slot >= 0 && slot < slots.Length && Wearables.TryGetValue(item, out var wearable) && slots[slot].Contains(wearable[0]) &&
        (wearable.Length == 1 || wearable.AsSpan(1).Contains(tribe));
    public uint[] OutfitTypes(int slot) => Outfits.Slots.Contains(slot) && Slots.TryGetValue(Outfits.Set, out var slots) && slot >= 0 && slot < slots.Length ? slots[slot] : [];
}

public sealed record OutfitCatalog(uint Set, int[] Slots, Dictionary<uint, uint> Characters);
