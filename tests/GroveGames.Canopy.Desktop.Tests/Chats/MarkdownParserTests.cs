using GroveGames.Canopy.Desktop.Chats;

namespace GroveGames.Canopy.Desktop.Tests.Chats;

public sealed class MarkdownParserTests
{
    private static string Describe(string text)
    {
        var blocks = new List<MarkdownBlock>();
        MarkdownParser.Parse(text, blocks);
        return string.Join(" / ", blocks.Select(b => $"{b.Kind}:{b.Text}"));
    }

    [Theory]
    [InlineData("a\nb\n\nc", "Paragraph:a\nb / Paragraph:c")]
    [InlineData("## Title\ntext", "Heading:Title / Paragraph:text")]
    [InlineData("- a\n- b", "ListItem:•  a / ListItem:•  b")]
    [InlineData("1. a\n2. b", "ListItem:1. a / ListItem:2. b")]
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
