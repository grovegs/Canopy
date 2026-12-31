using Avalonia.Controls;
using Avalonia.Headless;
using GroveGames.Canopy.App.Motions;

namespace GroveGames.Canopy.App.Tests.Motions;

public sealed class PageSlideTests
{
    private sealed class TestTimeProvider : TimeProvider
    {
        private sealed class TestTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                return true;
            }

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync()
            {
                return ValueTask.CompletedTask;
            }
        }

        private Action? _elapsed;

        public bool IsWaiting => _elapsed is not null;

        public void Elapse()
        {
            var elapsed = _elapsed;
            _elapsed = null;
            elapsed?.Invoke();
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _elapsed = () => callback(state);
            return new TestTimer();
        }
    }

    private readonly TestTimeProvider _time;

    public PageSlideTests()
    {
        _time = new TestTimeProvider();
    }

    [Fact]
    public Task Start_WithMotion_KeepsTheOldPageUntilTheEnd()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var (window, old, next) = Create(isAllowed: true);
            var slide = new PageSlide();
            var ends = 0;

            var isStarted = slide.Start(window, [old], [next], isForward: true, () => ends++);

            Assert.True(isStarted);
            Assert.True(slide.IsLeaving(old));
            Assert.False(slide.IsLeaving(next));
            await WaitForAsync(window, () => _time.IsWaiting);
            Assert.Equal(0, ends);
            _time.Elapse();
            await WaitForAsync(window, () => ends == 1);
            Assert.False(slide.IsLeaving(old));
            Assert.True(old.IsHitTestVisible);
            window.Close();
        });
    }

    [Fact]
    public Task Cancel_WhileItRuns_DoesNotEndItLater()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var (window, old, next) = Create(isAllowed: true);
            var slide = new PageSlide();
            var ends = 0;
            slide.Start(window, [old], [next], isForward: false, () => ends++);
            await WaitForAsync(window, () => _time.IsWaiting);

            slide.Cancel();
            _time.Elapse();
            await Task.Yield();

            Assert.False(slide.IsLeaving(old));
            Assert.Equal(0, ends);
            window.Close();
        });
    }

    [Fact]
    public Task Start_SystemWantsLessMotion_DoesNothing()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var (window, old, next) = Create(isAllowed: false);
            var slide = new PageSlide();

            Assert.False(slide.Start(window, [old], [next], isForward: true, static () => Assert.Fail()));

            Assert.False(slide.IsLeaving(old));
            window.Close();
            return Task.CompletedTask;
        });
    }

    private (Window Window, Border Old, Border Next) Create(bool isAllowed)
    {
        var (old, next) = (new Border(), new Border());
        var window = new Window { Width = 400, Height = 400, Content = new Panel { Children = { old, next } } };
        Motion.SetCurrent(window, new Motion(_time, () => isAllowed));
        window.Show();
        return (window, old, next);
    }

    private static async Task WaitForAsync(Window window, Func<bool> condition)
    {
        while (!condition())
        {
            window.CaptureRenderedFrame();
            await Task.Yield();
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
    }
}
