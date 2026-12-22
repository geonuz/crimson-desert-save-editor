using System.Text.Json;
using CDSE.Core.Saves;

namespace CDSE.Core.Catalogs;

public static class ItemRules
{
    private sealed record Catalog(Rule[] Items);
    internal sealed record Rule(uint ItemKey, int SocketLimit, ulong MaxStack, uint GearTag = 0, uint[]? GearTags = null, bool Addable = false);
    private sealed record Limits(Dictionary<uint, int> Sockets, Dictionary<uint, ulong> Stacks, Dictionary<uint, int> Enchants,
        Dictionary<uint, uint> GearTags, Dictionary<uint, uint[]> EquipTags, HashSet<uint> Addable);
    private static readonly Lazy<HashSet<uint>> CollectionBox = new(() => CollectionCatalog.Shared.Items.Select(i => i.Key).ToHashSet());
    // Read on first use: startup loads the synced cache, and parsing the shipped catalog first would be wasted.
    private static volatile Limits? loaded;
    private static Limits Rules => loaded ?? LoadShipped();
    private static Limits LoadShipped()
    {
        var shipped = Shipped();
        return Interlocked.CompareExchange(ref loaded, shipped, null) ?? shipped;
    }

    public static int Sockets(uint key) => Rules.Sockets.GetValueOrDefault(key);
    public static ulong Stack(uint key) => Rules.Stacks.GetValueOrDefault(key);
    public static bool Fits(uint equipment, uint gear) => !Rules.EquipTags.TryGetValue(equipment, out var tags) ||
        !Rules.GearTags.TryGetValue(gear, out uint tag) || tags.Contains(tag);
    public static bool CanAdd(uint key) => Rules.Addable.Contains(key) && !CollectionBox.Value.Contains(key) && !(DlcContent.Hidden && DlcContent.Shared.Items.Contains(key));
    internal static int Enchant(uint key) => Rules.Enchants.GetValueOrDefault(key, -1);

    internal static Rule[] ReadItems(Stream stream)
    {
        var items = JsonSerializer.Deserialize<Catalog>(stream, Embedded.Options)?.Items ?? throw new InvalidDataException("Missing item limits.");
        if (items.Any(i => i is null || i.ItemKey == 0 || i.SocketLimit is < 0 or > 5)) throw new InvalidDataException("Invalid socket limits.");
        if (items.Select(i => i.ItemKey).Distinct().Count() != items.Length) throw new InvalidDataException("Duplicate item limits.");
        return items;
    }

    private static Limits Read(Stream items, Stream enchantLimits)
    {
        var rules = ReadItems(items);
        var enchants = JsonSerializer.Deserialize<Dictionary<uint, int>>(enchantLimits) ?? throw new InvalidDataException("Invalid enchant limits.");
        if (enchants.Any(p => p.Key == 0 || p.Value is < 0 or > 10)) throw new InvalidDataException("Invalid enchant limits.");
        return new(rules.ToDictionary(i => i.ItemKey, i => i.SocketLimit), rules.ToDictionary(i => i.ItemKey, i => i.MaxStack), enchants,
            rules.Where(i => i.GearTag != 0).ToDictionary(i => i.ItemKey, i => i.GearTag),
            rules.Where(i => i.GearTags is not null).ToDictionary(i => i.ItemKey, i => i.GearTags!),
            rules.Where(i => i.Addable).Select(i => i.ItemKey).ToHashSet());
    }

    private static Limits Shipped()
    {
        using var items = Embedded.Open("ItemCatalog.json");
        using var enchants = Embedded.Open("MaxEnchant.json");
        return Read(items, enchants);
    }

    public static void Reset() => loaded = null;
    public static void LoadCache(string root)
    {
        using var items = File.OpenRead(Path.Combine(root, "data/item_names.json"));
        using var enchants = File.OpenRead(Path.Combine(root, "data/max_enchant_map.json"));
        loaded = Read(items, enchants);
    }
}
