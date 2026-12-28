using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

// A browser of the user's, without a window and with a profile of its own. It closes by itself when Canopy is gone.
internal sealed class Browser : IAsyncDisposable
{
    // The browser wants its pipes as files 3 and 4, which .NET cannot arrange. Everything else is passed on as separate arguments. On Windows it takes their numbers.
    private const string Launcher = "exec 3</dev/fd/\"$1\" 4>/dev/fd/\"$2\"; shift 2; exec \"$@\" >/dev/null 2>&1";
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(5);
    private static readonly string[] s_macBrowsers =
    [
        "Google Chrome.app/Contents/MacOS/Google Chrome",
        "Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
        "Brave Browser.app/Contents/MacOS/Brave Browser",
        "Chromium.app/Contents/MacOS/Chromium",
    ];

    private static readonly string[] s_linuxBrowsers = ["google-chrome", "microsoft-edge", "brave-browser", "chromium"];
    private static readonly string[] s_windowsBrowsers =
    [
        @"Google\Chrome\Application\chrome.exe",
        @"Microsoft\Edge\Application\msedge.exe",
        @"BraveSoftware\Brave-Browser\Application\brave.exe",
        @"Chromium\Application\chrome.exe",
    ];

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

    public static string? Find()
    {
        var (folders, browsers) = OperatingSystem.IsWindows() ? (GetWindowsFolders(), s_windowsBrowsers)
            : OperatingSystem.IsMacOS() ? (["/Applications", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Applications")], s_macBrowsers)
            : (["/usr/bin", "/usr/local/bin"], s_linuxBrowsers);

        foreach (var browser in browsers)
        {
            foreach (var folder in folders)
            {
                var path = Path.Combine(folder, browser);

                if (File.Exists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    // Throws IOException when the browser does not start.
    public static Browser Start(string path, string profile, double scale, BrowserChannel.MessageHandler handler, TimeProvider timeProvider)
    {
        PrivateFiles.CreateDirectory(profile);
        var commands = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
        var messages = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
        string[] arguments = [
            "--headless=new",
            "--remote-debugging-pipe",
            $"--user-data-dir={profile}",
            string.Create(CultureInfo.InvariantCulture, $"--force-device-scale-factor={scale}"),
            "--no-first-run",
            "--no-default-browser-check",
            "--disable-sync",
            "--hide-scrollbars",
            "--autoplay-policy=no-user-gesture-required",

            // Its own profile holds no passwords, so it never asks for the user's keychain.
            "--use-mock-keychain",

            // On macOS it links to its own app at the start, and the system reports that as Canopy modifying apps.
            "--disable-features=MacAppCodeSignClone",
            "--no-startup-window",
        ];
        var input = commands.GetClientHandleAsString();
        var output = messages.GetClientHandleAsString();
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(path, [$"--remote-debugging-io-pipes={input},{output}", .. arguments])
            : new ProcessStartInfo("/bin/sh", ["-c", Launcher, "canopy", input, output, path, .. arguments]);
        startInfo.UseShellExecute = false;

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

    private static string[] GetWindowsFolders()
    {
        return
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        ];
    }

    // Lets the browser save what the game stored.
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
