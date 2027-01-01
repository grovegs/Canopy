using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

internal sealed class Browser : IAsyncDisposable
{
    private const string Launcher = "exec 3</dev/fd/\"$1\" 4>/dev/fd/\"$2\"; shift 2; exec \"$@\" >/dev/null 2>&1";
    private const string PicturesVariable = "CANOPY_PICTURES";
    private const string SurfacesVariable = "CANOPY_SURFACES";
    private static readonly string[] s_linuxArguments = ["--ozone-platform=headless"];
    private static readonly string[] s_otherVariables = ["ELECTRON_RUN_AS_NODE", "NODE_OPTIONS"];
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(5);

    private readonly Process _process;
    private readonly AnonymousPipeServerStream _commands;
    private readonly AnonymousPipeServerStream _messages;
    private readonly BrowserChannel _channel;
    private readonly TimeProvider _timeProvider;

    public BrowserChannel Channel => _channel;

    private Browser(Process process, AnonymousPipeServerStream commands, AnonymousPipeServerStream messages, BrowserChannel.MessageHandler handler, TimeProvider timeProvider)
    {
        _process = process;
        _commands = commands;
        _messages = messages;
        _timeProvider = timeProvider;
        _channel = new BrowserChannel(messages, commands, handler);
        _channel.Start();
    }

    public static Browser Start(string path, string profile, string runner, string pictures, string surfaces, BrowserChannel.MessageHandler handler, TimeProvider timeProvider)
    {
        PrivateFiles.CreateDirectory(profile);
        var commands = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
        var messages = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
        string[] arguments = [
            "--remote-debugging-pipe",
            $"--user-data-dir={profile}",
            "--use-mock-keychain",
            "--autoplay-policy=no-user-gesture-required",
            .. OperatingSystem.IsLinux() ? s_linuxArguments : [],
            runner,
        ];
        var input = commands.GetClientHandleAsString();
        var output = messages.GetClientHandleAsString();
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(path, [$"--remote-debugging-io-pipes={input},{output}", .. arguments])
            : new ProcessStartInfo("/bin/sh", ["-c", Launcher, "canopy", input, output, path, .. arguments]);
        startInfo.UseShellExecute = false;
        startInfo.Environment[PicturesVariable] = pictures;

        if (surfaces.Length > 0)
        {
            startInfo.Environment[SurfacesVariable] = surfaces;
        }

        foreach (var name in s_otherVariables)
        {
            startInfo.Environment.Remove(name);
        }

        try
        {
            var process = Process.Start(startInfo) ?? throw new IOException("The browser did not start.");
            commands.DisposeLocalCopyOfClientHandle();
            messages.DisposeLocalCopyOfClientHandle();
            return new Browser(process, commands, messages, handler, timeProvider);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            commands.Dispose();
            messages.Dispose();
            throw new IOException(exception.Message, exception);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _channel.SetSession(string.Empty);
        _channel.Send("Browser.close");

        try
        {
            await _process.WaitForExitAsync().WaitAsync(s_closeTimeout, _timeProvider).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _process.Kill(entireProcessTree: true);
        }

        _channel.Dispose();
        _commands.Dispose();
        _messages.Dispose();
        _process.Dispose();
    }
}
