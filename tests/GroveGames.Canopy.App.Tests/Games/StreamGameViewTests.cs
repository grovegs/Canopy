using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using GroveGames.Canopy.App.Games;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;
using SkiaSharp;

namespace GroveGames.Canopy.App.Tests.Games;

public sealed class StreamGameViewTests
{
    private sealed class TestStream : IGameStream
    {
        private readonly List<string> _calls;
        private byte[]? _frame;

        public bool IsRunning => true;
        public bool HasFrame => _frame is not null;
        public List<string> Calls => _calls;

        public event Action? RunningChanged;
        public event Action? FrameReady;

        public TestStream()
        {
            _calls = [];
        }

        public void Show(byte[] frame)
        {
            _frame = frame;
            RunningChanged?.Invoke();
            FrameReady?.Invoke();
        }

        public bool TryTakeFrame(ref byte[] buffer, out int length)
        {
            var frame = Interlocked.Exchange(ref _frame, null);
            buffer = frame ?? buffer;
            length = frame?.Length ?? 0;
            return frame is not null;
        }

        public void SetView(int width, int height, double scale)
        {
            _calls.Add($"view {width} {height} {scale}");
        }

        public void SetPaused(bool isPaused)
        {
            _calls.Add($"paused {isPaused}");
        }

        public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
        {
            _calls.Add(FormattableString.Invariant($"{phase} {button} {x:0.00} {y:0.00}"));
        }

        public void SendScroll(double x, double y)
        {
            _calls.Add($"scroll {x} {y}");
        }

        public void SendKey(ushort usage, string text, bool isPressed)
        {
            _calls.Add($"key {usage:X2} {text} {isPressed}");
        }

        public void ResetInput()
        {
            _calls.Add("reset");
        }
    }

    private static byte[] Encode(byte light, byte u, byte v)
    {
        var frame = new byte[Nv12Picture.GetLength(60, 80)];
        Nv12Picture.WriteHeader(frame, 80, 60, 80);
        frame.AsSpan(Nv12Picture.HeaderSize, 80 * 60).Fill(light);

        for (var i = Nv12Picture.HeaderSize + 80 * 60; i < frame.Length; i += 2)
        {
            (frame[i], frame[i + 1]) = (u, v);
        }

        return frame;
    }

    private static Task RunAsync(Func<Window, StreamGameView, TestStream, Task> test)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var stream = new TestStream();
            var view = new StreamGameView(stream);
            var window = new Window { Width = 800, Height = 600, Content = view };
            window.Show();
            await test(window, view, stream);
            window.Close();
        });
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), "Timed out.");
            await Task.Delay(5);
        }
    }

    [Fact]
    public Task Frames_OneAfterTheOther_ShowTheNewest()
    {
        return RunAsync(async (window, view, stream) =>
        {
            stream.Show(Encode(41, 240, 110));
            await WaitForAsync(() => view.ShownFrames == 1);
            stream.Show([1, 2, 3]);
            stream.Show(Encode(81, 90, 240));
            await WaitForAsync(() => view.ShownFrames == 2);

            using var picture = new MemoryStream();
            window.CaptureRenderedFrame()!.Save(picture, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            using var pixels = SKBitmap.Decode(picture.ToArray());
            var color = pixels.GetPixel(400, 300);
            Assert.True(color.Red > 240 && color.Blue < 20, color.ToString());
        });
    }

    [Fact]
    public Task Input_OnTheView_GoesToTheGame()
    {
        return RunAsync((window, view, stream) =>
        {
            Assert.Equal(["view 800 600 1"], stream.Calls);
            stream.Calls.Clear();

            window.MouseDown(new Point(200, 450), MouseButton.Left);
            window.MouseUp(new Point(200, 450), MouseButton.Left);
            window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, "w");
            window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, "w");
            window.KeyPress(Key.Q, RawInputModifiers.Meta, PhysicalKey.Q, "q");
            window.KeyRelease(Key.W, RawInputModifiers.None, PhysicalKey.W, "w");
            window.FocusManager!.Focus(null);

            Assert.Equal(["Pressed Left 0.25 0.75", "Released Left 0.25 0.75", "key 1A w True", "key 1A w False", "reset"], stream.Calls.Where(call => !call.StartsWith("Moved")));
            return Task.CompletedTask;
        });
    }
}
