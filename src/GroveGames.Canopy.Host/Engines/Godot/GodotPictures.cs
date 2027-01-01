using System.Buffers.Binary;
using System.Net.Sockets;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Engines.Godot;

internal sealed class GodotPictures : IDisposable
{
    private const int HeaderSize = 4;
    private const int MaxPicture = 64 * 1024 * 1024;

    private readonly Socket _socket;
    private readonly FrameBuffer _frames;
    private readonly Action _received;
    private readonly TaskCompletionSource _closed;

    public Task Closed => _closed.Task;

    public GodotPictures(Socket socket, FrameBuffer frames, Action received)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(received);

        _socket = socket;
        _frames = frames;
        _received = received;
        _closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public void Start()
    {
        new Thread(Read) { IsBackground = true, Name = "Godot pictures" }.Start();
    }

    public void Dispose()
    {
        _socket.Dispose();
    }

    private void Read()
    {
        byte[] picture = [];
        Span<byte> header = stackalloc byte[HeaderSize];

        try
        {
            while (_socket.TryReceiveAll(header))
            {
                var length = BinaryPrimitives.ReadInt32LittleEndian(header);

                if (length is <= 0 or > MaxPicture)
                {
                    break;
                }

                if (picture.Length < length)
                {
                    picture = new byte[length];
                }

                if (!_socket.TryReceiveAll(picture.AsSpan(0, length)))
                {
                    break;
                }

                if (Nv12Picture.TryRead(picture.AsSpan(0, length), out _, out _, out _))
                {
                    _frames.Trade(ref picture, length);
                    _received();
                }
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
        }

        Dispose();
        _closed.TrySetResult();
    }
}
