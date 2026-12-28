using System.Buffers.Binary;
using System.Net.WebSockets;

namespace GroveGames.Canopy.Host.Remote;

// Messages to and from one paired device. One reader at a time, any number of writers.
public sealed class RemoteConnection : IAsyncDisposable
{
    private const int HeaderSize = 4;
    private const int InitialSize = 4 * 1024;
    private const int MaxFirstMessage = 4 * 1024;
    private const int MaxMessage = 16 * 1024 * 1024;

    private readonly Stream _stream;
    private readonly string _fingerprint;
    private readonly SemaphoreSlim _sendGate;
    private readonly TaskCompletionSource _closed;
    private readonly byte[] _receiveHeader;
    private byte[] _receiveBuffer;
    private byte[] _sendBuffer;
    private string _name;
    private int _maxMessage;
    private bool _takesVideo;
    private volatile int _disposed;

    public string Fingerprint => _fingerprint;
    public string Name => _name;
    public Task Closed => _closed.Task;
    public bool TakesVideo => _takesVideo;

    internal RemoteConnection(Stream stream, string fingerprint)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrEmpty(fingerprint);

        _stream = stream;
        _fingerprint = fingerprint;
        _sendGate = new SemaphoreSlim(1);
        _closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _receiveHeader = new byte[HeaderSize];
        _receiveBuffer = new byte[InitialSize];
        _sendBuffer = new byte[InitialSize];
        _name = string.Empty;
        _maxMessage = MaxFirstMessage;
    }

    // Throws IOException when the other side is gone.
    public ValueTask SendAsync(ReadOnlyMemory<byte> message, CancellationToken cancellationToken)
    {
        return SendAsync(message, default, cancellationToken);
    }

    // Sends both parts as one message.
    public async ValueTask SendAsync(ReadOnlyMemory<byte> start, ReadOnlyMemory<byte> rest, CancellationToken cancellationToken)
    {
        var length = start.Length + rest.Length;
        ArgumentOutOfRangeException.ThrowIfZero(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, MaxMessage);
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        await _sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var size = HeaderSize + length;
            EnsureSize(ref _sendBuffer, size);
            BinaryPrimitives.WriteInt32LittleEndian(_sendBuffer, length);
            start.Span.CopyTo(_sendBuffer.AsSpan(HeaderSize));
            rest.Span.CopyTo(_sendBuffer.AsSpan(HeaderSize + start.Length));

            // Half a message would garble all that follow, so a send that began is not cancelled.
            await _stream.WriteAsync(_sendBuffer.AsMemory(0, size), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is WebSocketException or ObjectDisposedException or NotSupportedException)
        {
            throw new IOException("The connection is closed.", exception);
        }
        finally
        {
            _sendGate.Release();
        }
    }

    // The memory is valid until the next call. Empty means the connection ended.
    public async ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _stream.ReadExactlyAsync(_receiveHeader, cancellationToken).ConfigureAwait(false);
            var length = BinaryPrimitives.ReadInt32LittleEndian(_receiveHeader);

            if (length <= 0 || length > _maxMessage)
            {
                return default;
            }

            EnsureSize(ref _receiveBuffer, length);
            await _stream.ReadExactlyAsync(_receiveBuffer.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
            return _receiveBuffer.AsMemory(0, length);
        }
        catch (Exception exception) when (exception is IOException or WebSocketException or ObjectDisposedException or NotSupportedException)
        {
            return default;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or WebSocketException or ObjectDisposedException or NotSupportedException)
        {
            // It was already gone.
        }

        _closed.TrySetResult();
    }

    // Until then the other side is a stranger and may send only little.
    internal void Accept(string name, bool takesVideo = false)
    {
        _name = name;
        _takesVideo = takesVideo;
        _maxMessage = MaxMessage;
    }

    private static void EnsureSize(ref byte[] buffer, int size)
    {
        if (buffer.Length < size)
        {
            buffer = new byte[Math.Max(size, buffer.Length * 2)];
        }
    }
}
