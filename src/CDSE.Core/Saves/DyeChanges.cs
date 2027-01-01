namespace CDSE.Core.Saves;

// Changing the dyes of an item that is not in a save yet. A part without anything set has no entry.
public static class DyeChanges
{
    public static DyePart[] Change(this IReadOnlyList<DyePart> dyes, IEnumerable<int> parts, Func<DyePart, DyePart> change)
    {
        // The emblem belongs to the item, so the game says it with every part.
        bool hidden = dyes.Any(d => d.HideSymbol);
        var all = dyes.ToDictionary(d => d.Part);
        foreach (int part in parts) all[part] = change(all.GetValueOrDefault(part) ?? new(part, false, 0, 0, 0, 0, 0, null, hidden));
        return [.. all.Values.Where(d => d != new DyePart(d.Part, false, 0, 0, 0, 0, 0, null, false)).OrderBy(d => d.Part)];
    }
    // The game asks how well a part is repaired, 0 to 100, and saves how much of its dirt shows, 127 to 0. Without a say all of it does.
    public const int FullyRepaired = 100;
    public static int RepairLevel(this DyePart? part) => part?.Grime is { } dirt ? FullyRepaired - (int)Math.Round(dirt * (double)FullyRepaired / sbyte.MaxValue) : 0;
    public static byte Dirt(int repairLevel) => (byte)Math.Round((FullyRepaired - repairLevel) * (double)sbyte.MaxValue / FullyRepaired);
    public static bool SameAs(this IReadOnlyList<DyePart> dyes, IReadOnlyList<DyePart> others) => dyes.OrderBy(d => d.Part).SequenceEqual(others.OrderBy(d => d.Part));
}
