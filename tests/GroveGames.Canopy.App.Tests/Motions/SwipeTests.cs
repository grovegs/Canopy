using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Platform;
using GroveGames.Canopy.App.Motions;

namespace GroveGames.Canopy.App.Tests.Motions;

public sealed class SwipeTests
{
    [Fact]
    public Task Follow_AfterASlide_PutsBothPagesAtTheFinger()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var (window, page, below) = Create();
            var slide = new PageSlide();
            var isEnded = false;
            slide.Start(window, [below], [page], isForward: true, () => isEnded = true);
            await WaitForAsync(window, () => isEnded);

            slide.Follow(window, [page], [below]);
            slide.MoveTo(100);
            await WaitForAsync(window, () => Find(window) == (Colors.Blue, Colors.Blue, Colors.Red));
            slide.MoveTo(250);
            await WaitForAsync(window, () => Find(window) == (Colors.Blue, Colors.Blue, Colors.Blue));
            slide.MoveTo(0);
            await WaitForAsync(window, () => Find(window) == (Colors.Red, Colors.Red, Colors.Red));
            slide.MoveTo(100);

            var isBack = false;
            slide.Release(window, 0, static () => Assert.Fail(), () => isBack = true);
            await WaitForAsync(window, () => isBack);

            await WaitForAsync(window, () => Find(window) == (Colors.Red, Colors.Red, Colors.Red));
            Assert.False(slide.IsMoving);
            window.Close();
        });
    }

    [Fact]
    public Task Release_ThrownToTheRight_Leaves()
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var (window, page, below) = Create();
            var slide = new PageSlide();
            var hasLeft = false;
            slide.Follow(window, [page], [below]);
            slide.MoveTo(40);

            slide.Release(window, 1000, () => hasLeft = slide.Start(window, [page], [below], isForward: false, static () => { }), static () => Assert.Fail());

            Assert.True(hasLeft);
            Assert.True(slide.IsLeaving(page));
            slide.Cancel();
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Theory]
    [InlineData(1000, true)]
    [InlineData(200, false)]
    public Task Swipe_OverContentThatScrollsSideways_LeavesItTheTouch(double width, bool scrolls)
    {
        return HeadlessApplication.RunAsync(() =>
        {
            var content = new Border { Width = width, Background = Brushes.Red };
            var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = content };
            var page = new Border { Child = scroll };
            var moved = false;
            var swipe = new SwipeRecognizer(isHorizontal: true, static _ => true, static () => true);
            swipe.Moved += _ => moved = true;
            page.GestureRecognizers.Add(swipe);
            var window = new Window { Width = 300, Height = 100, Content = page };
            window.Show();
            window.UpdateLayout();
            scroll.Offset = new Vector(300, 0);
            var from = scroll.Offset.X;

            using var finger = window.TouchBegin(new Point(60, 50));

            for (var x = 70; x <= 200; x += 10)
            {
                window.TouchMove(finger, new Point(x, 50));
            }

            window.TouchEnd(finger, new Point(200, 50));

            Assert.Equal(!scrolls, moved);
            Assert.Equal(scrolls, scroll.Offset.X < from);
            window.Close();
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Swipe_OverAnOpenHistory_ClosesIt()
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var page = new Border { Background = Brushes.Red };
            var window = new Window { Width = 300, Height = 100, Content = page };
            Motion.SetCurrent(window, new Motion(TimeProvider.System, static () => true));
            window.Show();
            page.IsVisible = false;
            var overlay = new Overlay(page, page, OverlayKind.Page);
            overlay.CloseBySwipe(overlay.Close);
            overlay.Open();
            var opened = Stopwatch.StartNew();
            await WaitForAsync(window, () => opened.ElapsedMilliseconds > 400);

            using var finger = window.TouchBegin(new Point(40, 50));

            for (var x = 60; x <= 260; x += 20)
            {
                window.TouchMove(finger, new Point(x, 50));
            }

            Assert.True(overlay.IsOpen);
            window.TouchEnd(finger, new Point(260, 50));

            Assert.False(overlay.IsOpen);
            await WaitForAsync(window, () => !page.IsVisible);
            window.Close();
        });
    }

    [Theory]
    [InlineData(10, 20)]
    [InlineData(1000, 2000)]
    public void Stretch_FurtherPull_MovesLessAndLess(double near, double far)
    {
        var (first, second) = (Elastic.Stretch(near, 60), Elastic.Stretch(far, 60));

        Assert.InRange(first, 0.001, near);
        Assert.InRange(second, first, first + ((far - near) * 0.55));
        Assert.InRange(second, 0, 60);
        Assert.Equal(-first, Elastic.Stretch(-near, 60));
    }

    private static (Window Window, Border Page, Border Below) Create()
    {
        var below = new Border { Background = Brushes.Blue };
        var page = new Border { Background = Brushes.Red };
        var window = new Window { Width = 300, Height = 100, Content = new Panel { Children = { below, page } } };
        Motion.SetCurrent(window, new Motion(TimeProvider.System, static () => true));
        window.Show();
        return (window, page, below);
    }

    private static (Color Left, Color Middle, Color Right) Find(Window window)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        return (Read(pixels, 20), Read(pixels, 85), Read(pixels, 200));
    }

    private static Color Read(ILockedFramebuffer pixels, int x)
    {
        var pixel = Marshal.ReadInt32(pixels.Address, (pixels.RowBytes * 50) + (x * 4));
        var (first, green, third) = ((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16));
        return pixels.Format == PixelFormat.Rgba8888 ? Color.FromRgb(first, green, third) : Color.FromRgb(third, green, first);
    }

    private static async Task WaitForAsync(Window window, Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            window.CaptureRenderedFrame()?.Dispose();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }
}
