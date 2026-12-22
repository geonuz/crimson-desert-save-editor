using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace CDSE.App;

/// <summary>
/// The CHANGELOG markdown the release notes are written in: headings, "- " bullets and paragraphs, with **bold** and
/// `code` inside them. A line that starts none of these continues the one before, so wrapped bullets read as one.
/// </summary>
public static partial class ReleaseNotes
{
    [GeneratedRegex(@"^#{1,6}\s+(.*)$")]
    private static partial Regex HeadingLine();
    [GeneratedRegex(@"^[-*]\s+(.*)$")]
    private static partial Regex BulletLine();
    [GeneratedRegex(@"\*\*(.+?)\*\*|`([^`]+)`")]
    private static partial Regex BoldOrCode();

    public enum Kind { Heading, Bullet, Paragraph }
    public sealed record Block(Kind Kind, string Text);

    public static List<Block> Parse(string markdown)
    {
        List<Block> blocks = [];
        bool open = false;
        foreach (string raw in markdown.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) { open = false; continue; }
            if (HeadingLine().Match(line) is { Success: true } heading) { blocks.Add(new(Kind.Heading, heading.Groups[1].Value)); open = false; }
            else if (BulletLine().Match(line) is { Success: true } bullet) { blocks.Add(new(Kind.Bullet, bullet.Groups[1].Value)); open = true; }
            else if (open) blocks[^1] = blocks[^1] with { Text = blocks[^1].Text + " " + line };
            else { blocks.Add(new(Kind.Paragraph, line)); open = true; }
        }
        return blocks;
    }

    /// <summary>Splits text into plain, bold (**) and code (`) pieces; an unclosed mark stays as text.</summary>
    public static IEnumerable<(string Text, bool Bold, bool Code)> Spans(string text)
    {
        int at = 0;
        foreach (Match mark in BoldOrCode().Matches(text))
        {
            if (mark.Index > at) yield return (text[at..mark.Index], false, false);
            yield return mark.Groups[1].Success ? (mark.Groups[1].Value, true, false) : (mark.Groups[2].Value, false, true);
            at = mark.Index + mark.Length;
        }
        if (at < text.Length) yield return (text[at..], false, false);
    }

    public static FrameworkElement View(string markdown)
    {
        var view = new StackPanel();
        foreach (var block in Parse(markdown))
        {
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
            foreach (var (piece, bold, code) in Spans(block.Text))
            {
                var run = new Run(piece);
                if (bold) run.FontWeight = FontWeights.SemiBold;
                if (code) { run.FontFamily = new("Consolas"); run.SetResourceReference(TextElement.BackgroundProperty, "input_bg"); }
                text.Inlines.Add(run);
            }
            switch (block.Kind)
            {
                case Kind.Heading:
                    text.FontWeight = FontWeights.Bold; text.SetResourceReference(TextBlock.ForegroundProperty, "accent");
                    text.Margin = new(0, view.Children.Count == 0 ? 0 : 14, 0, 6);
                    view.Children.Add(text);
                    break;
                case Kind.Bullet:
                    var row = new DockPanel { Margin = new(4, 0, 0, 6) };
                    var dot = new TextBlock { Text = "•", Width = 14 }; dot.SetResourceReference(TextBlock.ForegroundProperty, "accent");
                    DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot); row.Children.Add(text);
                    view.Children.Add(row);
                    break;
                default:
                    text.Margin = new(0, 0, 0, 8);
                    view.Children.Add(text);
                    break;
            }
        }
        return view;
    }
}
