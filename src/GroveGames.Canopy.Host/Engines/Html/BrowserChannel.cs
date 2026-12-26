using System.Buffers;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace GroveGames.Canopy.Host.Engines.Html;

// Talks to a browser in its DevTools protocol. Every message ends with a zero byte.
internal sealed class BrowserChannel : IDisposable
{
    public delegate void MessageHandler(BrowserMessage message);

    private const int InitialSize = 256 * 1024;
    private const int MaxQueued = 1024;

    private readonly Stream _input;
    private readonly Stream _output;
    private readonly MessageHandler _handler;
    private readonly Lock _writeLock;
    private readonly ArrayBufferWriter<byte> _writeBuffer;
    private readonly Utf8JsonWriter _writer;
    private readonly Channel<ArraySegment<byte>> _queue;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _answers;
    private readonly TaskCompletionSource _closed;
    private string _session;
    private long _lastId;
    private volatile int _disposed;

    public Task Closed => _closed.Task;

    // The handler runs on the channel's own thread.
    public BrowserChannel(Stream input, Stream output, MessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(handler);

        _input = input;
        _output = output;
        _handler = handler;
        _writeLock = new Lock();
        _writeBuffer = new ArrayBufferWriter<byte>(InitialSize);
        _writer = new Utf8JsonWriter(_writeBuffer);
        _queue = Channel.CreateBounded<ArraySegment<byte>>(new BoundedChannelOptions(MaxQueued) { SingleReader = true });
        _answers = new ConcurrentDictionary<long, TaskCompletionSource<JsonElement>>();
        _closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _session = string.Empty;
    }

    public void Start()
    {
        new Thread(Read) { IsBackground = true, Name = "Browser" }.Start();
        _ = WriteAsync();
    }

    // The page all further commands are for.
    public void SetSession(string session)
    {
        _session = session;
    }

    // Never waits, so input from the user cannot be held up by a browser that hangs.
    public void Send(string method)
    {
        Send(method, 0, static (_, _) => { });
    }

    public void Send<T>(string method, T state, Action<Utf8JsonWriter, T> writeParameters)
    {
        Enqueue(Interlocked.Increment(ref _lastId), method, state, writeParameters);
    }

    // Undefined when the browser refused the command.
    public async Task<JsonElement> AskAsync<T>(string method, T state, Action<Utf8JsonWriter, T> writeParameters, CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _lastId);
        var answer = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _answers[id] = answer;
        Enqueue(id, method, state, writeParameters);

        if (await Task.WhenAny(answer.Task, Closed).WaitAsync(cancellationToken).ConfigureAwait(false) == Closed)
        {
            throw new IOException("The browser closed.");
        }

        return await answer.Task.ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _queue.Writer.TryComplete();
        _output.Dispose();
    }

    private void Enqueue<T>(long id, string method, T state, Action<Utf8JsonWriter, T> writeParameters)
    {
        ArraySegment<byte> message;

        lock (_writeLock)
        {
            _writeBuffer.ResetWrittenCount();
            _writer.Reset();
            _writer.WriteStartObject();
            _writer.WriteNumber("id"u8, id);
            _writer.WriteString("method"u8, method);

            if (_session.Length > 0)
            {
                _writer.WriteString("sessionId"u8, _session);
            }

            _writer.WriteStartObject("params"u8);
            writeParameters(_writer, state);
            _writer.WriteEndObject();
            _writer.WriteEndObject();
            _writer.Flush();
            var length = _writeBuffer.WrittenCount;
            var buffer = ArrayPool<byte>.Shared.Rent(length + 1);
            _writeBuffer.WrittenSpan.CopyTo(buffer);
            buffer[length] = 0;
            message = new ArraySegment<byte>(buffer, 0, length + 1);

            if (_queue.Writer.TryWrite(message))
            {
                return;
            }
        }

        // The browser has not read anything for a long time, or is gone.
        ArrayPool<byte>.Shared.Return(message.Array!);
        Dispose();
    }

    private async Task WriteAsync()
    {
        try
        {
            await foreach (var message in _queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                await _output.WriteAsync(message).ConfigureAwait(false);
                ArrayPool<byte>.Shared.Return(message.Array!);
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The browser is gone, which the reading thread notices too.
        }
    }

    private void Read()
    {
        var buffer = new byte[InitialSize];
        var length = 0;

        try
        {
            while (_input.Read(buffer, length, buffer.Length - length) is > 0 and var count)
            {
                var start = 0;
                var search = length;
                length += count;

                while (buffer.AsSpan(search, length - search).IndexOf((byte)0) is >= 0 and var end)
                {
                    Handle(BrowserMessage.Parse(buffer.AsSpan(start, search + end - start)));
                    start = search + end + 1;
                    search = start;
                }

                buffer.AsSpan(start, length - start).CopyTo(buffer);
                length -= start;

                if (length == buffer.Length)
                {
                    Array.Resize(ref buffer, buffer.Length * 2);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or JsonException)
        {
            // Nothing sensible can follow.
        }

        Dispose();
        _closed.TrySetResult();
    }

    private void Handle(BrowserMessage message)
    {
        if (message.Id == 0)
        {
            _handler(message);
            return;
        }

        if (_answers.TryRemove(message.Id, out var answer))
        {
            answer.TrySetResult(message.Content.IsEmpty ? default : JsonElement.Parse(message.Content));
        }
    }
}
