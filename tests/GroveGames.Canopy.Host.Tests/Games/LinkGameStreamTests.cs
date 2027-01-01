using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Games;

public sealed unsafe partial class LinkGameStreamTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string Surface = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    private const int Bgra = 0x42475241;

    [LibraryImport(Surface)]
    private static partial nint IOSurfaceCreate(nint properties);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFNumberCreate(nint allocator, nint type, int* value);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFDictionaryCreate(nint allocator, nint* keys, nint* values, nint count, nint keyCallbacks, nint valueCallbacks);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint handle);

    private static nint CreateSurface(int width, int height)
    {
        var library = NativeLibrary.Load(Surface);
        var foundation = NativeLibrary.Load(CoreFoundation);
        string[] names = ["kIOSurfaceWidth", "kIOSurfaceHeight", "kIOSurfaceBytesPerElement", "kIOSurfacePixelFormat"];
        int[] numbers = [width, height, 4, Bgra];
        var keys = stackalloc nint[names.Length];
        var values = stackalloc nint[names.Length];

        for (var i = 0; i < names.Length; i++)
        {
            var number = numbers[i];
            keys[i] = *(nint*)NativeLibrary.GetExport(library, names[i]);
            values[i] = CFNumberCreate(0, 3, &number);
        }

        var properties = CFDictionaryCreate(0, keys, values, names.Length, NativeLibrary.GetExport(foundation, "kCFTypeDictionaryKeyCallBacks"), NativeLibrary.GetExport(foundation, "kCFTypeDictionaryValueCallBacks"));
        var surface = IOSurfaceCreate(properties);
        CFRelease(properties);
        return surface;
    }

    private sealed class TestSurfacePort : ISurfacePort
    {
        private readonly ConcurrentQueue<ImmutableArray<nint>> _incoming;
        private int _users;

        public ConcurrentQueue<ImmutableArray<nint>> Incoming => _incoming;
        public int Users => Volatile.Read(ref _users);

        public TestSurfacePort()
        {
            _incoming = new ConcurrentQueue<ImmutableArray<nint>>();
        }

        public bool TryReceive(TimeSpan timeout, out ImmutableArray<nint> handles)
        {
            if (!_incoming.TryDequeue(out handles))
            {
                return false;
            }

            Interlocked.Add(ref _users, handles.Length);
            return true;
        }

        public void Retain(nint handle)
        {
            Interlocked.Increment(ref _users);
        }

        public void Release(nint handle)
        {
            Interlocked.Decrement(ref _users);
        }

        public void Dispose()
        {
        }
    }

    private static void Send(Socket game, GameMessage message)
    {
        game.Send(MemoryMarshal.AsBytes(new ReadOnlySpan<GameMessage>(in message)));
    }

    private static GameMessage Read(Socket game)
    {
        Span<byte> buffer = stackalloc byte[GameMessage.Size];

        for (var read = 0; read < buffer.Length;)
        {
            var count = game.Receive(buffer[read..]);
            Assert.NotEqual(0, count);
            read += count;
        }

        return MemoryMarshal.Read<GameMessage>(buffer);
    }

    [Fact]
    [SupportedOSPlatform("macos")]
    public void Frames_OfTheGame_BecomePicturesAndGoBackWhileWatched()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip("Only a Mac has IOSurfaces.");
            return;
        }

        var path = $"/tmp/canopy-test-{Guid.NewGuid():N}/game.sock";
        var port = new TestSurfacePort();
        var link = new GameLink(path, port);
        var stream = new LinkGameStream(link);
        var size = default(GameSize);
        using var frameReady = new AutoResetEvent(false);
        stream.PictureReady += picture =>
        {
            size = new GameSize((int)AppleMedia.CVPixelBufferGetWidth(picture), (int)AppleMedia.CVPixelBufferGetHeight(picture));
            frameReady.Set();
        };
        stream.SetPaused(false);
        link.Start();
        var game = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 60000 };
        game.Connect(new UnixDomainSocketEndPoint(path));
        Read(game);
        ImmutableArray<nint> surfaces = [CreateSurface(320, 200), CreateSurface(320, 200), CreateSurface(320, 200)];
        port.Incoming.Enqueue(surfaces);
        Send(game, new GameMessage(GameMessageKind.Surfaces, 320, 200, 0, 0, 0));

        for (var i = 0; i < 6; i++)
        {
            Send(game, new GameMessage(GameMessageKind.Frame, (uint)(i % 3), 0, 0, 0, 0));
            Assert.True(frameReady.WaitOne(s_timeout));
            Assert.Equal(new GameSize(320, 200), size);
            var released = Read(game);
            Assert.Equal((GameMessageKind.Release, (uint)(i % 3)), (released.Kind, released.A));
        }

        Assert.True(stream.IsRunning);
        stream.SetPaused(true);
        Send(game, new GameMessage(GameMessageKind.Frame, 0, 0, 0, 0, 0));
        Assert.False(frameReady.WaitOne(50));
        Assert.Equal(0, game.Available);

        game.Dispose();
        Assert.True(SpinWait.SpinUntil(() => !stream.IsRunning, s_timeout));
        link.Dispose();
        stream.Dispose();
        Assert.Equal(0, port.Users);
        Directory.Delete(Path.GetDirectoryName(path)!);

        foreach (var surface in surfaces)
        {
            CFRelease(surface);
        }
    }
}
