using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CDSE.Core.Characters;

// The game's XML has several top elements, and in its descriptors elements closed by "</>", which only patterns can read.
internal static partial class GameXml
{
    [GeneratedRegex(@"<\?xml[^>]*\?>")] private static partial Regex Declaration();
    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)] private static partial Regex Comment();
    [GeneratedRegex(@"(\w+)=""([^""]*)""")] private static partial Regex Attribute();

    public static string Text(byte[] data) => Comment().Replace(Encoding.UTF8.GetString(data).TrimStart('\uFEFF'), "");
    public static XElement Parse(byte[] data)
    {
        try { return XElement.Parse($"<root>{Declaration().Replace(Text(data), "")}</root>"); }
        catch (XmlException e) { throw new InvalidDataException("Invalid game XML.", e); }
    }
    public static Dictionary<string, string> Attributes(string tag)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match m in Attribute().Matches(tag)) result[m.Groups[1].Value] = m.Groups[2].Value;
        return result;
    }
}
