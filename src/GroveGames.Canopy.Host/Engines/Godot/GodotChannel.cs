using System.Buffers;
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Threading.Channels;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Engines.Godot;

internal sealed class GodotChannel : IDisposable
{
    public delegate void MessageHandler(GodotMessage message);

    private const int InitialSize = 64 * 1024;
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

    public void Send(string name, params ReadOnlySpan<GodotValue> values)
    {
        Send(name, false, values);
    }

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
        }
    }

    private void Read()
    {
        var buffer = new byte[InitialSize];

        try
        {
            while (_socket.TryReceiveAll(buffer.AsSpan(0, GodotMessage.HeaderSize)))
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

                if (!_socket.TryReceiveAll(buffer.AsSpan(0, length)))
                {
                    break;
                }

                _handler(GodotMessage.Parse(buffer.AsSpan(0, length)));
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
        }

        Dispose();
        _closed.TrySetResult();
    }
}
