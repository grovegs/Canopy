using System.Buffers;
using System.IO.Pipelines;
using Porta.Pty;

namespace GroveGames.Canopy.Host.Terminals;

public sealed class TerminalSession : IAsyncDisposable
{
    private const int ReadBufferSize = 64 * 1024;
    private const string TerminalType = "xterm-256color";
    private const string FallbackLanguage = "en_US.UTF-8";

    private static readonly TimeSpan s_drainTimeout = TimeSpan.FromSeconds(1);

    private readonly IPtyConnection _connection;
    private readonly Pipe _input;
    private readonly Lock _inputLock;
    private readonly TaskCompletionSource<int> _exited;
    private readonly CancellationTokenSource _disposeSource;
    private Task _pumps;
    private volatile int _started;
    private volatile int _disposed;

    public Task<int> Exited => _exited.Task;

    private TerminalSession(IPtyConnection connection)
    {
        _connection = connection;
        _input = new Pipe(new PipeOptions(pauseWriterThreshold: 0));
        _inputLock = new Lock();
        _exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _disposeSource = new CancellationTokenSource();
        _pumps = Task.CompletedTask;
        _connection.ProcessExited += OnProcessExited;

        if (_connection.WaitForExit(0))
        {
            _exited.TrySetResult(_connection.ExitCode);
        }
    }

    public static async Task<TerminalSession> StartAsync(TerminalCommand command, int columns, int rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);

        var language = Environment.GetEnvironmentVariable("LANG");
        var options = new PtyOptions
        {
            Name = "Canopy",
            App = command.FileName,
            CommandLine = [.. command.Arguments],
            Cwd = command.WorkingDirectory,
            Cols = columns,
            Rows = rows,
            Environment = new Dictionary<string, string>
            {
                ["TERM"] = TerminalType,
                ["COLORTERM"] = "truecolor",
                ["TERM_PROGRAM"] = "Canopy",
                ["LANG"] = string.IsNullOrEmpty(language) ? FallbackLanguage : language
            }
        };

        return new TerminalSession(await PtyProvider.SpawnAsync(options, cancellationToken).ConfigureAwait(false));
    }

    public void Start(Func<ReadOnlyMemory<byte>, ValueTask> onOutput)
    {
        ArgumentNullException.ThrowIfNull(onOutput);
        ObjectDisposedException.ThrowIf(_disposed == 1, this);

        if (Interlocked.Exchange(ref _started, 1) == 1)
        {
            throw new InvalidOperationException("The session has already been started.");
        }

        _pumps = Task.WhenAll(Task.Run(() => PumpOutputAsync(onOutput)), Task.Run(PumpInputAsync));
    }

    public void Write(ReadOnlySpan<byte> data)
    {
        lock (_inputLock)
        {
            if (_disposed == 1)
            {
                return;
            }

            _input.Writer.Write(data);
            _ = _input.Writer.FlushAsync(CancellationToken.None);
        }
    }

    public void Resize(int columns, int rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);

        if (_disposed == 1 || _exited.Task.IsCompleted)
        {
            return;
        }

        _connection.Resize(columns, rows);
    }

    public async ValueTask DisposeAsync()
    {
        lock (_inputLock)
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            _input.Writer.Complete();
        }

        if (!_exited.Task.IsCompleted)
        {
            _connection.Kill();
        }

        // The pumps end by themselves once the process is gone. Closing the PTY under them would hit a dead descriptor.
        await Task.WhenAny(_pumps, _pumps.WaitAsync(s_drainTimeout, TimeProvider.System)).ConfigureAwait(false);
        await _disposeSource.CancelAsync().ConfigureAwait(false);
        _connection.Dispose();
        await _pumps.ConfigureAwait(false);
        _disposeSource.Dispose();
    }

    private void OnProcessExited(object? sender, PtyExitedEventArgs e)
    {
        _exited.TrySetResult(e.ExitCode);
    }

    private async Task PumpOutputAsync(Func<ReadOnlyMemory<byte>, ValueTask> onOutput)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(ReadBufferSize);

        try
        {
            while (true)
            {
                var count = await _connection.ReaderStream.ReadAsync(buffer, _disposeSource.Token).ConfigureAwait(false);

                if (count == 0)
                {
                    return;
                }

                await onOutput(buffer.AsMemory(0, count)).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (IsClosed(exception))
        {
            // A PTY reports the end of its process as an I/O error.
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async Task PumpInputAsync()
    {
        try
        {
            while (true)
            {
                var result = await _input.Reader.ReadAsync(_disposeSource.Token).ConfigureAwait(false);

                foreach (var segment in result.Buffer)
                {
                    await _connection.WriterStream.WriteAsync(segment, _disposeSource.Token).ConfigureAwait(false);
                }

                await _connection.WriterStream.FlushAsync(_disposeSource.Token).ConfigureAwait(false);
                _input.Reader.AdvanceTo(result.Buffer.End);

                if (result.IsCompleted)
                {
                    return;
                }
            }
        }
        catch (Exception exception) when (IsClosed(exception))
        {
            // The process is gone, so there is nobody left to type to.
        }
        finally
        {
            await _input.Reader.CompleteAsync().ConfigureAwait(false);
        }
    }

    private bool IsClosed(Exception exception)
    {
        return exception is IOException or OperationCanceledException
            || (_disposed == 1 && exception is ObjectDisposedException or UnauthorizedAccessException);
    }
}
