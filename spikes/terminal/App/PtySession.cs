using System.Diagnostics;
using System.Threading.Channels;
using Porta.Pty;

namespace TerminalSpike;

/// <summary>One process on a PTY. Knows nothing about Avalonia, like the future Host.</summary>
public sealed class PtySession : IDisposable
{
    private readonly IPtyConnection _connection;
    private readonly Channel<byte[]> _input;
    private int _disposed;

    private PtySession(IPtyConnection connection)
    {
        _connection = connection;
        _input = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        _connection.ProcessExited += (_, e) => Exited?.Invoke(e.ExitCode);
    }

    public event Action<int>? Exited;

    public int Pid => _connection.Pid;

    public static async Task<PtySession> StartAsync(string file, string[] arguments, string directory, int cols, int rows)
    {
        var environment = new Dictionary<string, string>
        {
            ["TERM"] = "xterm-256color",
            ["COLORTERM"] = "truecolor",
            ["TERM_PROGRAM"] = "Canopy",
            ["LANG"] = Environment.GetEnvironmentVariable("LANG") is { Length: > 0 } lang ? lang : "en_US.UTF-8",
        };

        // An empty value removes the variable: a nested Claude Code must not think it runs inside another one.
        foreach (string name in Environment.GetEnvironmentVariables().Keys)
        {
            if (name.StartsWith("CLAUDE", StringComparison.Ordinal))
            {
                environment[name] = string.Empty;
            }
        }

        var connection = await PtyProvider.SpawnAsync(
            new PtyOptions
            {
                Name = "Canopy",
                App = file,
                CommandLine = arguments,
                Cwd = directory,
                Cols = cols,
                Rows = rows,
                Environment = environment,
            },
            CancellationToken.None);
        return new PtySession(connection);
    }

    /// <summary>Runs both pumps. <paramref name="onOutput"/> is awaited, so a slow terminal slows the process down.</summary>
    public void Run(Func<byte[], int, Task> onOutput)
    {
        _ = Task.Factory.StartNew(() => ReadLoopAsync(onOutput), TaskCreationOptions.LongRunning);
        _ = Task.Run(WriteLoopAsync);
    }

    public void Write(ReadOnlyMemory<byte> data) => _input.Writer.TryWrite(data.ToArray());

    public void Resize(int cols, int rows)
    {
        if (_disposed == 0)
        {
            _connection.Resize(cols, rows);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _input.Writer.TryComplete();
        try
        {
            _connection.Kill();
        }
        catch (Exception exception)
        {
            Trace.WriteLine(exception.Message);
        }

        _connection.Dispose();
    }

    private async Task ReadLoopAsync(Func<byte[], int, Task> onOutput)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (true)
            {
                var read = await _connection.ReaderStream.ReadAsync(buffer);
                if (read <= 0)
                {
                    return;
                }

                await onOutput(buffer, read);
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The PTY closes with an I/O error when the process exits.
        }
    }

    private async Task WriteLoopAsync()
    {
        try
        {
            await foreach (var data in _input.Reader.ReadAllAsync())
            {
                await _connection.WriterStream.WriteAsync(data);
                await _connection.WriterStream.FlushAsync();
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
        }
    }
}
