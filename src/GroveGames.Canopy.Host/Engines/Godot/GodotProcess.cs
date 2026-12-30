using System.Buffers.Text;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Engines.Godot;

internal sealed partial class GodotProcess : IAsyncDisposable
{
    private const string ImportNoise = "ERROR: Parameter \"singleton\" is null.";

    private const int MaxErrors = 6;
    private const int MaxWaiting = 2;
    private const int SecretSize = 32;
    private const int FarAway = -20000;
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan s_aliveInterval = TimeSpan.FromSeconds(1);

    private readonly Process _process;
    private readonly Socket _listener;
    private readonly string _secret;
    private readonly IGodotWindow? _window;
    private readonly GodotChannel.MessageHandler _handler;
    private readonly GameLog _log;
    private readonly TimeProvider _timeProvider;
    private readonly Task _output;
    private readonly List<string> _errors;
    private ITimer? _aliveTimer;
    private TaskCompletionSource<nint>? _greeting;
    private GodotChannel? _channel;
    private volatile GodotPictures? _pictures;
    private volatile bool _isQuiet;

    private static ReadOnlySpan<byte> Greeting => "canopy:window/"u8;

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

    public IGodotWindow? Window => _window;

    private GodotProcess(Process process, Socket listener, string secret, IGodotWindow? window, GodotChannel.MessageHandler handler, GameLog log, TimeProvider timeProvider)
    {
        _process = process;
        _listener = listener;
        _secret = secret;
        _window = window;
        _handler = handler;
        _log = log;
        _timeProvider = timeProvider;
        _errors = [];
        _output = Task.WhenAll(CopyAsync(process.StandardOutput), CopyAsync(process.StandardError));
    }

    public static GodotProcess Start(string editor, string directory, string runner, string socketPath, GameSize size, GodotChannel.MessageHandler handler, GameLog log, TimeProvider timeProvider)
    {
        File.Delete(socketPath);
        var usesPort = OperatingSystem.IsWindows();
        var listener = usesPort ? new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) : new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        IGodotWindow? window = null;

        try
        {
            listener.Bind(usesPort ? new IPEndPoint(IPAddress.Loopback, 0) : new UnixDomainSocketEndPoint(socketPath));
            listener.Listen(MaxWaiting);
            window = CreateWindow();
            var secret = window is null ? string.Empty : Convert.ToHexString(RandomNumberGenerator.GetBytes(SecretSize));
            var startInfo = CreateStartInfo(editor, [
                "--path", directory,
                .. GetWindowArguments(window, size),
                "--remote-debug", usesPort ? "tcp://" + listener.LocalEndPoint : "unix://" + socketPath,
                "--ignore-error-breaks",
                "--skip-breakpoints",
                "--no-header",
                "--script", runner,
            ]);

            if (window is not null)
            {
                startInfo.Environment["CANOPY_SECRET"] = secret;
            }

            if (usesPort)
            {
                startInfo.Environment["CANOPY_PORT"] = ((IPEndPoint)listener.LocalEndPoint!).Port.ToString(CultureInfo.InvariantCulture);
            }

            return new GodotProcess(Process.Start(startInfo) ?? throw new IOException("Godot did not start."), listener, secret, window, handler, log, timeProvider);
        }
        catch (Exception exception) when (exception is Win32Exception or SocketException or IOException)
        {
            listener.Dispose();
            window?.Dispose();
            throw new IOException(exception.Message, exception);
        }
    }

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

    public async Task<GodotChannel?> ConnectAsync(CancellationToken cancellationToken)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var connecting = AcceptGameAsync(source.Token);

        if (await Task.WhenAny(connecting, _process.WaitForExitAsync(source.Token)).ConfigureAwait(false) != connecting)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await source.CancelAsync().ConfigureAwait(false);
            return null;
        }

        var channel = await connecting.ConfigureAwait(false);
        _channel = channel;
        _aliveTimer = _timeProvider.CreateTimer(_ => channel.Send("canopy:alive"), null, s_aliveInterval, s_aliveInterval);
        return channel;
    }

    public async Task ReceivePicturesAsync(FrameBuffer frames, Action received, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                var socket = await _listener.AcceptAsync(cancellationToken).ConfigureAwait(false);

                if (await IsGameAsync(socket, cancellationToken).ConfigureAwait(false))
                {
                    var pictures = new GodotPictures(socket, frames, received);
                    _pictures = pictures;
                    pictures.Start();
                    return;
                }

                socket.Dispose();
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    public async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
    {
        await _process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        await _output.WaitAsync(cancellationToken).ConfigureAwait(false);

        if (_pictures is { } pictures)
        {
            await pictures.Closed.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return _process.ExitCode;
    }

    public void Mute()
    {
        _isQuiet = true;
    }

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
        _window?.Dispose();
        await _output.ConfigureAwait(false);
        _process.Dispose();
    }

    private static IGodotWindow? CreateWindow()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsGodotWindow();
        }

        return OperatingSystem.IsLinux() ? new LinuxGodotWindow() : null;
    }

    private static string[] GetWindowArguments(IGodotWindow? window, GameSize size)
    {
        if (window is null)
        {
            return ["--embedded", "--wid", "1", "--editor-pid", Environment.ProcessId.ToString(CultureInfo.InvariantCulture)];
        }

        string[] arguments =
        [
            "--wid", window.Owner.ToString(CultureInfo.InvariantCulture),
            "--position", $"{FarAway},{FarAway}",
            "--resolution", $"{size.Width}x{size.Height}",
            "--disable-vsync",
        ];
        return OperatingSystem.IsLinux() ? ["--display-driver", "x11", .. arguments] : arguments;
    }

    private async Task<GodotChannel> AcceptGameAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var socket = await _listener.AcceptAsync(cancellationToken).ConfigureAwait(false);

            if (_window is not { } window)
            {
                return new GodotChannel(socket, _handler);
            }

            var greeting = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
            _greeting = greeting;
            var channel = new GodotChannel(socket, OnMessage);
            channel.Start();

            if (await Task.WhenAny(greeting.Task, channel.Closed).WaitAsync(cancellationToken).ConfigureAwait(false) == greeting.Task)
            {
                window.Hide(await greeting.Task.ConfigureAwait(false));
                return channel;
            }

            channel.Dispose();
        }
    }

    private async Task<bool> IsGameAsync(Socket socket, CancellationToken cancellationToken)
    {
        if (_secret.Length == 0)
        {
            return true;
        }

        var greeting = new byte[_secret.Length];

        for (var length = 0; length < greeting.Length;)
        {
            var count = await socket.ReceiveAsync(greeting.AsMemory(length), cancellationToken).ConfigureAwait(false);

            if (count == 0)
            {
                return false;
            }

            length += count;
        }

        return CryptographicOperations.FixedTimeEquals(greeting, Encoding.ASCII.GetBytes(_secret));
    }

    private void OnMessage(GodotMessage message)
    {
        if (_greeting is not { } greeting)
        {
            _handler(message);
            return;
        }

        var name = message.Name;

        if (name.StartsWith(Greeting) && name[Greeting.Length..] is var rest && rest.Length > _secret.Length
            && CryptographicOperations.FixedTimeEquals(rest[.._secret.Length], Encoding.ASCII.GetBytes(_secret))
            && Utf8Parser.TryParse(rest[(_secret.Length + 1)..], out long window, out _))
        {
            _greeting = null;
            greeting.TrySetResult((nint)window);
        }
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
