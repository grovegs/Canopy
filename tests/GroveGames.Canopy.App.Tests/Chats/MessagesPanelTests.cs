using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using GroveGames.Canopy.App.Chats;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Tests.Chats;

public sealed class MessagesPanelTests
{
    private const int Count = 200;

    private static readonly string s_text = string.Join(' ', Enumerable.Repeat("The player now jumps higher.", 20));

    private static Window Show(bool isLate, out ChatScroller scroller, out MessagesPanel panel)
    {
        panel = new MessagesPanel { Spacing = 16 };

        for (var i = 0; i < Count; i++)
        {
            panel.Children.Add(isLate ? new LateMessage(new ChatMessage(ChatMessageKind.Agent, s_text), CreateText) : CreateText(new ChatMessage(ChatMessageKind.Agent, s_text)));
        }

        scroller = new ChatScroller { Content = panel };
        var window = new Window { Width = 600, Height = 400, Content = scroller };
        window.Show();
        ShowFrame(window);
        return window;
    }

    private static Control CreateText(ChatMessage message)
    {
        return new TextBlock { Text = message.Text, TextWrapping = TextWrapping.Wrap };
    }

    private static void ShowFrame(Window window)
    {
        for (var i = 0; i < 2; i++)
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Loaded);
        }

        window.UpdateLayout();
    }

    private static Control FindFirstSeen(ChatScroller scroller, MessagesPanel panel)
    {
        return panel.Children.First(child => child.Bounds.Bottom > scroller.Offset.Y);
    }

    private static double GetTop(Visual child, Visual scroller)
    {
        return child.TranslatePoint(default, scroller)!.Value.Y;
    }

    [Fact]
    public Task Show_LongChat_LoadsOnlyTheEnd()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(isLate: true, out _, out var panel);

            Assert.NotNull(((LateMessage)panel.Children[^1]).Child);
            Assert.InRange(panel.Children.Count(static child => ((LateMessage)child).Child is not null), 1, 20);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Show_LongChatAtRest_LoadsEverything()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(isLate: true, out _, out var panel);

            Dispatcher.UIThread.RunJobs();

            Assert.All(panel.Children, child => Assert.True(panel.IsCurrent(child) && ((LateMessage)child).Child is not null));
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Width_LongChat_MeasuresOnlyWhatIsNear()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(isLate: false, out var scroller, out var panel);
            Dispatcher.UIThread.RunJobs();
            scroller.Offset = new Vector(0, scroller.Extent.Height / 2);
            ShowFrame(window);

            window.Width = 380;
            ShowFrame(window);

            Assert.InRange(panel.Children.Count(panel.IsCurrent), 2, 30);
            Assert.True(panel.IsCurrent(FindFirstSeen(scroller, panel)));
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Width_MiddleOfTheChat_StaysAtTheSameMessage()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(isLate: false, out var scroller, out var panel);
            Dispatcher.UIThread.RunJobs();
            scroller.Offset = new Vector(0, scroller.Extent.Height / 2);
            ShowFrame(window);

            window.Width = 380;
            ShowFrame(window);
            var seen = panel.Children.First(child => GetTop(child, scroller) >= 0);
            var top = GetTop(seen, scroller);
            Dispatcher.UIThread.RunJobs();

            Assert.All(panel.Children, child => Assert.True(panel.IsCurrent(child)));
            Assert.Equal(top, GetTop(seen, scroller), 1.0);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Scroll_ToWhatIsNotLoaded_LoadsIt()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(isLate: true, out var scroller, out var panel);

            scroller.Offset = new Vector(0, scroller.Extent.Height / 3);
            ShowFrame(window);

            Assert.NotNull(((LateMessage)FindFirstSeen(scroller, panel)).Child);
            window.Close();
            return Task.CompletedTask;
        });
    }
}
