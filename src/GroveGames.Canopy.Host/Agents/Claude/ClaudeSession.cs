using System.Buffers;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Threading.Channels;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal sealed class ClaudeSession : IAgentSession
{
    private const int EventCapacity = 1024;
    private static readonly TimeSpan s_exitTimeout = TimeSpan.FromSeconds(2);

    private readonly Process _process;
    private readonly ClaudeStreamParser _parser;
    private readonly Channel<AgentEvent> _events;
    private readonly ArrayBufferWriter<byte> _output;
    private readonly SemaphoreSlim _writeLock;
    private readonly CancellationTokenSource _disposeSource;
    private readonly Task _readTask;
    private readonly Task _errorTask;
    private volatile string _lastError;
    private int _interruptCount;
    private volatile int _disposed;

    public ChannelReader<AgentEvent> Events => _events.Reader;

    public ClaudeSession(ProcessStartInfo startInfo, AgentUsage usage, string mode = "")
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        ArgumentNullException.ThrowIfNull(usage);

        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.UseShellExecute = false;
        _process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Could not start {startInfo.FileName}.");
        _parser = new ClaudeStreamParser(usage, mode);
        _events = Channel.CreateBounded<AgentEvent>(new BoundedChannelOptions(EventCapacity) { SingleReader = true, SingleWriter = true });
        _output = new ArrayBufferWriter<byte>();
        _writeLock = new SemaphoreSlim(1, 1);
        _disposeSource = new CancellationTokenSource();
        _lastError = string.Empty;
        _errorTask = ReadErrorsAsync();
        _readTask = ReadAsync(_disposeSource.Token);
    }

    public Task SendAsync(string text, ImmutableArray<string> files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);

        return WriteAsync(output => ClaudeRequest.WritePrompt(output, text, files), cancellationToken);
    }

    public async Task<bool> GiveAsync(string id, string text, ImmutableArray<string> files, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(text);

        if (!_parser.TakesMessages)
        {
            return false;
        }

        await WriteAsync(output => ClaudeRequest.WritePrompt(output, text, files, id), cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> TakeBackAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        var taken = _parser.ExpectTakeBack(id);

        if (_readTask.IsCompleted)
        {
            return false;
        }

        await WriteAsync(output => ClaudeRequest.WriteTakeBack(output, id), cancellationToken).ConfigureAwait(false);
        return await taken.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task InterruptAsync(CancellationToken cancellationToken)
    {
        var id = Interlocked.Increment(ref _interruptCount);
        return WriteAsync(output => ClaudeRequest.WriteInterrupt(output, id), cancellationToken);
    }

    public Task AnswerAsync(string permissionId, AgentPermissionAnswer answer, CancellationToken cancellationToken)
    {
        if (!_parser.TryTakePermission(permissionId, out var request))
        {
            return Task.CompletedTask;
        }

        return WriteAsync(output => ClaudeRequest.WriteAnswer(output, permissionId, request, answer), cancellationToken);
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
            _process.Kill(entireProcessTree: true);
        }

        await _readTask.ConfigureAwait(false);
        await _errorTask.ConfigureAwait(false);
        _process.Dispose();
        _disposeSource.Dispose();
    }

    private async Task WriteAsync(Action<ArrayBufferWriter<byte>> write, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            _output.ResetWrittenCount();
            write(_output);
            var input = _process.StandardInput.BaseStream;
            await input.WriteAsync(_output.WrittenMemory, cancellationToken).ConfigureAwait(false);
            await input.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task AskUsageAsync(CancellationToken cancellationToken)
    {
        try
        {
            await WriteAsync(static output => ClaudeRequest.WriteUsage(output), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        var reader = PipeReader.Create(_process.StandardOutput.BaseStream);
        var events = new List<AgentEvent>();

        try
        {
            while (true)
            {
                var result = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                var buffer = result.Buffer;

                while (TryReadLine(ref buffer, out var line))
                {
                    events.Clear();
                    _parser.Parse(line, events);

                    foreach (var agentEvent in events)
                    {
                        await _events.Writer.WriteAsync(agentEvent, cancellationToken).ConfigureAwait(false);

                        if (agentEvent.Kind == AgentEventKind.TurnCompleted)
                        {
                            _ = AskUsageAsync(cancellationToken);
                        }
                    }
                }

                reader.AdvanceTo(buffer.Start, buffer.End);

                if (result.IsCompleted)
                {
                    break;
                }
            }

            await _errorTask.ConfigureAwait(false);
            await _events.Writer.WriteAsync(AgentEvent.Stopped(_lastError), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
        }
        finally
        {
            await reader.CompleteAsync().ConfigureAwait(false);
            _parser.EndTakeBacks();
            _events.Writer.TryComplete();
        }
    }

    private async Task ReadErrorsAsync()
    {
        while (await _process.StandardError.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                _lastError = line;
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
