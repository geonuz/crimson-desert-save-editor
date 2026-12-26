using System.Globalization;
using System.Text.Json.Nodes;

namespace CDSE.Core.Saves;

/// <summary>Variable and Knowledge are what activating the plot sets in the game, 0 for plots the editor does not activate.</summary>
public sealed record HousingPlotInfo(uint Key, string Region, int Number, bool Kliff, string Name = "", uint Variable = 0, uint Knowledge = 0)
{
    public static readonly HousingPlotInfo[] All =
    [
        new(1000257, "Her", 0, true), new(1000258, "Kwe", 0, true),
        Site(1000463, "Her", 1, 1006843), Site(1000464, "Her", 2, 1006844), Site(1000465, "Her", 3, 1006845),
        Site(1000466, "Dem", 1, 1006850), Site(1000467, "Dem", 2, 1006851), Site(1000468, "Dem", 3, 1006852),
        Site(1000469, "Del", 1, 1006853), Site(1000470, "Del", 2, 1006854), Site(1000471, "Del", 3, 1006855),
        Site(1000472, "Cal", 1, 1006846), Site(1000473, "Cal", 2, 1006847),
        Site(1000474, "Kwe", 1, 1006848), Site(1000475, "Kwe", 2, 1006849),
        Site(1000476, "Crim", 1, 1006856), Site(1000477, "Crim", 2, 1006857),
        new(1000485, "", 0, false, "Pragma"), new(1000486, "", 0, false, "Estra"),
    ];
    // House_Construction_* runs 1000095..1000109 in plot order.
    private static HousingPlotInfo Site(uint key, string region, int number, uint knowledge) => new(key, region, number, false, "", key - 1000463 + 1000095, knowledge);
    public static HousingPlotInfo Find(uint key) => All.FirstOrDefault(p => p.Key == key) ?? new(key, "", 0, false, key.ToString(CultureInfo.InvariantCulture));
    public uint NameKnowledge => Knowledge != 0 ? Knowledge : Key switch { 1000485 => 1006364u, 1000486 => 1006405u, _ => 0u };
}

public enum HouseKind { None, Small, Medium, Large, Free }

/// <summary>Decorations are the part rows with placement 0, counted within Parts. Newer are parts the rotation does not know.</summary>
public sealed record HouseCounts(int Parts, int Fences, int Roofs, int Stairs, int CurvedWalls, int Holes, int Rooms, int PathTiles, int Decorations = 0, int Newer = 0, int Moldings = 0)
{
    public int Total => Parts + Fences + Roofs + Stairs + CurvedWalls + Holes + Rooms + PathTiles;
    public int Structures => Parts - Decorations + Fences + Roofs + Stairs + CurvedWalls + Moldings;
    /// <summary>The game's placed count: path tiles, rooms and hole anchors are not counted.</summary>
    public int Placed => Structures + Decorations;
    public const int PlacedLimit = 1500;
    public bool OverLimit => Placed > PlacedLimit;
}

/// <summary>Held are the placed pieces an import refuses to remove: all but those placed from the furniture catalog.</summary>
public sealed record HousingPlot(HousingPlotInfo Info, bool Owned, ushort? HouseKey, bool FreeBuild, HouseCounts Counts, int Placed = 0, int Held = 0)
{
    public (ushort Tab, int Count)[] Tabs { get; init; } = [];
    public bool Equals(HousingPlot? other) => other is not null && (Info, Owned, HouseKey, FreeBuild, Counts, Placed, Held) == (other.Info, other.Owned, other.HouseKey, other.FreeBuild, other.Counts, other.Placed, other.Held) &&
        Tabs.SequenceEqual(other.Tabs);
    public override int GetHashCode() => HashCode.Combine(Info, Owned, HouseKey, FreeBuild, Counts, Placed, Held);
    public const ushort FreeHouse = 16971;
    public uint Key => Info.Key;
    public bool Active => Owned || FreeBuild;
    public bool CanActivate => !Active && Info.Variable != 0;
    public bool CanImport => FreeBuild || (Owned && Held == 0);
    public HouseKind Kind => FreeBuild || HouseKey == FreeHouse ? HouseKind.Free : HouseKey switch
    {
        16967 => HouseKind.Small, 16968 => HouseKind.Medium, 16969 or 16970 => HouseKind.Large, _ => HouseKind.None,
    };
}

/// <summary>House holds the plot row's lists by field name, in the plot's own frame; every object names its type in "$type".</summary>
public sealed record HouseLayout(JsonObject House, uint? SourcePlot, string? GameVersion, string Source, IReadOnlyList<ParcType>? Types = null, HouseLeftOut? LeftOut = null)
{
    public HouseCounts Counts => SaveDocument.CountHouse(House);
    public int BeyondBox => SaveDocument.CountBeyondBox(House);
}

public sealed record HouseLeftOut(int CurvedWalls, bool Holes)
{
    public bool Any => CurvedWalls > 0 || Holes;
}
