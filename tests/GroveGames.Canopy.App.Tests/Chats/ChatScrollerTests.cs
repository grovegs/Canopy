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

    private static async Task FlingUpAsync(Window window, ChatScroller scroller, double offset)
    {
        var isFlung = false;
        scroller.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, _) => isFlung = true, handledEventsToo: true);

        for (var attempt = 0; attempt < 20 && !isFlung; attempt++)
        {
            scroller.Offset = new Vector(0, offset);
            using var finger = window.TouchBegin(new Point(100, 50));

            for (var i = 1; i <= 10; i++)
            {
                await Task.Delay(8, TestContext.Current.CancellationToken);
                window.TouchMove(finger, new Point(100, 50 + (30 * i)));
            }

            window.TouchEnd(finger, new Point(100, 350));
        }

        Assert.True(isFlung);
    }

    private static void Drag(Window window, IHeadlessTouchPointer finger, int from, int to)
    {
        for (var i = 1; i <= 20; i++)
        {
            window.TouchMove(finger, new Point(100, from + ((to - from) * i / 20)));
        }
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
            await FlingUpAsync(window, scroller, 15000);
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

            Assert.Equal(places.Order(), places);
            Assert.Contains(places, place => place > 15000 && place < GetEnd(scroller) - scroller.Viewport.Height);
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

    [Theory]
    [InlineData(0, 100, 300)]
    [InlineData(19600, 300, 100)]
    public Task Touch_PullsPastTheEdge_StretchesAndComesBack(double offset, int from, int to)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var window = Show(out var scroller);
            scroller.Offset = new Vector(0, offset);
            var direction = Math.Sign(from - to);

            using var finger = window.TouchBegin(new Point(100, from));
            Drag(window, finger, from, to);

            Assert.Equal(offset, scroller.Offset.Y);
            Assert.InRange(scroller.Shift * direction, 40, 150);

            window.TouchEnd(finger, new Point(100, to));
            await WaitForAsync(() => scroller.Shift == 0);

            Assert.Equal(offset, scroller.Offset.Y);
            window.Close();
        });
    }

    [Fact]
    public Task Touch_PullsAndTurnsBack_ScrollsAgain()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(out var scroller);
            scroller.Offset = default;

            using var finger = window.TouchBegin(new Point(100, 200));
            Drag(window, finger, 200, 300);
            Assert.True(scroller.Shift < 0);
            Drag(window, finger, 300, 100);

            Assert.Equal(0, scroller.Shift);
            Assert.InRange(scroller.Offset.Y, 80, 120);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Fling_IntoTheEdge_BouncesAndStaysThere()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var window = Show(out var scroller);
            var farthest = 0.0;

            await FlingUpAsync(window, scroller, 400);
            await WaitForAsync(() => (farthest = Math.Min(farthest, scroller.Shift)) < -5);
            await WaitForAsync(() => scroller.Shift == 0);
            await Task.Delay(100, TestContext.Current.CancellationToken);

            Assert.Equal(0, scroller.Shift);
            Assert.Equal(0, scroller.Offset.Y);
            window.Close();
        });
    }
}
