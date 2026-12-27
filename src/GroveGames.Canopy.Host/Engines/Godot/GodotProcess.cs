using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Engines.Godot;

// One run of the game, without a window. It ends by itself when Canopy is gone.
internal sealed partial class GodotProcess : IAsyncDisposable
{
    // Godot 4.8 says this on every import, whatever is in the project.
    private const string ImportNoise = "ERROR: Parameter \"singleton\" is null.";

    private const int MaxErrors = 6;
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan s_aliveInterval = TimeSpan.FromSeconds(1);

    private readonly Process _process;
    private readonly Socket _listener;
    private readonly GodotChannel.MessageHandler _handler;
    private readonly GameLog _log;
    private readonly TimeProvider _timeProvider;
    private readonly Task _output;
    private readonly List<string> _errors;
    private ITimer? _aliveTimer;
    private GodotChannel? _channel;
    private volatile GodotPictures? _pictures;
    private volatile bool _isQuiet;

    // The first errors of this run, for the user.
    public string Errors
    {
        get
        {
            lock (_errors)
            {
                return string.Join('\n', _errors);
            }
        }
    }

    private GodotProcess(Process process, Socket listener, GodotChannel.MessageHandler handler, GameLog log, TimeProvider timeProvider)
    {
        _process = process;
        _listener = listener;
        _handler = handler;
        _log = log;
        _timeProvider = timeProvider;
        _errors = [];
        _output = Task.WhenAll(CopyAsync(process.StandardOutput), CopyAsync(process.StandardError));
    }

    // Throws IOException when the program does not start.
    public static GodotProcess Start(string editor, string directory, string runner, string socketPath, GodotChannel.MessageHandler handler, GameLog log, TimeProvider timeProvider)
    {
        File.Delete(socketPath);
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

        try
        {
            listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            listener.Listen(1);
            var startInfo = CreateStartInfo(editor, [
                "--path", directory,

                // How the editor shows a game inside its own window: with a debugger, and drawing into no window of its own.
                "--embedded",
                "--remote-debug", "unix://" + socketPath,
                "--wid", "1",
                "--editor-pid", Environment.ProcessId.ToString(CultureInfo.InvariantCulture),

                // A game that stops at an error would stand still with nobody to go on.
                "--ignore-error-breaks",
                "--skip-breakpoints",
                "--no-header",
                "--script", runner,
            ]);
            return new GodotProcess(Process.Start(startInfo) ?? throw new IOException("Godot did not start."), listener, handler, log, timeProvider);
        }
        catch (Exception exception) when (exception is Win32Exception or SocketException or IOException)
        {
            listener.Dispose();
            throw new IOException(exception.Message, exception);
        }
    }

    // The errors of the compiler, or empty. Godot could build it too, but hides the errors and rewrites old projects without asking.
    public static async Task<string> BuildAsync(string dotnet, string projectPath, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(dotnet, ["build", projectPath, "--nologo", "-v", "q", "-clp:NoSummary;ErrorsOnly"]) { WorkingDirectory = Path.GetDirectoryName(projectPath)! };
        var result = await CommandRunner.RunAsync(startInfo, cancellationToken).ConfigureAwait(false);

        if (result.ExitCode == 0)
        {
            return string.Empty;
        }

        var errors = result.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(static line => line.Contains(": error ", StringComparison.Ordinal)).Distinct();
        return string.Join('\n', errors) is { Length: > 0 } text ? text : result.Output;
    }

    // Brings the project's cache up to date, as the editor does when it opens.
    public static async Task ImportAsync(string editor, string directory, GameLog log, CancellationToken cancellationToken)
    {
        using var process = Process.Start(CreateStartInfo(editor, ["--headless", "--path", directory, "--import"])) ?? throw new IOException("Godot did not start.");

        try
        {
            await Task.WhenAll(CopyErrorsAsync(process.StandardOutput, log, cancellationToken), CopyErrorsAsync(process.StandardError, log, cancellationToken)).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    // Null when the game ends before it connects. The caller starts the channel.
    public async Task<GodotChannel?> ConnectAsync(CancellationToken cancellationToken)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var accepting = _listener.AcceptAsync(source.Token).AsTask();

        if (await Task.WhenAny(accepting, _process.WaitForExitAsync(source.Token)).ConfigureAwait(false) != accepting)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await source.CancelAsync().ConfigureAwait(false);
            return null;
        }

        var channel = new GodotChannel(await accepting.ConfigureAwait(false), _handler);
        _channel = channel;
        _aliveTimer = _timeProvider.CreateTimer(_ => channel.Send("canopy:alive"), null, s_aliveInterval, s_aliveInterval);
        return channel;
    }

    // The game connects a second time for its pictures, once it runs.
    public async Task ReceivePicturesAsync(FrameBuffer frames, Action received, CancellationToken cancellationToken)
    {
        try
        {
            var pictures = new GodotPictures(await _listener.AcceptAsync(cancellationToken).ConfigureAwait(false), frames, received);
            _pictures = pictures;
            pictures.Start();
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The game ended first.
        }
    }

    public async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
    {
        await _process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        await _output.WaitAsync(cancellationToken).ConfigureAwait(false);

        // A picture still on its way would look like a running game.
        if (_pictures is { } pictures)
        {
            await pictures.Closed.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return _process.ExitCode;
    }

    // The next run writes the log.
    public void Mute()
    {
        _isQuiet = true;
    }

    // Lets the game save what it saves when its window closes.
    public async ValueTask DisposeAsync()
    {
        _channel?.SendCommand("canopy:close");

        try
        {
            await _process.WaitForExitAsync().WaitAsync(_channel is null ? TimeSpan.Zero : s_closeTimeout, _timeProvider).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _process.Kill(entireProcessTree: true);
        }

        if (_aliveTimer is not null)
        {
            await _aliveTimer.DisposeAsync().ConfigureAwait(false);
        }

        _channel?.Dispose();
        _listener.Dispose();
        _pictures?.Dispose();
        await _output.ConfigureAwait(false);
        _process.Dispose();
    }

    private static ProcessStartInfo CreateStartInfo(string editor, ReadOnlySpan<string> arguments)
    {
        return new ProcessStartInfo(editor, [.. arguments]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    }

    private async Task CopyAsync(StreamReader reader)
    {
        var isError = false;

        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } text)
        {
            var line = ColorPattern().Replace(text, string.Empty);

            if (_isQuiet || line.Length == 0)
            {
                continue;
            }

            _log.Write(line);
            isError = IsError(line, isError);

            if (isError)
            {
                lock (_errors)
                {
                    if (_errors.Count < MaxErrors)
                    {
                        _errors.Add(line.Trim());
                    }
                }
            }
        }
    }

    // The rest is progress.
    private static async Task CopyErrorsAsync(StreamReader reader, GameLog log, CancellationToken cancellationToken)
    {
        var isError = false;

        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } text)
        {
            var line = ColorPattern().Replace(text, string.Empty);
            isError = line != ImportNoise && IsError(line, isError);

            if (isError)
            {
                log.Write(line);
            }
        }
    }

    // The indented lines that follow say where it happened.
    private static bool IsError(string line, bool wasError)
    {
        return line.StartsWith("ERROR:", StringComparison.Ordinal)
            || line.StartsWith("SCRIPT ERROR:", StringComparison.Ordinal)
            || line.StartsWith("SHADER ERROR:", StringComparison.Ordinal)
            || (wasError && line.StartsWith(' '));
    }

    [GeneratedRegex(@"\x1B\[[0-9;]*m")]
    private static partial Regex ColorPattern();
}
