using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipelines;
using System.Text.Json;

namespace GroveGames.Canopy.Host.Agents.Acp;

internal sealed class AcpConnection : IAsyncDisposable
{
    private const int MethodNotFound = -32601;
    private static readonly TimeSpan s_exitTimeout = TimeSpan.FromMilliseconds(200);

    private readonly Process _process;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<AcpResponse>> _requests;
    private readonly ArrayBufferWriter<byte> _output;
    private readonly SemaphoreSlim _writeLock;
    private readonly CancellationTokenSource _disposeSource;
    private readonly Task _readTask;
    private readonly Task _errorTask;
    private volatile Func<JsonElement, ValueTask>? _receive;
    private volatile string _error;
    private long _lastId;
    private volatile bool _isClosed;
    private volatile int _disposed;

    public Task Completion => _readTask;
    public string Error => _error;

    public AcpConnection(ProcessStartInfo startInfo)
    {
        ArgumentNullException.ThrowIfNull(startInfo);

        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.UseShellExecute = false;
        _process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Could not start {startInfo.FileName}.");
        _requests = new ConcurrentDictionary<long, TaskCompletionSource<AcpResponse>>();
        _output = new ArrayBufferWriter<byte>();
        _writeLock = new SemaphoreSlim(1, 1);
        _disposeSource = new CancellationTokenSource();
        _error = string.Empty;
        _errorTask = ReadErrorsAsync();
        _readTask = ReadAsync(_disposeSource.Token);
    }

    public void Receive(Func<JsonElement, ValueTask> receive)
    {
        ArgumentNullException.ThrowIfNull(receive);

        _receive = receive;
    }

    public async Task<AcpResponse> RequestAsync(string method, Action<Utf8JsonWriter> write, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        ArgumentNullException.ThrowIfNull(write);

        var id = Interlocked.Increment(ref _lastId);
        var completion = new TaskCompletionSource<AcpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _requests[id] = completion;

        try
        {
            await WriteAsync(
                writer =>
                {
                    writer.WriteNumber("id"u8, id);
                    writer.WriteString("method"u8, method);
                    writer.WriteStartObject("params"u8);
                    write(writer);
                    writer.WriteEndObject();
                },
                cancellationToken).ConfigureAwait(false);

            return _isClosed ? AcpResponse.Closed(_error) : await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _requests.TryRemove(id, out _);
        }
    }

    public Task NotifyAsync(string method, Action<Utf8JsonWriter> write, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(method);
        ArgumentNullException.ThrowIfNull(write);

        return WriteAsync(
            writer =>
            {
                writer.WriteString("method"u8, method);
                writer.WriteStartObject("params"u8);
                write(writer);
                writer.WriteEndObject();
            },
            cancellationToken);
    }

    public Task AnswerAsync(string id, Action<Utf8JsonWriter> write, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(write);

        return WriteAsync(
            writer =>
            {
                writer.WritePropertyName("id"u8);
                writer.WriteRawValue(id);
                writer.WriteStartObject("result"u8);
                write(writer);
                writer.WriteEndObject();
            },
            cancellationToken);
    }

    public Task RefuseAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        return WriteAsync(
            writer =>
            {
                writer.WritePropertyName("id"u8);
                writer.WriteRawValue(id);
                writer.WriteStartObject("error"u8);
                writer.WriteNumber("code"u8, MethodNotFound);
                writer.WriteString("message"u8, "Not supported by Canopy."u8);
                writer.WriteEndObject();
            },
            cancellationToken);
    }

    public void Kill()
    {
        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        await _disposeSource.CancelAsync().ConfigureAwait(false);

        try
        {
            _process.StandardInput.Close();
            using var timeout = new CancellationTokenSource(s_exitTimeout);
            await _process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            Kill();
        }

        await _readTask.ConfigureAwait(false);
        await _errorTask.ConfigureAwait(false);
        _process.Dispose();
        _disposeSource.Dispose();
    }

    private async Task WriteAsync(Action<Utf8JsonWriter> write, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            _output.ResetWrittenCount();

            using (var writer = new Utf8JsonWriter(_output))
            {
                writer.WriteStartObject();
                writer.WriteString("jsonrpc"u8, "2.0"u8);
                write(writer);
                writer.WriteEndObject();
            }

            _output.Write("\n"u8);
            var input = _process.StandardInput.BaseStream;
            await input.WriteAsync(_output.WrittenMemory, cancellationToken).ConfigureAwait(false);
            await input.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException)
        {
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        var reader = PipeReader.Create(_process.StandardOutput.BaseStream);

        try
        {
            while (true)
            {
                var result = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                var buffer = result.Buffer;

                while (TryReadLine(ref buffer, out var line))
                {
                    await HandleAsync(line).ConfigureAwait(false);
                }

                reader.AdvanceTo(buffer.Start, buffer.End);

                if (result.IsCompleted)
                {
                    break;
                }
            }

            await _errorTask.ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
        }
        finally
        {
            await reader.CompleteAsync().ConfigureAwait(false);
            _isClosed = true;

            foreach (var request in _requests.Values)
            {
                request.TrySetResult(AcpResponse.Closed(_error));
            }
        }
    }

    private async ValueTask HandleAsync(ReadOnlySequence<byte> line)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return;
        }

        using (document)
        {
            var root = document.RootElement;

            if (AgentJson.Has(root, "method"u8))
            {
                if (_receive is { } receive)
                {
                    await receive(root).ConfigureAwait(false);
                }
            }
            else if (AgentJson.Get(root, "id"u8) is { ValueKind: JsonValueKind.Number } id
                && long.TryParse(id.GetRawText(), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && _requests.TryGetValue(number, out var request))
            {
                request.TrySetResult(AcpResponse.Read(root));
            }
        }
    }

    private async Task ReadErrorsAsync()
    {
        while (await _process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (_error.Length == 0 && line.Contains("error", StringComparison.OrdinalIgnoreCase))
            {
                _error = line.Trim();
            }
        }
    }

    private static bool TryReadLine(ref ReadOnlySequence<byte> buffer, out ReadOnlySequence<byte> line)
    {
        if (buffer.PositionOf((byte)'\n') is not { } end)
        {
            line = default;
            return false;
        }

        line = buffer.Slice(0, end);
        buffer = buffer.Slice(buffer.GetPosition(1, end));
        return true;
    }
}
