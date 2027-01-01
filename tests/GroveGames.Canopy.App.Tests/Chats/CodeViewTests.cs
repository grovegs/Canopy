using Avalonia.Controls;
using Avalonia.LogicalTree;
using GroveGames.Canopy.App.Chats;

namespace GroveGames.Canopy.App.Tests.Chats;

public sealed class CodeViewTests
{
    private static string CreateCode(int lines)
    {
        return string.Join('\n', Enumerable.Range(0, lines).Select(static i => i % 7 == 0 ? string.Empty : $"line {i}"));
    }

    private static List<SelectableTextBlock> GetParts(CodeView view)
    {
        return [.. view.GetLogicalDescendants().OfType<SelectableTextBlock>()];
    }

    [Fact]
    public Task SetText_GrowingCode_ChangesOnlyTheLastPart()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var view = new CodeView();
            var code = CreateCode(100);

            for (var length = 0; length < code.Length; length += 5)
            {
                view.SetText(code[..length]);
            }

            var before = GetParts(view);
            view.SetText(code);

            var after = GetParts(view);
            Assert.Equal(3, after.Count);
            Assert.Equal(before, after);
            Assert.Equal(code, string.Join('\n', after.Select(static part => part.Text)));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Complete_LongCode_IsOneTextToSelect()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var view = new CodeView();
            view.SetText(CreateCode(100));

            view.Complete();

            Assert.Equal(CreateCode(100), Assert.Single(GetParts(view)).Text);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task SetText_OtherCode_StartsOver()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var view = new CodeView();
            view.SetText(CreateCode(100));

            view.SetText("other");

            Assert.Equal("other", Assert.Single(GetParts(view)).Text);
            return Task.CompletedTask;
        });
    }
}
