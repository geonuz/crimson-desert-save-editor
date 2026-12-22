using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CDSE.App;

internal static partial class RichTextBlock
{
    [GeneratedRegex(@"<h[1-6][^>]*>(.*?)</h[1-6]>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Heading();
    [GeneratedRegex(@"</?(?:ul|ol|li)[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ListTag();
    [GeneratedRegex(@"</?p[^>]*>|<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ParagraphOrBreak();
    [GeneratedRegex(@"(</?(?:b|strong)>|\*\*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BoldMark();
    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    public static TextBlock Create(string source)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Padding = new(16), LineHeight = 25 };
        // Help is bundled HTML; render its text and emphasis without hosting a browser.
        // A heading gets one blank line above it and none below, so it stays with its list.
        source = Heading().Replace(source, "\n\n<b>$1</b>");
        source = ListTag().Replace(source, m => m.Value.StartsWith("<li", StringComparison.OrdinalIgnoreCase) ? "\n• " : "");
        source = ParagraphOrBreak().Replace(source, "\n").Trim('\n');
        bool bold = false;
        foreach (string part in BoldMark().Split(source))
        {
            if (BoldMark().IsMatch(part)) { bold = !bold; continue; }
            var run = new Run(WebUtility.HtmlDecode(Tag().Replace(part, ""))) { FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            text.Inlines.Add(run);
        }
        return text;
    }
}
