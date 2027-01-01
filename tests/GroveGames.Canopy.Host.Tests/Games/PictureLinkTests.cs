using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Games;

public sealed class PictureLinkTests
{
    private const int Width = 64;
    private const int Height = 32;
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    private sealed class TestGame : IDisposable
    {
        private readonly Socket _socket;

        public TestGame(TestFolder folder, string? secret = null)
        {
            if (!folder.UsesPort)
            {
                _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 60000 };
                _socket.Connect(new UnixDomainSocketEndPoint(folder.SocketPath));
                return;
            }

            var parts = File.ReadAllText(folder.PortPath).Split(' ');
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ReceiveTimeout = 60000 };
            _socket.Connect(new IPEndPoint(IPAddress.Loopback, int.Parse(parts[0], CultureInfo.InvariantCulture)));
            _socket.Send(Encoding.ASCII.GetBytes(secret ?? parts[1]));
        }

        public void Send(GameMessage message)
        {
            _socket.Send(MemoryMarshal.AsBytes(new ReadOnlySpan<GameMessage>(in message)));
        }

        public void SendPicture(byte[] picture)
        {
            Send(new GameMessage(GameMessageKind.Picture, (uint)picture.Length, 0, 0, 0, 0));
            _socket.Send(picture);
        }

        public GameMessage? Read()
        {
            Span<byte> buffer = stackalloc byte[GameMessage.Size];
            return _socket.TryReceiveAll(buffer) ? MemoryMarshal.Read<GameMessage>(buffer) : null;
        }

        public void Dispose()
        {
            _socket.Dispose();
        }
    }

    private sealed class TestFolder : IDisposable
    {
        private readonly string _path;
        private readonly bool _usesPort;

        public bool UsesPort => _usesPort;
        public string SocketPath => Path.Combine(_path, "game.sock");
        public string PortPath => Path.Combine(_path, "game.port");

        public TestFolder(bool usesPort)
        {
            _usesPort = usesPort;
            _path = Path.Combine(OperatingSystem.IsWindows() ? Path.GetTempPath() : "/tmp", $"canopy-test-{Guid.NewGuid():N}");
        }

        public PictureLink CreateLink()
        {
            return new PictureLink(SocketPath, PortPath, _usesPort);
        }

        public void Dispose()
        {
            Directory.Delete(_path, true);
        }
    }

    private static byte[] CreatePicture(byte light = 90)
    {
        var picture = new byte[Nv12Picture.GetLength(Height, Width)];
        picture.AsSpan().Fill(light);
        Nv12Picture.WriteHeader(picture, Width, Height, Width);
        return picture;
    }

    private static void Greet(TestGame game)
    {
        Assert.Equal(GameMessageKind.Welcome, game.Read()?.Kind);
        Assert.Equal(GameMessageKind.Pause, game.Read()?.Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TryTakeFrame_GameSendsPicture_IsThePicture(bool usesPort)
    {
        using var folder = new TestFolder(usesPort);
        using var link = folder.CreateLink();
        using var ready = new AutoResetEvent(false);
        link.FrameReady += () => ready.Set();
        link.Start();
        using var game = new TestGame(folder);
        var picture = CreatePicture();
        byte[] taken = [];

        Greet(game);
        game.Send(new GameMessage(GameMessageKind.Surfaces, Width, Height, 0, 0, 0));
        game.SendPicture(picture);

        Assert.True(ready.WaitOne(s_timeout));
        Assert.True(link.IsRunning);
        Assert.True(link.TryTakeFrame(ref taken, out var length));
        Assert.Equal(picture, taken[..length]);
    }

    [Fact]
    public void IsRunning_GameLeaves_IsFalse()
    {
        using var folder = new TestFolder(usesPort: true);
        using var link = folder.CreateLink();
        using var changed = new AutoResetEvent(false);
        link.RunningChanged += () => changed.Set();
        link.Start();

        using (var game = new TestGame(folder))
        {
            Greet(game);
            game.Send(new GameMessage(GameMessageKind.Surfaces, Width, Height, 0, 0, 0));
            Assert.True(changed.WaitOne(s_timeout));
            Assert.True(link.IsRunning);
        }

        Assert.True(changed.WaitOne(s_timeout));
        Assert.False(link.IsRunning);
        Assert.False(link.HasFrame);
    }

    [Fact]
    public void Start_WrongSecret_SendsNothingAndWaitsForTheGame()
    {
        using var folder = new TestFolder(usesPort: true);
        using var link = folder.CreateLink();
        link.Start();

        using (var stranger = new TestGame(folder, new string('0', 64)))
        {
            Assert.Null(stranger.Read());
        }

        using var game = new TestGame(folder);
        Greet(game);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(int.MaxValue)]
    public void Read_BrokenPicture_LeavesTheGame(int length)
    {
        using var folder = new TestFolder(usesPort: true);
        using var link = folder.CreateLink();
        link.Start();
        using var game = new TestGame(folder);
        Greet(game);

        game.Send(new GameMessage(GameMessageKind.Picture, (uint)length, 0, 0, 0, 0));
        game.Send(new GameMessage(GameMessageKind.Surfaces, Width, Height, 0, 0, 0));
        game.SendPicture(CreatePicture());

        Assert.Null(ReadToEnd(game));
        Assert.False(link.HasFrame);
    }

    [Fact]
    public void Send_Input_ReachesTheGame()
    {
        using var folder = new TestFolder(usesPort: true);
        using var link = folder.CreateLink();
        link.Start();
        using var game = new TestGame(folder);
        Greet(game);

        link.SendPointer(GamePointerPhase.Pressed, GamePointerButton.Right, 0.25, 0.75);
        link.SendKey(4, "a", true);
        link.SetPaused(false);

        var pointer = game.Read()!.Value;
        var key = game.Read()!.Value;
        var pause = game.Read()!.Value;
        Assert.Equal((GameMessageKind.Pointer, (uint)GamePointerPhase.Pressed, 0.25f, 0.75f), (pointer.Kind, pointer.A, pointer.X, pointer.Y));
        Assert.Equal((GameMessageKind.Key, 4u, 1u), (key.Kind, key.A, key.B));
        Assert.Equal((GameMessageKind.Pause, 0u), (pause.Kind, pause.A));
    }

    [Fact]
    public void Stop_ThenStart_TakesTheGameAgain()
    {
        using var folder = new TestFolder(usesPort: true);
        using var link = folder.CreateLink();
        link.Start();
        link.Stop();

        Assert.False(File.Exists(folder.PortPath));
        link.Start();

        using var game = new TestGame(folder);
        Greet(game);
    }

    [Fact]
    public void Read_ManyPictures_DoesNotAllocate()
    {
        using var folder = new TestFolder(usesPort: true);
        using var link = folder.CreateLink();
        using var ready = new AutoResetEvent(false);
        var allocated = 0L;
        link.FrameReady += () =>
        {
            allocated = GC.GetAllocatedBytesForCurrentThread();
            ready.Set();
        };
        link.Start();
        using var game = new TestGame(folder);
        Greet(game);
        var picture = CreatePicture();

        for (var count = 0; count < 10; count++)
        {
            game.SendPicture(picture);
            Assert.True(ready.WaitOne(s_timeout));
        }

        var before = allocated;

        for (var count = 0; count < 100; count++)
        {
            game.SendPicture(picture);
            Assert.True(ready.WaitOne(s_timeout));
        }

        Assert.Equal(before, allocated);
    }

    private static GameMessage? ReadToEnd(TestGame game)
    {
        try
        {
            return game.Read();
        }
        catch (SocketException)
        {
            return null;
        }
    }
}
