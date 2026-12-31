using System.IO;
using CDSE.Core.Characters;
using CDSE.Core.Saves;

namespace CDSE.App;

// Own: as in the save. Now: as it is to be seen. Changed: tried on or taken off here.
public sealed record LookSlot(int Slot, WornItem? Own, WornItem? Now, bool Changed);

// Trying clothes on never touches the save.
public partial class MainViewModel
{
    // In the order of skills.character.*.
    public static IReadOnlyList<uint> LookCharacters { get; } = [Playable.Kliff, Playable.Oongka, Playable.Damiane];

    // By character, by slot; null for something taken off.
    private readonly Dictionary<uint, Dictionary<int, WornItem?>> tried = LookCharacters.ToDictionary(c => c, _ => new Dictionary<int, WornItem?>());
    private Dictionary<uint, FaceSettings>? faces;
    private SaveDocument? triedOn;
    // The page that shows it keeps it; it is too large to stay for good.
    private (string Folder, WeakReference<Task<Wardrobe>> Opening)? wardrobe;

    public bool IsLook => CurrentPage == AppPage.Look;
    public bool HasGame => gameFolder.Length > 0;
    public uint LookCharacter { get; set; } = Playable.Kliff;

    public Task<Wardrobe> OpenWardrobeAsync()
    {
        string folder = gameFolder;
        if (wardrobe is var (known, opening) && known == folder && opening.TryGetTarget(out var open) && !open.IsFaulted) return open;
        var next = Task.Run(() => new Wardrobe(folder));
        wardrobe = (folder, new(next));
        return next;
    }

    private Dictionary<int, WornItem?> Tried(uint character)
    {
        if (triedOn != document || faces is null)
        {
            foreach (var changes in tried.Values) changes.Clear();
            triedOn = document;
            try { faces = document?.ReadFaces() ?? []; }
            catch (InvalidDataException error) { Status = ErrorCodes.Describe(error); faces = []; }
        }
        return tried[character];
    }

    private static uint? WornBy(InventoryItem item) => item.Source == ItemSource.Equipment ? Playable.Kliff
        : item is { Source: ItemSource.Mercenary, OwnerSlot: "equipped" } ? item.OwnerCharacter : null;

    // slots: those the character has.
    public LookSlot[] LookSlots(IEnumerable<int> slots)
    {
        var changes = Tried(LookCharacter);
        var dyes = DyesByItem();
        var own = new Dictionary<int, WornItem>();
        foreach (var item in document?.Items ?? [])
            if (WornBy(item) == LookCharacter) own[item.Slot] = new(item.Key, dyes.GetValueOrDefault((item.Number, item.Key)) ?? []);
        return [.. slots.Select(slot => (Slot: slot, Own: own.GetValueOrDefault(slot)))
            .Select(s => new LookSlot(s.Slot, s.Own, changes.TryGetValue(s.Slot, out var item) ? item : s.Own, changes.ContainsKey(s.Slot)))];
    }

    // Who wears nothing in the save is seen as the game starts, unless undressed here.
    public FigureRequest LookOf(LookSlot[] slots) => new(LookCharacter, faces?.GetValueOrDefault(LookCharacter), slots.Where(s => s.Now is not null).ToDictionary(s => s.Slot, s => s.Now!),
        slots.All(s => s.Own is null) && !Tried(LookCharacter).ContainsValue(null));

    public void TryOn(int slot, WornItem item) => Tried(LookCharacter)[slot] = item;
    public void TakeOff(LookSlot slot)
    {
        if (slot.Own is null) Tried(LookCharacter).Remove(slot.Slot);
        else Tried(LookCharacter)[slot.Slot] = null;
    }
    public void TakeOffAll(LookSlot[] slots) { foreach (var slot in slots) Tried(LookCharacter)[slot.Slot] = null; }
    public void ResetLook(int? slot = null)
    {
        if (slot is int one) Tried(LookCharacter).Remove(one);
        else Tried(LookCharacter).Clear();
    }

    public ILookup<uint, InventoryItem> LookSources() => (document?.Items ?? []).Where(i => i.Source != ItemSource.Vendor).OrderBy(i => WornBy(i) is null).ToLookup(i => i.Key);

    // Opens the page with this item on whoever can wear it, preferably who does. false: nobody can.
    public async Task<bool> ShowLookAsync(InventoryItem item, DyePart[] dyes)
    {
        var current = document;
        var opened = await OpenWardrobeAsync();
        uint? owner = WornBy(item);
        uint[] people = [.. new[] { owner ?? 0, LookCharacter }.Concat(LookCharacters).Where(LookCharacters.Contains).Distinct()];
        var fitting = people.SelectMany(c => opened.Slots.Of(c).Where(s => opened.Slots.Fits(c, s, item.Key)).OrderBy(s => c != owner || s != item.Slot).Select(s => (Character: c, Slot: s))).ToArray();
        var found = await Task.Run(() => fitting.Where(f => opened.Shows(f.Character, item.Key)).Take(1).ToArray());
        if (current != document) return true;
        if (found is not [var (character, slot)]) return false;
        LookCharacter = character;
        if (character == owner && slot == item.Slot) ResetLook(slot);
        else TryOn(slot, new(item.Key, dyes));
        CurrentPage = AppPage.Look;
        return true;
    }
}
