using System.Buffers;
using System.Globalization;
using System.Text.Json;
using GroveGames.Canopy.Events;
using GroveGames.Canopy.Processes;
using Microsoft.Extensions.Logging;

namespace GroveGames.Canopy.Agents.ClaudeCode;

/// <summary>
/// One long-lived <c>claude -p</c> process in stream-json mode. Prompts are queued while a turn runs;
/// interrupts use the CLI's <c>control_request</c> and fall back to killing the process tree; if the
/// process exits, the next prompt starts it again with <c>--resume</c>.
/// </summary>
internal sealed partial class ClaudeCodeAgent : IAgent
{
    private const int MaxQueuedPrompts = 16;

    private readonly ClaudeCodeAgentOptions _options;
    private readonly AgentContext _context;
    private readonly IProcessHost _processHost;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly int _maxEventBytes;
    private readonly SemaphoreSlim _gate;
    private readonly Queue<AgentPrompt> _queue;
    private readonly List<CanopyEvent> _parsed;
    private readonly CancellationTokenSource _disposeSource;
    private ClaudeStreamParser? _parser;
    private IHostedProcess? _process;
    private Task _processLoop;
    private string? _resumeSessionId;
    private volatile string? _sessionId;
    private volatile AgentState _state;
    private bool _turnInProgress;
    private bool _killRequested;
    private long _turnGeneration;
    private long _interruptCount;
    private volatile int _disposed;

    public ClaudeCodeAgent(
        ClaudeCodeAgentOptions options,
        AgentContext context,
        IProcessHost processHost,
        TimeProvider timeProvider,
        int maxEventBytes,
        ILogger logger)
    {
        _options = options;
        _context = context;
        _processHost = processHost;
        _timeProvider = timeProvider;
        _maxEventBytes = maxEventBytes;
        _logger = logger;
        _gate = new SemaphoreSlim(1, 1);
        _queue = new Queue<AgentPrompt>();
        _parsed = new List<CanopyEvent>();
        _disposeSource = new CancellationTokenSource();
        _processLoop = Task.CompletedTask;
        _state = AgentState.Stopped;
    }

    public AgentState State => _state;

    public string? SessionId => _sessionId;

    public async ValueTask StartAsync(string? resumeSessionId, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_parser is not null)
            {
                throw new InvalidOperationException("The agent has already been started.");
            }

            _parser = new ClaudeStreamParser(_context.WorkingDirectory, _maxEventBytes, resumeSessionId is not null);
            _resumeSessionId = resumeSessionId;

            if (_options.SkipsPermissionChecks())
            {
                Publish(LogLevel.Warning, "Claude Code is configured to skip permission checks. Anyone who can open Canopy can run any command on this machine.");
            }

            StartProcess();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask SendAsync(AgentPrompt prompt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_parser is null)
            {
                throw new InvalidOperationException("The agent has not been started.");
            }

            if (_turnInProgress && _queue.Count >= MaxQueuedPrompts)
            {
                Publish(LogLevel.Warning, "Too many prompts are waiting. Wait for the current turn to finish and send it again.");
                return;
            }

            _context.Events.Publish(new PromptSubmitted(prompt.Text));

            if (_process is null)
            {
                StartProcess();
            }

            if (_turnInProgress)
            {
                _queue.Enqueue(prompt);
                return;
            }

            await WritePromptAsync(_process!, prompt, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask InterruptAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (!_turnInProgress || _process is not { } process)
            {
                return;
            }

            DropQueuedPrompts();

            var requestId = string.Create(CultureInfo.InvariantCulture, $"canopy-interrupt-{++_interruptCount}");
            await process.WriteLineAsync(CreateInterruptRequest(requestId), cancellationToken).ConfigureAwait(false);
            _ = KillIfStillRunningAsync(process, _turnGeneration);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _disposeSource.CancelAsync().ConfigureAwait(false);

        Task processLoop;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _process?.Kill();
            processLoop = _processLoop;
        }
        finally
        {
            _gate.Release();
        }

        await processLoop.ConfigureAwait(false);

