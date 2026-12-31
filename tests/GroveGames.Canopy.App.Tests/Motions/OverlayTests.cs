using Avalonia.Controls;
using Avalonia.Headless;
using GroveGames.Canopy.App.Motions;

namespace GroveGames.Canopy.App.Tests.Motions;

public sealed class OverlayTests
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

    public OverlayTests()
    {
        _time = new TestTimeProvider();
    }

    [Theory]
    [InlineData((int)OverlayKind.Menu)]
    [InlineData((int)OverlayKind.Dialog)]
    [InlineData((int)OverlayKind.Sheet)]
    [InlineData((int)OverlayKind.Page)]
    public Task Close_WithMotion_HidesAtTheEnd(int kind)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var (window, panel, overlay) = Create((OverlayKind)kind, isAllowed: true);
            overlay.Open();

            overlay.Close();

            Assert.False(overlay.IsOpen);
            Assert.True(panel.IsVisible);
            Assert.False(panel.IsHitTestVisible);
            await WaitForAsync(window, () => _time.IsWaiting);
            _time.Elapse();
            await WaitForAsync(window, () => !panel.IsVisible);
            window.Close();
        });
    }

    [Fact]
    public Task Open_WhileItCloses_StaysOpen()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var (window, panel, overlay) = Create(OverlayKind.Dialog, isAllowed: true);
            overlay.Open();
            overlay.Close();
            await WaitForAsync(window, () => _time.IsWaiting);

            overlay.Open();
            _time.Elapse();
            await Task.Yield();

            Assert.True(overlay.IsOpen);
            Assert.True(panel.IsVisible);
            Assert.True(panel.IsHitTestVisible);
            window.Close();
        });
    }

    [Fact]
    public Task Close_SystemWantsLessMotion_HidesAtOnce()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var (window, panel, overlay) = Create(OverlayKind.Dialog, isAllowed: false);
            overlay.Open();

            overlay.Close();

            Assert.False(panel.IsVisible);
            window.Close();
            return Task.CompletedTask;
        });
    }

    private (Window Window, Border Panel, Overlay Overlay) Create(OverlayKind kind, bool isAllowed)
    {
        var content = new Border { Width = 100, Height = 100 };
        var panel = new Border { Child = content, IsVisible = false };
        var window = new Window { Width = 400, Height = 400, Content = panel };
        Motion.SetCurrent(window, new Motion(_time, () => isAllowed));
        window.Show();
        return (window, panel, new Overlay(panel, content, kind));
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
