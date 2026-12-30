using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using GroveGames.Canopy.App.Chats;

namespace GroveGames.Canopy.App.Tests.Chats;

public sealed class ChatScrollerTests
{
    private static Window Show(out ChatScroller scroller)
    {
        scroller = new ChatScroller { Content = new Border { Height = 20000 } };
        var window = new Window { Width = 300, Height = 400, Content = scroller };
        window.Show();
        window.UpdateLayout();
        scroller.Offset = new Vector(0, 15000);
        return window;
    }

    private static async Task FlingUpAsync(Window window)
    {
        using var finger = window.TouchBegin(new Point(100, 50));

        for (var i = 1; i <= 10; i++)
        {
            await Task.Delay(8, TestContext.Current.CancellationToken);
            window.TouchMove(finger, new Point(100, 50 + (30 * i)));
        }

        window.TouchEnd(finger, new Point(100, 350));
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }

    private static double GetEnd(ChatScroller scroller)
    {
        return scroller.Extent.Height - scroller.Viewport.Height;
    }

    [Fact]
    public Task GlideToEnd_DuringAFling_StaysAtTheEnd()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var window = Show(out var scroller);
            await FlingUpAsync(window);
            var released = scroller.Offset.Y;
            await WaitForAsync(() => scroller.Offset.Y < released - 20);

            scroller.GlideToEnd();
            await WaitForAsync(() => scroller.Offset.Y >= GetEnd(scroller));
            await Task.Delay(300, TestContext.Current.CancellationToken);

            Assert.Equal(GetEnd(scroller), scroller.Offset.Y);
            window.Close();
        });
    }

    [Fact]
    public Task GlideToEnd_FromFarAway_PassesPlacesOnTheWayAndNeverGoesBack()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var window = Show(out var scroller);
            var places = new List<double>();
            scroller.ScrollChanged += (_, _) => places.Add(scroller.Offset.Y);

            scroller.GlideToEnd();
            await WaitForAsync(() => scroller.Offset.Y >= GetEnd(scroller));

            Assert.True(places.Count > 3);
            Assert.Equal(places.Order(), places);
            window.Close();
        });
    }

    [Fact]
    public Task Touch_DuringTheGlide_StopsIt()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var window = Show(out var scroller);
            scroller.GlideToEnd();
            await WaitForAsync(() => scroller.Offset.Y > 15000);

            using var finger = window.TouchBegin(new Point(100, 100));
            var touched = scroller.Offset.Y;
            await Task.Delay(400, TestContext.Current.CancellationToken);

            Assert.True(touched < GetEnd(scroller));
            Assert.Equal(touched, scroller.Offset.Y);
            window.Close();
        });
    }
}
