using System.IO;
using CDSE.Core.Characters;
using CDSE.Core.Saves;

namespace CDSE.App;

// Own: as in the save. Now: what is tried on instead, or the same. Hidden: only from view.
public sealed record DressingSlot(int Slot, WornItem? Own, WornItem? Now, bool Hidden)
{
    public bool Changed => Own?.Item != Now?.Item || Own is not null && Now is not null && !Own.Dyes.SameAs(Now.Dyes);
}

// Trying clothes on does not touch the save.
public partial class MainViewModel
{
    // In the order of skills.character.*.
    public static IReadOnlyList<uint> DressingCharacters { get; } = [Playable.Kliff, Playable.Oongka, Playable.Damiane];

    // By character, by slot; null for something taken off.
    private readonly Dictionary<uint, Dictionary<int, WornItem?>> tried = DressingCharacters.ToDictionary(c => c, _ => new Dictionary<int, WornItem?>());
    // What was tried before and, after going back, what comes again.
    private readonly Dictionary<uint, (Stack<Dictionary<int, WornItem?>> Past, Stack<Dictionary<int, WornItem?>> Coming)> steps = DressingCharacters.ToDictionary(c => c, _ => (new Stack<Dictionary<int, WornItem?>>(), new Stack<Dictionary<int, WornItem?>>()));
    private readonly Dictionary<uint, HashSet<int>> hidden = DressingCharacters.ToDictionary(c => c, _ => new HashSet<int>());
    private Dictionary<uint, FaceSettings>? faces;
    private SaveDocument? triedOn;
    // The page that shows it keeps it; it is too large to stay for good.
    private (string Folder, WeakReference<Task<Wardrobe>> Opening)? wardrobe;

