using System.Buffers.Binary;
using System.Net.Sockets;
using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Engines.Godot;

// The connection a running game sends its pictures over: the length of a JPEG, then the JPEG.
internal sealed class GodotPictures : IDisposable
{
    private const int HeaderSize = 4;
    private const int InitialSize = 1024 * 1024;
    private const int MaxPicture = 64 * 1024 * 1024;

    private readonly Socket _socket;
    private readonly FrameBuffer _frames;
    private readonly Action _received;
    private readonly TaskCompletionSource _closed;

    public Task Closed => _closed.Task;

    // Pictures are written and told from the connection's own thread.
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
        var buffer = new byte[InitialSize];

        try
        {
            while (_socket.TryReceiveAll(buffer.AsSpan(0, HeaderSize)))
            {
                var length = BinaryPrimitives.ReadInt32LittleEndian(buffer);

                if (length is <= 0 or > MaxPicture)
                {
                    break;
                }

                if (length > buffer.Length)
                {
                    buffer = new byte[Math.Max(length, buffer.Length * 2)];
                }

                if (!_socket.TryReceiveAll(buffer.AsSpan(0, length)))
                {
                    break;
                }

                _frames.Write(buffer.AsSpan(0, length));
                _received();
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // The game is gone, which its process tells.
        }

        Dispose();
        _closed.TrySetResult();
    }
}
