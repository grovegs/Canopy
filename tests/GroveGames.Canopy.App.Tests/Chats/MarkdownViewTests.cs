using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.LogicalTree;
using GroveGames.Canopy.App.Chats;

namespace GroveGames.Canopy.App.Tests.Chats;

public sealed class MarkdownViewTests
{
    private static Task RunAsync(string text, Action<Window, ChatText[]> test)
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var view = new MarkdownView();
            view.SetText(text);
            var window = new Window { Width = 300, Height = 400, Content = view };
            window.Show();
            window.UpdateLayout();
            test(window, [.. view.GetLogicalDescendants().OfType<ChatText>()]);
            window.Close();
            return Task.CompletedTask;
        });
    }

    private static Uri? FindLink(ChatText text, int position)
    {
        return text.FindLink(text.TextLayout.HitTestTextPosition(position).Center);
    }

    [Fact]
    public Task SetText_LongItem_KeepsEveryLineRightOfItsMarker()
    {
        return RunAsync("- " + string.Join(' ', Enumerable.Repeat("words", 40)), (_, texts) =>
        {
            var item = Assert.Single(texts);

            Assert.True(item.TextLayout.TextLines.Count > 2);
            Assert.True(item.Bounds.X >= 16);
        });
    }

    [Fact]
    public Task SetText_Link_ShowsItsNameAndKnowsItsAddress()
    {
        return RunAsync("See **the [pull request](https://example.com/7)** now", (_, texts) =>
        {
            var text = Assert.Single(texts);

            Assert.Equal("See the pull request now", string.Concat(text.Inlines!.OfType<Run>().Select(static run => run.Text)));
            Assert.Equal("https://example.com/7", FindLink(text, 10)?.AbsoluteUri);
            Assert.Null(FindLink(text, 1));
            Assert.Null(FindLink(text, 22));
        });
    }

    [Theory]
    [InlineData("[a file](src/Player.cs)")]
    [InlineData("[a file](file:///etc/passwd)")]
    [InlineData("[a file](javascript:alert)")]
    public Task SetText_LinkThatIsNoWebPage_CannotBeOpened(string text)
    {
        return RunAsync(text, (_, texts) =>
        {
            Assert.Equal("a file", string.Concat(texts[0].Inlines!.OfType<Run>().Select(static run => run.Text)));
            Assert.Null(FindLink(texts[0], 2));
        });
    }

    [Theory]
    [InlineData("list[0](x y)")]
    [InlineData("[ ] open [")]
    public Task SetText_BracketsThatAreNoLink_StayAsTheyAre(string text)
    {
        return RunAsync(text, (_, texts) => Assert.Equal(text, string.Concat(texts[0].Inlines!.OfType<Run>().Select(static run => run.Text))));
    }
}