    public bool IsDressingRoom => CurrentPage == AppPage.DressingRoom;
    public bool HasGame => gameFolder.Length > 0;
    public uint DressingCharacter { get; set; } = Playable.Kliff;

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
            foreach (var slots in hidden.Values) slots.Clear();
            foreach (var (past, coming) in steps.Values) { past.Clear(); coming.Clear(); }
            triedOn = document;
            try { faces = document?.ReadFaces() ?? []; }
            catch (InvalidDataException error) { Status = ErrorCodes.Describe(error); faces = []; }
        }
        return tried[character];
    }

    private static uint? WornBy(InventoryItem item) => item.Source == ItemSource.Equipment ? Playable.Kliff
        : item is { Source: ItemSource.Mercenary, OwnerSlot: "equipped" } ? item.OwnerCharacter : null;

    // slots: those the character has.
    public DressingSlot[] DressingSlots(IEnumerable<int> slots)
    {
        var changes = Tried(DressingCharacter);
        var dyes = DyesByItem();
        var own = Worn().ToDictionary(w => w.Key, w => new WornItem(w.Value.Key, dyes.GetValueOrDefault((w.Value.Number, w.Value.Key)) ?? []));
        return [.. slots.Select(slot => (Slot: slot, Own: own.GetValueOrDefault(slot)))
            .Select(s => new DressingSlot(s.Slot, s.Own, changes.TryGetValue(s.Slot, out var item) ? item : s.Own, hidden[DressingCharacter].Contains(s.Slot)))];
    }
    private Dictionary<int, InventoryItem> Worn()
    {
        var worn = new Dictionary<int, InventoryItem>();
        foreach (var item in document?.Items ?? []) if (WornBy(item) == DressingCharacter) worn[item.Slot] = item;
        return worn;
    }

    // Who wears nothing in the save is seen as the game starts, unless undressed here.
    public FigureRequest FigureOf(DressingSlot[] slots) => new(DressingCharacter, faces?.GetValueOrDefault(DressingCharacter), slots.Where(s => s is { Now: not null, Hidden: false }).ToDictionary(s => s.Slot, s => s.Now!),
        slots.All(s => s.Own is null) && !Tried(DressingCharacter).ContainsValue(null));

    // One step to go back from.
    private void Dress(Action<Dictionary<int, WornItem?>> change)
    {
        var now = Tried(DressingCharacter);
        var before = new Dictionary<int, WornItem?>(now);
        change(now);
        if (now.Count == before.Count && now.All(n => before.TryGetValue(n.Key, out var item) && item == n.Value)) return;
        var (past, coming) = steps[DressingCharacter];
        past.Push(before); coming.Clear();
    }
    private void Step(Stack<Dictionary<int, WornItem?>> from, Stack<Dictionary<int, WornItem?>> to)
    {
        if (!from.TryPop(out var next)) return;
        to.Push(Tried(DressingCharacter));
        tried[DressingCharacter] = next;
    }
    public bool CanUndoClothes => steps[DressingCharacter].Past.Count > 0;
    public bool CanRedoClothes => steps[DressingCharacter].Coming.Count > 0;
    public void UndoClothes() => Step(steps[DressingCharacter].Past, steps[DressingCharacter].Coming);
    public void RedoClothes() => Step(steps[DressingCharacter].Coming, steps[DressingCharacter].Past);

    public void TryOn(int slot, WornItem item) => TryOn([(slot, item)]);
    public void TryOn(IEnumerable<(int Slot, WornItem Item)> items) => Dress(now => { foreach (var (slot, item) in items) now[slot] = item; });
    public void TakeOff(DressingSlot slot) => Dress(now => { if (slot.Own is null) now.Remove(slot.Slot); else now[slot.Slot] = null; });
    public void TakeOffAll(DressingSlot[] slots) => Dress(now => { foreach (var slot in slots) now[slot.Slot] = null; });
    public void ResetClothes(int? slot = null)
    {
        if (slot is null) hidden[DressingCharacter].Clear();
        Dress(now => { if (slot is int one) now.Remove(one); else now.Clear(); });
    }
    public bool CanResetClothes => Tried(DressingCharacter).Count > 0 || hidden[DressingCharacter].Count > 0;
    public void Hide(int slot) { if (!hidden[DressingCharacter].Remove(slot)) hidden[DressingCharacter].Add(slot); }

    // What is tried on and the save does not have like that. Own: for those that differ from what is worn only in dye, the worn item.
    public (DyeEntry[] Entries, Dictionary<DyeEntry, InventoryItem> Own, int Had) DressingChanges(DressingSlot[] slots)
    {
        var (worn, dyes) = (Worn(), DyesByItem());
        var own = new Dictionary<DyeEntry, InventoryItem>(ReferenceEqualityComparer.Instance);
        var entries = new List<DyeEntry>();
        var changed = slots.Where(s => s is { Changed: true, Now: not null }).ToArray();
        var unused = DyeCandidates().Where(i => !worn.Values.Any(w => (w.Number, w.Key) == (i.Number, i.Key))).ToList();
        foreach (var slot in changed)
        {
            var item = slot.Now!;
            bool same = slot.Own?.Item == item.Item;
            if (!same && unused.Find(i => i.Key == item.Item && (dyes.GetValueOrDefault((i.Number, i.Key)) ?? []).SameAs(item.Dyes)) is { } had) { unused.Remove(had); continue; }
            var entry = new DyeEntry(item.Item, ItemCatalog.Shared.Name(item.Item), [.. item.Dyes]);
            entries.Add(entry);
            if (same) own[entry] = worn[slot.Slot];
        }
        return ([.. entries], own, changed.Length - entries.Count);
    }

    public ILookup<uint, InventoryItem> OwnedItems() => (document?.Items ?? []).Where(i => i.Source != ItemSource.Vendor).OrderBy(i => WornBy(i) is null).ToLookup(i => i.Key);

    // Opens the page with this item on whoever can wear it, preferably who does. false: nobody can.
    public async Task<bool> ShowInDressingRoomAsync(InventoryItem item, DyePart[] dyes)
    {
        var current = document;
        var opened = await OpenWardrobeAsync();
        uint? owner = WornBy(item);
        uint[] people = [.. new[] { owner ?? 0, DressingCharacter }.Concat(DressingCharacters).Where(DressingCharacters.Contains).Distinct()];
        var fitting = people.SelectMany(c => opened.Slots.Of(c).Where(s => opened.Slots.Fits(c, s, item.Key)).OrderBy(s => c != owner || s != item.Slot).Select(s => (Character: c, Slot: s))).ToArray();
        var found = await Task.Run(() => fitting.Where(f => opened.Shows(f.Character, item.Key)).Take(1).ToArray());
        if (current != document) return true;
        if (found is not [var (character, slot)]) return false;
        DressingCharacter = character;
        if (character == owner && slot == item.Slot) ResetClothes(slot);
        else TryOn(slot, new(item.Key, dyes));
        CurrentPage = AppPage.DressingRoom;
        return true;
    }
}
