using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using GroveGames.Canopy.App.Chats;

namespace GroveGames.Canopy.App.Tests.Chats;

public sealed class ChatScrollerTests
{
    private const int FlingId = 7000;
    private const double FrameTime = 1.0 / 60;

    private sealed class TestFrames : TimeProvider
    {
        private readonly List<Action<TimeSpan>> _waiting;
        private TimeSpan _now;

        public bool IsEmpty => _waiting.Count == 0;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public TestFrames()
        {
            _waiting = [];
        }

        public void Request(Action<TimeSpan> frame)
        {
            _waiting.Add(frame);
        }

        public override long GetTimestamp()
        {
            return _now.Ticks;
        }

        public void Next()
        {
            _now += TimeSpan.FromSeconds(FrameTime);
            var frames = _waiting.ToArray();
            _waiting.Clear();

            foreach (var frame in frames)
            {
                frame(_now);
            }
        }

        public void Finish()
        {
            for (var i = 0; !IsEmpty; i++)
            {
                Assert.True(i < 600, "It never came to rest.");
                Next();
            }
        }
    }

    private static Window Show(out ChatScroller scroller, out TestFrames frames)
    {
        frames = new TestFrames();
        scroller = new ChatScroller(frames, frames.Request) { Content = new Border { Height = 20000 } };
        var window = new Window { Width = 300, Height = 400, Content = scroller };
        window.Show();
        window.UpdateLayout();
        scroller.Offset = new Vector(0, 15000);
        return window;
    }

    private static void StartFling(ChatScroller scroller, double speed)
    {
        var fling = (ScrollGestureInertiaStartingEventArgs)Activator.CreateInstance(typeof(ScrollGestureInertiaStartingEventArgs), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, [FlingId, new Vector(0, speed)], null)!;
        ((Border)scroller.Content!).RaiseEvent(fling);
    }

    private static ScrollGestureEventArgs MoveFling(ChatScroller scroller, double distance)
    {
        var move = new ScrollGestureEventArgs(FlingId, new Vector(0, distance));
        ((Border)scroller.Content!).RaiseEvent(move);
        return move;
    }

    private static void Drag(Window window, IHeadlessTouchPointer finger, int from, int to)
    {
        for (var i = 1; i <= 20; i++)
        {
            window.TouchMove(finger, new Point(100, from + ((to - from) * i / 20)));
        }
    }

    private static double GetEnd(ChatScroller scroller)
    {
        return scroller.Extent.Height - scroller.Viewport.Height;
    }

    [Fact]
    public Task GlideToEnd_DuringAFling_StaysAtTheEnd()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(out var scroller, out var frames);
            StartFling(scroller, -2000);
            MoveFling(scroller, -100);
            Assert.Equal(14900, scroller.Offset.Y);

            scroller.GlideToEnd();

            while (!frames.IsEmpty)
            {
                Assert.True(MoveFling(scroller, -30).ShouldEndScrollGesture);
                frames.Next();
            }

            MoveFling(scroller, -30);
            Assert.Equal(GetEnd(scroller), scroller.Offset.Y);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task GlideToEnd_FromFarAway_PassesPlacesOnTheWayAndNeverGoesBack()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(out var scroller, out var frames);
            var places = new List<double>();
            scroller.GlideToEnd();

            while (!frames.IsEmpty)
            {
                frames.Next();
                places.Add(scroller.Offset.Y);
            }

            Assert.Equal(places.Order(), places);
            Assert.InRange(places.Distinct().Count(), 18, 43);
            Assert.Equal(GetEnd(scroller), scroller.Offset.Y);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Touch_DuringTheGlide_StopsIt()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(out var scroller, out var frames);
            scroller.GlideToEnd();

            for (var i = 0; i < 5; i++)
            {
                frames.Next();
            }

            using var finger = window.TouchBegin(new Point(100, 100));
            var touched = scroller.Offset.Y;
            frames.Finish();

            Assert.InRange(touched, 15001, GetEnd(scroller) - 1);
            Assert.Equal(touched, scroller.Offset.Y);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(0, 100, 300)]
    [InlineData(19600, 300, 100)]
    public Task Touch_PullsPastTheEdge_StretchesAndComesBack(double offset, int from, int to)
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(out var scroller, out var frames);
            scroller.Offset = new Vector(0, offset);
            var direction = Math.Sign(from - to);

            using var finger = window.TouchBegin(new Point(100, from));
            Drag(window, finger, from, to);

            Assert.Equal(offset, scroller.Offset.Y);
            Assert.InRange(scroller.Shift * direction, 40, 150);

            window.TouchEnd(finger, new Point(100, to));
            frames.Finish();

            Assert.Equal(0, scroller.Shift);
            Assert.Equal(offset, scroller.Offset.Y);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Touch_PullsAndTurnsBack_ScrollsAgain()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(out var scroller, out _);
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
        return HeadlessApplication.RunAsync(() =>
        {
            var window = Show(out var scroller, out var frames);
            scroller.Offset = new Vector(0, 50);
            var farthest = 0.0;

            StartFling(scroller, -2000);
            MoveFling(scroller, -50);
            Assert.Equal(0, scroller.Offset.Y);
            MoveFling(scroller, -30);
            Assert.True(MoveFling(scroller, -30).ShouldEndScrollGesture);

            while (!frames.IsEmpty)
            {
                frames.Next();
                farthest = Math.Min(farthest, scroller.Shift);
            }

            Assert.InRange(farthest, -100, -20);
            Assert.Equal(0, scroller.Shift);
            Assert.Equal(0, scroller.Offset.Y);
            window.Close();
            return Task.CompletedTask;
        });
    }
}
