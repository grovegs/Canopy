using System.Collections.Immutable;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using GroveGames.Canopy.Desktop.Games;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Desktop.Tests.Games;

[SupportedOSPlatform("macos")]
public sealed class GameViewTests
{
    private const uint Welcome = 10;
    private const uint Release = 11;
    private const uint Pointer = 12;
    private const uint Scroll = 13;
    private const uint KeyMessage = 14;
    private const uint ResetInput = 15;

    private sealed class TestSurfacePort : ISurfacePort
    {
        private int _released;

        public int Released => Volatile.Read(ref _released);

        public bool TryReceive(TimeSpan timeout, out ImmutableArray<nint> handles)
        {
            handles = [1, 2, 3];
            return timeout > TimeSpan.Zero;
        }

        public void Retain(nint handle)
        {
        }

        public void Release(nint handle)
        {
            Interlocked.Increment(ref _released);
        }

        public void Dispose()
        {
        }
    }

    private readonly struct TestMessage
    {
        private readonly uint _kind;
        private readonly uint _a;
        private readonly uint _b;
        private readonly uint _c;
        private readonly float _x;
        private readonly float _y;

        public uint Kind => _kind;
        public uint A => _a;
        public uint B => _b;
        public uint C => _c;
        public float X => _x;
        public float Y => _y;

        public TestMessage(uint kind, uint a, uint b)
        {
            _kind = kind;
            _a = a;
            _b = b;
            _c = 0;
            _x = 0;
            _y = 0;
        }
    }

    private sealed class TestPlayer : IGameStream
    {
        private readonly GameLink _link;

        public bool IsRunning => true;
        public bool HasFrame => false;

        public event Action? RunningChanged
        {
            add { }
            remove { }
        }

        public event Action? FrameReady
        {
            add { }
            remove { }
        }

        public TestPlayer(GameLink link)
        {
            _link = link;
        }

        public bool TryTakeFrame(ref byte[] buffer, out int length)
        {
            length = 0;
            return false;
        }

        public void SetView(int width, int height, double scale)
        {
        }

        public void SetPaused(bool isPaused)
        {
        }

        public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
        {
            _link.SendPointer(phase, button, x, y);
        }

        public void SendScroll(double x, double y)
        {
            _link.SendScroll(x, y);
        }

        public void SendKey(ushort usage, string text, bool isPressed)
        {
            _link.SendKey(usage, isPressed);
        }

        public void ResetInput()
        {
            _link.ResetInput();
        }
    }

    private static TestMessage Read(Socket game)
    {
        Span<byte> buffer = stackalloc byte[24];

        for (var read = 0; read < buffer.Length;)
        {
            read += game.Receive(buffer[read..]);
        }

        return MemoryMarshal.Read<TestMessage>(buffer);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "Timed out.");
            await Task.Delay(5);
        }
    }

    // An 800 by 600 view showing a 1600 by 900 game: the picture is 800 by 450, with 75 above and below.
    private static Task RunAsync(Func<Window, GameView, Socket, TestSurfacePort, Task> test)
    {
        return HeadlessApplication.RunAsync(async () =>
        {
            var path = $"/tmp/canopy-test-{Guid.NewGuid():N}/game.sock";
            var port = new TestSurfacePort();
            var link = new GameLink(path, port);
            var view = new GameView(link, new TestPlayer(link));
            view.SetPaused(false);
            link.Start();
            var window = new Window { Width = 800, Height = 600, Content = view };
            window.Show();
            using var game = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 5000 };
            game.Connect(new UnixDomainSocketEndPoint(path));
            Assert.Equal(Welcome, Read(game).Kind);
            var surfaces = new TestMessage(1, 1600, 900);
            game.Send(MemoryMarshal.AsBytes(new ReadOnlySpan<TestMessage>(in surfaces)));
            await WaitForAsync(() => view.IsRunning);
            await test(window, view, game, port);
            window.Close();
            link.Dispose();
            Directory.Delete(Path.GetDirectoryName(path)!);
        });
    }

    [Fact]
    public Task Game_ConnectsAndLeaves_ShowsThePictureAndReleasesSurfaces()
    {
        return RunAsync(async (_, view, game, port) =>
        {
            Assert.Equal(new Rect(0, 75, 800, 450), view.Picture);

            game.Close();

            await WaitForAsync(() => !view.IsRunning && port.Released == 6);
        });
    }

    [Fact]
    public Task Paused_Frames_AreGivenBackOnlyWhenShownAgain()
    {
        return RunAsync(async (_, view, game, _) =>
        {
            view.SetPaused(true);
            var frame = new TestMessage(2, 1, 0);
            game.Send(MemoryMarshal.AsBytes(new ReadOnlySpan<TestMessage>(in frame)));
            await Task.Delay(50);
            Assert.Equal(0, game.Available);

            view.SetPaused(false);

            var release = Read(game);
            Assert.Equal((Release, 1u), (release.Kind, release.A));
        });
    }

    [Fact]
    public Task Pointer_OverThePicture_IsSentRelativeToIt()
    {
        return RunAsync((window, _, game, _) =>
        {
            window.MouseDown(new Point(200, 75 + 45), MouseButton.Right);

            var press = Read(game);
            Assert.Equal((Pointer, 1u, 1u), (press.Kind, press.A, press.B));
            Assert.Equal(0.25f, press.X, 0.001f);
            Assert.Equal(0.1f, press.Y, 0.001f);

            window.MouseUp(new Point(200, 75 + 45), MouseButton.Right);
            var release = Read(game);
            Assert.Equal((Pointer, 2u, 1u), (release.Kind, release.A, release.B));

            window.MouseWheel(new Point(200, 200), new Vector(0, 2));
            var next = Read(game);

            while (next.Kind == Pointer)
            {
                next = Read(game);
            }

            Assert.Equal((Scroll, 2f), (next.Kind, next.Y));
            return Task.CompletedTask;
        });
    }

    [Fact]
    public Task Keys_HeldAndFocusLost_AreSentOnceAndReset()
    {
        return RunAsync((window, view, game, _) =>
        {
            view.Focus();
            window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, "w");
            window.KeyPress(Key.W, RawInputModifiers.None, PhysicalKey.W, "w");
            window.KeyPress(Key.Q, RawInputModifiers.Meta, PhysicalKey.Q, "q");
            window.KeyRelease(Key.W, RawInputModifiers.None, PhysicalKey.W, "w");
            window.FocusManager!.Focus(null);

            var down = Read(game);
            var up = Read(game);
            Assert.Equal((KeyMessage, 0x1Au, 1u), (down.Kind, down.A, down.B));
            Assert.Equal((KeyMessage, 0x1Au, 0u), (up.Kind, up.A, up.B));
            Assert.Equal(ResetInput, Read(game).Kind);
            return Task.CompletedTask;
        });
    }
}
