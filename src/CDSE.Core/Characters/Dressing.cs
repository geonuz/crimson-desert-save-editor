using System.Numerics;
using CDSE.Core.Saves;

namespace CDSE.Core.Characters;

public sealed record WornItem(uint Item, IReadOnlyList<DyePart> Dyes);

// Place: where it goes on the figure. Slot: of the item it belongs to; null for the body, below zero for the outfit a character starts in.
public sealed record PlacedPiece(string Place, Piece Piece, int? Slot, IReadOnlyList<DyePart> Dyes);

// Puts the pieces of a figure together.
public static class Dressing
{
    private const string Second = "2";
    private const float WidestLift = 0.2f, BesideTheBack = 0.012f;

    // Pieces that others hide are left out.
    public static IReadOnlyList<PlacedPiece> Put(CharacterFigure figure, FigureRequest request, ItemModels items, WearRules rules)
        => Put(figure.BodyWith(request.Face), request.Outfit ? figure.Outfit : new Dictionary<string, Piece>(), request.Worn.ToDictionary(w => w.Key, w => (items.Of(w.Value.Item, figure.Build), w.Value.Dyes)), rules.Hides);

    internal static IReadOnlyList<PlacedPiece> Put(IReadOnlyDictionary<string, Piece> body, IReadOnlyDictionary<string, Piece> outfit,
        IReadOnlyDictionary<int, (IReadOnlyList<Piece> Pieces, IReadOnlyList<DyePart> Dyes)> worn, IReadOnlyDictionary<string, IReadOnlySet<string>> hides)
    {
        // An outfit is none of the body, so that it can hide some of it.
        const int startingOutfit = -1;
        var placed = new OrderedDictionary<string, PlacedPiece>(StringComparer.Ordinal);
        void Place(string place, Piece piece, int? slot, IReadOnlyList<DyePart> dyes) => placed[place] = new(place, piece, slot, dyes);
        foreach (var (place, piece) in body) Place(place, piece, null, []);
        foreach (var (place, piece) in outfit) Place(place, piece, startingOutfit, []);
        foreach (int slot in WearSlots.Shown)
            if (worn.TryGetValue(slot, out var item))
                foreach (var piece in item.Pieces) Place(slot == WearSlots.OffHand && placed.ContainsKey(piece.Name) ? piece.Name + Second : piece.Name, piece, slot, item.Dyes);
        var hidden = placed.Values.SelectMany(p => hides.TryGetValue(p.Piece.Ending, out var places) ? places.Where(n => placed.TryGetValue(n, out var other) && other.Slot != p.Slot) : []).ToHashSet();
        return [.. placed.Values.Where(p => !hidden.Contains(p.Place))];
    }

    // Where something that does not follow the bones is carried: the socket of the body, and what brings the model there. null: it is not to be seen.
    public static (string Socket, Matrix4x4 Child)? Carried(PlacedPiece piece, IReadOnlyDictionary<string, (string? Socket, string? Own, bool HandOnly)> rules, IReadOnlyDictionary<string, Matrix4x4> sockets)
    {
        const string quiver = "MainWeapon_Quiver";
        string place = piece.Place.StartsWith(quiver, StringComparison.Ordinal) ? quiver : piece.Slot == WearSlots.OffHand && piece.Place.EndsWith(Second, StringComparison.Ordinal) ? piece.Place[..^Second.Length] : piece.Place;
        if (!rules.TryGetValue(place, out var rule) || rule.Socket is not { } socket || socket.TrimStart('L', 'R').StartsWith("Hand", StringComparison.Ordinal)) return null;
        return (socket, rule.Own is { } own && sockets.TryGetValue(own, out var child) ? child : Matrix4x4.Identity);
    }

    // By tag: how far in front a piece is drawn, in metres: its own amount on top of the farthest of those it presses on. Tags that press on
    // each other in a circle have no order, and then none is drawn in front.
    public static IReadOnlyDictionary<string, float> Leads(IEnumerable<string> tags, WearRules rules) => Leads([.. tags.Distinct()], rules.Presses, rules.Leads);

    internal static IReadOnlyDictionary<string, float> Leads(string[] tags, IReadOnlyDictionary<string, IReadOnlySet<string>> presses, IReadOnlyDictionary<string, float> own)
    {
        var leads = new Dictionary<string, float>(StringComparer.Ordinal);
        var open = new HashSet<string>(StringComparer.Ordinal);
        bool Visit(string tag)
        {
            if (leads.ContainsKey(tag)) return true;
            if (!open.Add(tag)) return false;
            float most = 0;
            foreach (string below in tags.Where(t => presses.TryGetValue(tag, out var pressed) && pressed.Contains(t)))
            {
                if (!Visit(below)) return false;
                most = MathF.Max(most, leads[below]);
            }
            leads[tag] = own.GetValueOrDefault(tag) + most;
            return true;
        }
        return tags.All(Visit) ? leads : tags.ToDictionary(t => t, _ => 0f);
    }

    // How far the clothes stand out from the back, for what is carried on them.
    public static float BackLift(Vector3 back, Vector3 outward, WornModel body, IEnumerable<WornModel> clothes)
    {
        float Farthest(WornModel model)
        {
            float farthest = 0;
            foreach (var vertex in model.Vertices)
            {
                var from = vertex.Position - back;
                float along = Vector3.Dot(from, outward);
                if (along > farthest && from.LengthSquared() - along * along < BesideTheBack) farthest = along;
            }
            return farthest;
        }
        return Math.Clamp(clothes.Select(Farthest).DefaultIfEmpty().Max() - Farthest(body), 0, WidestLift);
    }
}
