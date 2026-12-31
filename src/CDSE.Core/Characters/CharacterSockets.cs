using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace CDSE.Core.Characters;

// Where things hang (.sockets.xml): a bone and a place in its frame, for row vectors.
public static partial class CharacterSockets
{
    [GeneratedRegex(@"<SocketList\b.*?</SocketList>", RegexOptions.Singleline)] private static partial Regex Lists();
    [GeneratedRegex(@"<Socket\s([^>]*?)/?>")] private static partial Regex Socket();
    [GeneratedRegex(@"<PartInOutSocket ([^>]*?)/?>")] private static partial Regex Carried();

    public static Dictionary<string, (string Bone, Matrix4x4 Place)> Parse(byte[] data)
    {
        string text = GameXml.Text(data), lists = string.Concat(Lists().Matches(text).Select(m => m.Value));
        var result = new Dictionary<string, (string, Matrix4x4)>(StringComparer.Ordinal);
        foreach (Match match in Socket().Matches(lists.Length > 0 ? lists : text))
        {
            var socket = GameXml.Attributes(match.Groups[1].Value);
            float[] turn = Numbers(socket.GetValueOrDefault("Rotation", "0 0 0 1"), 4), move = Numbers(socket.GetValueOrDefault("Translation", "0 0 0"), 3);
            var rotation = new Quaternion(turn[0], turn[1], turn[2], turn[3]);
            // Some leave their turn empty.
            var place = Matrix4x4.CreateFromQuaternion(rotation.LengthSquared() > 0 ? Quaternion.Normalize(rotation) : Quaternion.Identity);
            place.Translation = new(move[0], move[1], move[2]);
            result.TryAdd(socket["Name"], (socket.GetValueOrDefault("Parent", ""), place));
        }
        return result;
    }

    // By place of a weapon: the socket of the body it is carried at and the one of its own that goes there, and whether it shows only in the hand.
    public static Dictionary<string, (string? Socket, string? Own, bool HandOnly)> ParseCarried(byte[] data)
    {
        var result = new Dictionary<string, (string?, string?, bool)>(StringComparer.Ordinal);
        foreach (Match match in Carried().Matches(GameXml.Text(data)))
        {
            var part = GameXml.Attributes(match.Groups[1].Value);
            string name = part["PartName"];
            result.TryAdd(name.StartsWith("CD_", StringComparison.Ordinal) ? name[3..] : name,
                (part.GetValueOrDefault("InSocketBone"), part.GetValueOrDefault("InChildSocketBone"), part.GetValueOrDefault("Visible") == "Out"));
        }
        return result;
    }

    private static float[] Numbers(string text, int count)
    {
        string[] words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length == count ? [.. words.Select(w => float.Parse(w, CultureInfo.InvariantCulture))] : throw new InvalidDataException("Invalid socket.");
    }
}
