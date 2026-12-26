using System.Buffers;
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Threading.Channels;

namespace GroveGames.Canopy.Host.Engines.Godot;

// The connection of one running game, which takes Canopy for its debugger.
internal sealed class GodotChannel : IDisposable
{
    public delegate void MessageHandler(GodotMessage message);

    private const int InitialSize = 1024 * 1024;
    private const int MaxMessage = 64 * 1024 * 1024;
    private const int MaxQueued = 1024;

    private readonly Socket _socket;
    private readonly MessageHandler _handler;
    private readonly Lock _writeLock;
    private readonly ArrayBufferWriter<byte> _writeBuffer;
    private readonly Channel<ArraySegment<byte>> _queue;
    private readonly TaskCompletionSource _closed;
    private int _lastNumber;
    private volatile int _disposed;

    public Task Closed => _closed.Task;

    // The handler runs on the channel's own thread.
    public GodotChannel(Socket socket, MessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentNullException.ThrowIfNull(handler);

        _socket = socket;
        _handler = handler;
        _writeLock = new Lock();
        _writeBuffer = new ArrayBufferWriter<byte>(256);
        _queue = Channel.CreateBounded<ArraySegment<byte>>(new BoundedChannelOptions(MaxQueued) { SingleReader = true });
        _closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public void Start()
    {
        new Thread(Read) { IsBackground = true, Name = "Godot" }.Start();
        _ = WriteAsync();
    }

    // Never waits, so input from the user cannot be held up by a game that hangs.
    public void Send(string name, params ReadOnlySpan<GodotValue> values)
    {
        Send(name, false, values);
    }

    // For the runner, which needs the number to keep them in order.
    public void SendCommand(string name, params ReadOnlySpan<GodotValue> values)
    {
        Send(name, true, values);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _queue.Writer.TryComplete();
        _socket.Dispose();
    }

    private void Send(string name, bool isNumbered, ReadOnlySpan<GodotValue> values)
    {
        lock (_writeLock)
        {
            _writeBuffer.ResetWrittenCount();
            GodotMessage.Write(_writeBuffer, name, isNumbered ? ++_lastNumber : null, values);
            var length = _writeBuffer.WrittenCount;
            var buffer = ArrayPool<byte>.Shared.Rent(length);
            _writeBuffer.WrittenSpan.CopyTo(buffer);

            if (_queue.Writer.TryWrite(new ArraySegment<byte>(buffer, 0, length)))
            {
                return;
            }

            ArrayPool<byte>.Shared.Return(buffer);
        }

        // The game has not read anything for a long time, or is gone.
        Dispose();
    }

    private async Task WriteAsync()
    {
        try
        {
            await foreach (var message in _queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                for (var sent = 0; sent < message.Count;)
                {
                    sent += await _socket.SendAsync(message[sent..], SocketFlags.None).ConfigureAwait(false);
                }

                ArrayPool<byte>.Shared.Return(message.Array!);
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // The game is gone, which the reading thread notices too.
        }
    }

    private void Read()
    {
        var buffer = new byte[InitialSize];

        try
        {
            while (ReadFully(buffer.AsSpan(0, GodotMessage.HeaderSize)))
            {
                var length = BinaryPrimitives.ReadInt32LittleEndian(buffer);

                if (length is < 0 or > MaxMessage)
                {
                    break;
                }

                if (length > buffer.Length)
                {
                    buffer = new byte[Math.Max(length, buffer.Length * 2)];
                }

                if (!ReadFully(buffer.AsSpan(0, length)))
                {
                    break;
                }

                _handler(GodotMessage.Parse(buffer.AsSpan(0, length)));
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            // Nothing follows.
        }

        Dispose();
        _closed.TrySetResult();
    }

    private bool ReadFully(Span<byte> buffer)
    {
        while (!buffer.IsEmpty)
        {
            var count = _socket.Receive(buffer);

            if (count == 0)
            {
                return false;
            }

            buffer = buffer[count..];
        }

        return true;
    }
}
