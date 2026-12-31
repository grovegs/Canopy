using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using GroveGames.Canopy.App.Chats;

namespace GroveGames.Canopy.App.Tests.Chats;

public sealed class ChatTextTests
{
    private static Window Show(ChatText text, out ScrollViewer scroll)
    {
        text.Text = string.Join(' ', Enumerable.Repeat("some words", 400));
        text.TextWrapping = TextWrapping.Wrap;
        scroll = new ScrollViewer { Content = text };
        var window = new Window { Width = 300, Height = 400, Content = scroll };
        window.Show();
        window.UpdateLayout();
        window.CaptureRenderedFrame()?.Dispose();
        return window;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 6000 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }

    [Theory]
    [InlineData(300, 100, true)]
    [InlineData(100, 300, false)]
    public Task Touch_Drag_ScrollsWithoutSelecting(int from, int to, bool scrolls)
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var text = new ChatText();
            var window = Show(text, out var scroll);
            var selected = false;
            text.PropertyChanged += (_, _) => selected |= text.SelectionStart != text.SelectionEnd;

            using var finger = window.TouchBegin(new Point(100, from));

            for (var i = 1; i <= 20; i++)
            {
                window.TouchMove(finger, new Point(100 + (4 * i), from + ((to - from) * i / 20)));
            }

            window.TouchEnd(finger, new Point(180, to));

            Assert.False(selected);
            Assert.Equal(scrolls, scroll.Offset.Y > 0);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Mouse_Drag_Selects()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var text = new ChatText();
            var window = Show(text, out _);

            window.MouseDown(new Point(20, 20), MouseButton.Left);
            window.MouseMove(new Point(200, 100), RawInputModifiers.LeftMouseButton);
            window.MouseUp(new Point(200, 100), MouseButton.Left);

            Assert.NotEmpty(text.SelectedText);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Touch_Hold_OffersToCopyTheWholeText()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var text = new ChatText();
            var window = Show(text, out _);
            var menu = new MenuFlyout();
            var copy = new MenuItem { Header = "Copy" };
            copy.Click += (_, _) => text.Copy();
            menu.Items.Add(copy);
            text.ContextFlyout = menu;

            using var finger = window.TouchBegin(new Point(100, 100));
            await WaitForAsync(() => menu.IsOpen);
            window.TouchEnd(finger, new Point(100, 100));

            Assert.True(menu.IsOpen);
            Assert.Equal(text.Text, text.SelectedText);

            copy.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Hide();

            Assert.Empty(text.SelectedText);
            Assert.Equal(text.Text, await window.Clipboard!.TryGetTextAsync());
            window.Close();
        });
    }
}
