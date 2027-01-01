using GroveGames.Canopy.App.Chats;

namespace GroveGames.Canopy.App.Tests.Chats;

public sealed class MarkdownParserTests
{
    private static string Describe(string text)
    {
        var blocks = new List<MarkdownBlock>();
        MarkdownParser.Parse(text, blocks);
        return string.Join(" / ", blocks.Select(b => $"{b.Kind}:{(b.Marker.Length > 0 ? $"{b.Indent}{b.Marker}|" : string.Empty)}{b.Text}"));
    }

    [Theory]
    [InlineData("a\nb\n\nc", "Paragraph:a\nb / Paragraph:c")]
    [InlineData("## Title\ntext", "Heading:Title / Paragraph:text")]
    [InlineData("- a\n- b", "ListItem:0•|a / ListItem:0•|b")]
    [InlineData("1. a\n   - b\n     goes on", "ListItem:01.|a / ListItem:3•|b\ngoes on")]
    [InlineData("1. a\n2. b", "ListItem:01.|a / ListItem:02.|b")]
    [InlineData("`★ Insight ─────────────`\n- a\n`──────────`\nb", "Rule:★ Insight / ListItem:0•|a / Rule: / Paragraph:b")]
    [InlineData("a\n\n---\n\n***\n**b**", "Paragraph:a / Rule: / Rule: / Paragraph:**b**")]
    [InlineData("a — b ──", "Paragraph:a — b ──")]
    [InlineData("x\n```cs\nvar a = 1;\n\n  # no\n```\ny", "Paragraph:x / Code:var a = 1;\n\n  # no / Paragraph:y")]
    [InlineData("| a | b |\n|---|---|\nend", "Code:| a | b |\n|---|---| / Paragraph:end")]
    [InlineData("```\nstill open", "Code:still open")]
    [InlineData("#hashtag", "Paragraph:#hashtag")]
    [InlineData("", "")]
    public void Parse_Markdown_SplitsIntoBlocks(string text, string expected)
    {
        Assert.Equal(expected, Describe(text));
    }
}
