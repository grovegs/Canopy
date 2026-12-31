using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Tests.Games;

public sealed class GameLinkTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    private sealed class TestSurfacePort : ISurfacePort
    {
        private readonly ConcurrentQueue<ImmutableArray<nint>> _incoming;
        private readonly ConcurrentQueue<nint> _released;

        public ConcurrentQueue<ImmutableArray<nint>> Incoming => _incoming;
        public ConcurrentQueue<nint> Released => _released;

        public TestSurfacePort()
        {
            _incoming = new ConcurrentQueue<ImmutableArray<nint>>();
            _released = new ConcurrentQueue<nint>();
        }

        public bool TryReceive(TimeSpan timeout, out ImmutableArray<nint> handles)
        {
            return _incoming.TryDequeue(out handles);
        }

        public void Retain(nint handle)
        {
        }

        public void Release(nint handle)
        {
            _released.Enqueue(handle);
        }

        public void Dispose()
        {
        }
    }

    private sealed class TestGame : IDisposable
    {
        private readonly Socket _socket;

        public TestGame(string path)
        {
            _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 60000 };
            _socket.Connect(new UnixDomainSocketEndPoint(path));
        }

        public void Send(GameMessage message)
        {
            _socket.Send(MemoryMarshal.AsBytes(new ReadOnlySpan<GameMessage>(in message)));
        }

        public void SendRaw(ReadOnlySpan<byte> data)
        {
            _socket.Send(data);
        }

        public GameMessage Read()
        {
            Span<byte> buffer = stackalloc byte[GameMessage.Size];

            for (var read = 0; read < buffer.Length;)
            {
                var count = _socket.Receive(buffer[read..]);
                Assert.NotEqual(0, count);
                read += count;
            }

            return MemoryMarshal.Read<GameMessage>(buffer);
        }

        public void Dispose()
        {
            _socket.Dispose();
        }
    }

    private static string CreatePath()
    {
        return $"/tmp/canopy-test-{Guid.NewGuid():N}/game.sock";
    }

    private static void Dispose(GameLink link, string path)
    {
        Assert.True(Task.Run(link.Dispose).Wait(s_timeout, TestContext.Current.CancellationToken), "The link did not close.");
        Directory.Delete(Path.GetDirectoryName(path)!);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Constructor_NewDirectory_IsPrivateToTheUser()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no file modes. The user's folder is private there.");
        var path = CreatePath();
        var link = new GameLink(path, new TestSurfacePort());

        var mode = File.GetUnixFileMode(Path.GetDirectoryName(path)!);

        Dispose(link, path);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, mode);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Dispose_WaitingForAGame_Returns()
    {
        var path = CreatePath();
        var link = new GameLink(path, new TestSurfacePort());
        link.Start();
        Thread.Sleep(50);

        Dispose(link, path);
    }

    [Fact]
    public void Dispose_AfterAGameLeft_Returns()
    {
        var path = CreatePath();
        var link = new GameLink(path, new TestSurfacePort());
        using var left = new ManualResetEventSlim();
        link.Disconnected += left.Set;
        link.Start();

        using (var game = new TestGame(path))
        {
            Assert.Equal(GameMessageKind.Welcome, game.Read().Kind);
        }

        Assert.True(left.Wait(s_timeout, TestContext.Current.CancellationToken));
        Thread.Sleep(50);

        Dispose(link, path);
    }

    [Fact]
    public void Dispose_WithARunningGame_Returns()
    {
        var path = CreatePath();
        var link = new GameLink(path, new TestSurfacePort());
        link.Start();
        using var game = new TestGame(path);
        game.Read();

        Dispose(link, path);
    }

    [Fact]
    public void Surfaces_StaleOnesWaiting_AreReleasedAndOnlyNewOnesArrive()
    {
        var path = CreatePath();
        var port = new TestSurfacePort();
        port.Incoming.Enqueue([1, 2, 3]);
        var link = new GameLink(path, port);
        var received = new BlockingCollection<GameSurfaces>();
        link.SurfacesReceived += received.Add;
        link.Start();
        using var game = new TestGame(path);
        game.Read();

        port.Incoming.Enqueue([4, 5, 6]);
        game.Send(new GameMessage(GameMessageKind.Surfaces, 1920, 1080, 0, 0, 0));

        Assert.True(received.TryTake(out var surfaces, (int)s_timeout.TotalMilliseconds, TestContext.Current.CancellationToken));
        Dispose(link, path);
        Assert.Equal([1, 2, 3, 4, 5, 6], port.Released);
        Assert.Equal([4, 5, 6], surfaces.Handles);
        Assert.Equal((1920, 1080), (surfaces.Width, surfaces.Height));
    }

    [Fact]
    public void Messages_SplitOrOutOfRange_AreHandledSafely()
    {
        var path = CreatePath();
        var link = new GameLink(path, new TestSurfacePort());
        var frames = new BlockingCollection<int>();
        link.FrameReady += frames.Add;
        link.Start();
        using var game = new TestGame(path);
        game.Read();
        var frame = new GameMessage(GameMessageKind.Frame, 2, 0, 0, 0, 0);
        var bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<GameMessage>(in frame));

        game.Send(new GameMessage(GameMessageKind.Frame, 99, 0, 0, 0, 0));
        game.Send(new GameMessage(GameMessageKind.Surfaces, 0, uint.MaxValue, 0, 0, 0));
        game.Send(new GameMessage((GameMessageKind)777, 0, 0, 0, 0, 0));
        game.SendRaw(bytes[..5]);
        Thread.Sleep(20);
        game.SendRaw(bytes[5..]);

        Assert.True(frames.TryTake(out var slot, (int)s_timeout.TotalMilliseconds, TestContext.Current.CancellationToken));
        Assert.Equal(2, slot);
        Dispose(link, path);
    }

    [Fact]
    public void Input_EveryKind_ReachesTheGame()
    {
        var path = CreatePath();
        var link = new GameLink(path, new TestSurfacePort());
        link.Start();
        using var game = new TestGame(path);
        game.Read();

        link.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Right, 0.25, 0.75);
        link.SendScroll(0, -2);
        link.SendKey(0x2C, true);

        var pointer = game.Read();
        var scroll = game.Read();
        var key = game.Read();
        Dispose(link, path);
        Assert.Equal((GameMessageKind.Pointer, 1u, 1u, 0.25f, 0.75f), (pointer.Kind, pointer.A, pointer.B, pointer.X, pointer.Y));
        Assert.Equal((GameMessageKind.Scroll, -2f), (scroll.Kind, scroll.Y));
        Assert.Equal((GameMessageKind.Key, 0x2Cu, 1u), (key.Kind, key.A, key.B));
    }

    [Fact]
    public void Release_FrameWithTwoUsers_GoesBackAfterBothAndOnlyWhileWatched()
    {
        var path = CreatePath();
        var link = new GameLink(path, new TestSurfacePort());
        using var arrived = new CountdownEvent(2);
        link.FrameReady += slot =>
        {
            link.Retain(slot);
            link.Retain(slot);
            arrived.Signal();
        };
        link.Start();
        using var game = new TestGame(path);
        game.Read();
        game.Send(new GameMessage(GameMessageKind.Frame, 2, 0, 0, 0, 0));
        game.Send(new GameMessage(GameMessageKind.Frame, 1, 0, 0, 0, 0));
        Assert.True(arrived.Wait(s_timeout, TestContext.Current.CancellationToken));

        link.Release(2);
        link.Release(2);
        link.SendScroll(0, 0);
        link.SetWatched(true);
        link.Release(1);
        link.SendScroll(0, 0);

        Assert.Equal(GameMessageKind.Scroll, game.Read().Kind);
        var released = game.Read();
        Assert.Equal((GameMessageKind.Release, 2u), (released.Kind, released.A));
        Assert.Equal(GameMessageKind.Scroll, game.Read().Kind);
        Dispose(link, path);
    }

    [Fact]
    public void Send_ManyMessages_DoesNotAllocate()
    {
        var path = CreatePath();
        var link = new GameLink(path, new TestSurfacePort());
        link.Start();
        using var game = new TestGame(path);
        game.Read();
        link.SetWatched(true);
        link.Retain(0);
        link.Release(0);
        game.Read();
        var allocated = long.MaxValue;

        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var i = 0; i < 100; i++)
            {
                link.Retain(1);
                link.Release(1);
            }

            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Dispose(link, path);
        Assert.Equal(0, allocated);
    }
}