        // _gate and _disposeSource are left for the GC: a timed-out interrupt check may still touch them.
    }

    internal static byte[] CreateUserMessage(string text)
    {
        var buffer = new ArrayBufferWriter<byte>(128 + text.Length);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "user"u8);
            writer.WriteStartObject("message"u8);
            writer.WriteString("role"u8, "user"u8);
            writer.WriteStartArray("content"u8);
            writer.WriteStartObject();
            writer.WriteString("type"u8, "text"u8);
            writer.WriteString("text"u8, text);
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    internal static byte[] CreateInterruptRequest(string requestId)
    {
        var buffer = new ArrayBufferWriter<byte>(128);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "control_request"u8);
            writer.WriteString("request_id"u8, requestId);
            writer.WriteStartObject("request"u8);
            writer.WriteString("subtype"u8, "interrupt"u8);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    // Caller holds _gate.
    private void StartProcess()
    {
        SetState(AgentState.Starting);

        var spec = new ProcessSpec(
            _options.ExecutablePath,
            ClaudeCodeArguments.Build(_options, _sessionId ?? _resumeSessionId, _context.Instructions))
        {
            WorkingDirectory = _context.WorkingDirectory,
        };

        IHostedProcess process;
        try
        {
            process = _processHost.Start(spec);
        }
        catch
        {
            SetState(AgentState.Stopped);
            throw;
        }

        _process = process;
        _killRequested = false;
        _processLoop = RunProcessAsync(process);
        SetState(AgentState.Idle);
    }

    // Caller holds _gate.
    private async ValueTask WritePromptAsync(IHostedProcess process, AgentPrompt prompt, CancellationToken cancellationToken)
    {
        await process.WriteLineAsync(CreateUserMessage(prompt.Text), cancellationToken).ConfigureAwait(false);
        _turnInProgress = true;
        SetState(AgentState.Working);
    }

    private async Task RunProcessAsync(IHostedProcess process)
    {
        var exitCode = -1;
        try
        {
            var errors = PumpStandardErrorAsync(process);
            await PumpStandardOutputAsync(process).ConfigureAwait(false);
            await errors.ConfigureAwait(false);
            exitCode = await process.Exited.ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            LogPumpFailed(_logger, exception);
            process.Kill();
        }

        await OnProcessExitedAsync(process, exitCode).ConfigureAwait(false);
    }

    private async Task PumpStandardOutputAsync(IHostedProcess process)
    {
        await foreach (var line in process.StandardOutput.ReadAllAsync().ConfigureAwait(false))
        {
            _parsed.Clear();
            if (_parser!.Parse(line.Span, _parsed) == ParseOutcome.Malformed)
            {
                LogMalformedLine(_logger, line.Length);
            }

            foreach (var canopyEvent in _parsed)
            {
                if (canopyEvent is AgentSessionStarted started)
                {
                    _sessionId = started.SessionId;
                }

                _context.Events.Publish(canopyEvent);

                if (canopyEvent is AgentTurnCompleted)
                {
                    await OnTurnCompletedAsync(process).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task PumpStandardErrorAsync(IHostedProcess process)
    {
        await foreach (var line in process.StandardError.ReadAllAsync().ConfigureAwait(false))
        {
            var text = System.Text.Encoding.UTF8.GetString(line.Span);
            if (!string.IsNullOrWhiteSpace(text))
            {
                Publish(LogLevel.Information, text.Length <= _maxEventBytes / 3 ? text : text[..(_maxEventBytes / 3)]);
            }
        }
    }

    private async Task OnTurnCompletedAsync(IHostedProcess process)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_process != process || _disposed != 0)
            {
                return;
            }

            _turnInProgress = false;
            _turnGeneration++;

            if (_queue.TryDequeue(out var next))
            {
                try
                {
                    await WritePromptAsync(process, next, CancellationToken.None).ConfigureAwait(false);
                    return;
                }
                catch (IOException exception)
                {
                    // The process is going away; its exit is handled by RunProcessAsync.
                    LogPumpFailed(_logger, exception);
                }
            }

            SetState(AgentState.Idle);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task OnProcessExitedAsync(IHostedProcess process, int exitCode)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_process != process)
            {
                return;
            }

            _process = null;
            var wasWorking = _turnInProgress;
            _turnInProgress = false;
            _turnGeneration++;

            if (_disposed != 0)
            {
                _queue.Clear();
                return;
            }

            if (wasWorking)
            {
                _context.Events.Publish(new AgentTurnCompleted(true, null, null, null));
            }

            if (!_killRequested)
            {
                Publish(
                    wasWorking ? LogLevel.Error : LogLevel.Warning,
                    string.Create(CultureInfo.InvariantCulture, $"Claude Code exited with code {exitCode}. It starts again with the next prompt."));
            }

            DropQueuedPrompts();
            SetState(AgentState.Stopped);
        }
        finally
        {
            _gate.Release();
            await process.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task KillIfStillRunningAsync(IHostedProcess process, long turnGeneration)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(_options.InterruptTimeoutSeconds), _timeProvider, _disposeSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_process == process && _turnInProgress && _turnGeneration == turnGeneration && _disposed == 0)
            {
                _killRequested = true;
                Publish(LogLevel.Warning, "Claude Code didn't stop in time, so it was restarted. The conversation continues with the next prompt.");
                process.Kill();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    // Caller holds _gate.
    private void DropQueuedPrompts()
    {
        var dropped = _queue.Count;
        if (dropped == 0)
        {
            return;
        }

        _queue.Clear();
        Publish(
            LogLevel.Information,
            string.Create(CultureInfo.InvariantCulture, $"Dropped {dropped} waiting prompt{(dropped == 1 ? string.Empty : "s")}."));
    }

    private void SetState(AgentState state)
    {
        if (_state == state)
        {
            return;
        }

        _state = state;
        _context.Events.Publish(new AgentStateChanged(state, _sessionId));
    }

    private void Publish(LogLevel level, string text)
    {
        _context.Events.Publish(new LogEmitted(level, ClaudeStreamParser.Source, text));
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Ignored a non-JSON line from Claude Code ({Length} bytes).")]
    private static partial void LogMalformedLine(ILogger logger, int length);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading from Claude Code failed.")]
    private static partial void LogPumpFailed(ILogger logger, Exception exception);
}
