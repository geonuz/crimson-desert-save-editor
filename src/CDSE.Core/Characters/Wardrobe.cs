using System.Collections.Concurrent;
using CDSE.Core.Archives;
using CDSE.Core.Saves;

namespace CDSE.Core.Characters;

// Who is to be seen and in what. Worn: by slot. Outfit: over the one a character starts the game in.
public sealed record FigureRequest(uint Character, FaceSettings? Face, IReadOnlyDictionary<int, WornItem> Worn, bool Outfit)
{
    public bool LooksLike(FigureRequest other) => Character == other.Character && Outfit == other.Outfit && ReferenceEquals(Face, other.Face) && Worn.Count == other.Worn.Count
        && Worn.All(w => other.Worn.TryGetValue(w.Key, out var item) && item.Item == w.Value.Item && item.Dyes.SequenceEqual(w.Value.Dyes));
}

// Everything of the installed game that dressing a figure takes.
public sealed class Wardrobe
{
    private readonly PrefabPieces prefabs;
    private readonly ConcurrentDictionary<uint, Lazy<CharacterFigure>> figures = [];
    private (uint Character, FaceSettings? Face, FigureMotion Motion)? last;

    public CharacterFiles Files { get; }
    public WearRules Rules { get; }
    public ItemModels Items { get; }
    public WearSlots Slots { get; }
    public DyeParts Dyes { get; }
    public HairShadows Shadows { get; }

    public Wardrobe(string game)
    {
        var tables = new GameFiles(game);
        Files = new(game);
        Rules = new(Files);
        prefabs = new(Files, Rules);
        var (items, slots, dyes) = (Task.Run(() => new ItemModels(tables, prefabs)), Task.Run(() => new WearSlots(tables)), Task.Run(() => new DyeParts(tables)));
        Shadows = new(Files, prefabs);
        (Items, Slots, Dyes) = (items.GetAwaiter().GetResult(), slots.GetAwaiter().GetResult(), dyes.GetAwaiter().GetResult());
    }

    public CharacterFigure Figure(uint character) => figures.GetOrAdd(character, c => new(() => new(c, Files, prefabs, Rules))).Value;

    // Changing clothes does not change how they stand.
    public FigureMotion Motion(uint character, FaceSettings? face)
    {
        if (last is { } known && known.Character == character && ReferenceEquals(known.Face, face)) return known.Motion;
        var motion = Figure(character).Motion(face);
        last = (character, face, motion);
        return motion;
    }

    public DyeChoices DyeChoices(uint character, uint item)
    {
        var pieces = Items.Of(item, Figure(character).Build);
        var layers = pieces.SelectMany(p => Dyes.Of(p.Model, p.Variant).Values).SelectMany(l => l.Slots.Zip(l.Materials, l.Dirt)).Where(l => l.First is not null).ToArray();
        return new(layers.Where(l => l.Third).Select(l => l.First!.Value).ToHashSet(), layers.GroupBy(l => l.First!.Value).ToDictionary(g => g.Key, g => g.First().Second),
            pieces.Any(p => CharacterMaterial.Of(Files, p).Values.Any(m => m.HasEmblem)));
    }

    // Of the materials a dyer offers, by path.
    public Dictionary<string, byte[]> MaterialPictures()
    {
        const string folder = "ui/texture/icon";
        var archive = new GameArchive(Path.Combine(Files.Game, "0012"), (place, _) => place.TrimEnd('/') == folder);
        return Dyes.Pictures.Values.SelectMany(p => p.Values).Distinct().Where(archive.Index.Entries.ContainsKey).ToDictionary(p => p, archive.Extract);
    }

    // Some items have nothing to see, or nothing for this character.
    public bool Shows(uint character, uint item) => Items.Of(item, Figure(character).Build).Count > 0;
}
