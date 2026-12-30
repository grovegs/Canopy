using System.Text.Json;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

internal sealed class HtmlPage : ILinkedStream
{
    private const string Origin = "http://game.canopy.localhost";
    private const string UserNamespaces = "/proc/sys/kernel/apparmor_restrict_unprivileged_userns";
    private const string Allow = "accept";
    private const double ScrollStep = 50;
    private const double MaxScale = 2;
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan s_pollDelay = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan s_reloadDelay = TimeSpan.FromMilliseconds(300);

    private readonly string _root;
    private readonly string _profile;
    private readonly string _oldProfile;
    private readonly string _runner;
    private readonly string _surfaces;
    private readonly GameLog _log;
    private readonly TimeProvider _timeProvider;
    private readonly FrameBuffer _frames;
    private readonly Lock _lock;
    private readonly HashSet<ushort> _pressedKeys;
    private volatile Browser? _browser;
    private volatile BrowserChannel? _channel;
    private FileSystemWatcher? _watcher;
    private ITimer? _reloadTimer;
    private TaskCompletionSource _change;
    private EngineResult _state;
    private bool _isStateTaken;
    private volatile HtmlPictures? _pictures;
    private volatile bool _isRunning;
    private volatile bool _isPaused;
    private bool _isLinked;
    private int _pressedButtons;
    private GameSize _size;
    private GameSize _view;
    private double _viewScale;
    private int _width;
    private int _height;
    private double _scale;

    public bool IsRunning => _isRunning;

    public bool HasFrame => _frames.HasFrame;

    public event Action? RunningChanged;
    public event Action? FrameReady;

    public HtmlPage(string page, Project project, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(page);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _root = Path.GetDirectoryName(Path.GetFullPath(page))!;
        _profile = project.PagePath;
        _oldProfile = project.OldPagePath;
        _runner = project.RunnerPath;
        _surfaces = $"{project.SocketPath}\n{project.SurfaceService}";
        _log = new GameLog(project.EngineLogPath);
        _timeProvider = timeProvider;
        _frames = new FrameBuffer();
        _lock = new Lock();
        _pressedKeys = [];
        _change = CreateChange();
        _state = EngineResult.Closed();
        _view = new GameSize(800, 600);
        _viewScale = 2;
        _width = _view.Width;
        _height = _view.Height;
        _scale = _viewScale;
    }

    public void Link()
    {
        _isLinked = true;
    }

    public async Task<EngineResult> OpenAsync(string program, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(program);

        if (_browser is not null)
        {
            return EngineResult.Open();
        }

        _log.Restart();
        _frames.Clear();
        PrivateFiles.CreateDirectory(_runner);
        await BrowserRunner.WriteAsync(_runner, cancellationToken).ConfigureAwait(false);
        HtmlSaves.Bring(_oldProfile, _profile);
        var pictures = new HtmlPictures(_frames, OnPicture);
        Browser? browser = null;

        try
        {
            pictures.Start();
            browser = Browser.Start(program, _profile, _runner, pictures.Address, _isLinked ? _surfaces : string.Empty, OnMessage, _timeProvider);
            using var timeout = new CancellationTokenSource(s_timeout, _timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
            await StartAsync(browser.Channel, pictures, linked.Token).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _channel = null;
            _pictures = null;

            if (browser is not null)
            {
                await browser.DisposeAsync().ConfigureAwait(false);
            }

            pictures.Dispose();
            _log.Dispose();

            if (cancellationToken.IsCancellationRequested || exception is not (OperationCanceledException or IOException))
            {
                throw;
            }

            return EngineResult.Failed(exception is IOException ? exception.Message : "The browser did not answer.");
        }

        _browser = browser;
        Watch();
        _ = WaitForEndAsync(browser);
        return EngineResult.Open();
    }

    public async Task<EngineResult> WaitAsync(EngineStatus known, CancellationToken cancellationToken)
    {
        while (true)
        {
            Task change;

            lock (_lock)
            {
                if (_state.Status != known || (known == EngineStatus.Question && !_isStateTaken))
                {
                    _isStateTaken = true;
                    return _state;
                }

                change = _change.Task;
            }

            await change.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public void Answer(string answer)
    {
        AnswerDialog(answer == Allow);
    }

    public async Task CloseAsync()
    {
        if (_browser is { } browser)
        {
            await StopAsync(browser).ConfigureAwait(false);
        }
    }

    public bool TryTakeFrame(ref byte[] buffer, out int length)
    {
        return _frames.TryTake(ref buffer, out length);
    }

    public void SetView(int width, int height, double scale)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        lock (_lock)
        {
            _view = new GameSize(width, height);
            _viewScale = scale;
            UpdateView();
        }
    }

    public void SetSize(GameSize size)
    {
        lock (_lock)
        {
            _size = size;
            UpdateView();
        }
    }

    public void SetPaused(bool isPaused)
    {
        if (_isPaused == isPaused)
        {
            return;
        }

        _isPaused = isPaused;

        _pictures?.SetPaused(isPaused);
    }

    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        var mask = button switch
        {
            GamePointerButton.Right => 2,
            GamePointerButton.Middle => 4,
            _ => 1,
        };

        if (phase == GamePointerPhase.Pressed)
        {
            _pressedButtons |= mask;
        }
        else if (phase == GamePointerPhase.Released)
        {
            _pressedButtons &= ~mask;
        }

        _channel?.Send("Input.dispatchMouseEvent", (Phase: phase, Button: button, X: x * _width, Y: y * _height, Buttons: _pressedButtons, Modifiers: GetModifiers()), static (writer, input) =>
        {
            writer.WriteString("type"u8, input.Phase switch
            {
                GamePointerPhase.Pressed => "mousePressed"u8,
                GamePointerPhase.Released => "mouseReleased"u8,
                _ => "mouseMoved"u8,
            });
            writer.WriteNumber("x"u8, input.X);
            writer.WriteNumber("y"u8, input.Y);
            writer.WriteNumber("buttons"u8, input.Buttons);
            writer.WriteNumber("modifiers"u8, input.Modifiers);

            if (input.Phase == GamePointerPhase.Moved)
            {
                return;
            }

            writer.WriteNumber("clickCount"u8, 1);
            writer.WriteString("button"u8, input.Button switch
            {
                GamePointerButton.Right => "right"u8,
                GamePointerButton.Middle => "middle"u8,
                _ => "left"u8,
            });
        });
    }

    public void SendScroll(double x, double y)
    {
        _channel?.Send("Input.dispatchMouseEvent", (Left: _width / 2, Top: _height / 2, X: -x * ScrollStep * _scale, Y: -y * ScrollStep * _scale), static (writer, scroll) =>
        {
            writer.WriteString("type"u8, "mouseWheel"u8);
            writer.WriteNumber("x"u8, scroll.Left);
            writer.WriteNumber("y"u8, scroll.Top);
            writer.WriteNumber("deltaX"u8, scroll.X);
            writer.WriteNumber("deltaY"u8, scroll.Y);
        });
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
        ArgumentNullException.ThrowIfNull(text);

        var key = HtmlKey.Get(usage);

        if (key.Code.Length == 0)
        {
            return;
        }

        if (isPressed)
        {
            _pressedKeys.Add(usage);
        }
        else
        {
            _pressedKeys.Remove(usage);
        }

        var typed = usage == 0x28 ? "\r" : key.Name.Length > 1 ? string.Empty : text;
        _channel?.Send("Input.dispatchKeyEvent", (Key: key, Text: typed, IsPressed: isPressed, Modifiers: GetModifiers()), static (writer, input) =>
        {
            writer.WriteString("type"u8, !input.IsPressed ? "keyUp"u8 : input.Text.Length > 0 ? "keyDown"u8 : "rawKeyDown"u8);
            writer.WriteString("code"u8, input.Key.Code);
            writer.WriteString("key"u8, input.Key.Name.Length > 0 ? input.Key.Name : input.Text);
            writer.WriteNumber("windowsVirtualKeyCode"u8, input.Key.Number);
            writer.WriteNumber("modifiers"u8, input.Modifiers);

            if (input.IsPressed && input.Text.Length > 0)
            {
                writer.WriteString("text"u8, input.Text);
            }
        });
    }

    public void Reload()
    {
        if (_pictures is { } pictures)
        {
            _log.Restart();
            pictures.Reload();
        }
    }

    public void ResetInput()
    {
        foreach (var usage in _pressedKeys.ToArray())
        {
            SendKey(usage, string.Empty, false);
        }
    }

    private static TaskCompletionSource CreateChange()
    {
        return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private async Task StartAsync(BrowserChannel channel, HtmlPictures pictures, CancellationToken cancellationToken)
    {
        await Task.WhenAny(pictures.Connected, channel.Closed).WaitAsync(cancellationToken).ConfigureAwait(false);

        if (!pictures.Connected.IsCompleted)
        {
            throw new IOException(IsSandboxBlocked()
                ? "This Linux does not let the browser protect itself with its sandbox, so it did not start. The .deb of Canopy allows it. For the other ways to install Canopy, the installation guide says what to do."
                : "The browser did not start.");
        }

        lock (_lock)
        {
            _pictures = pictures;
            SendView(pictures);
        }

        channel.SetSession(await AttachAsync(channel, cancellationToken).ConfigureAwait(false));
        SetState(EngineResult.Open());
        channel.Send("Page.enable");
        channel.Send("Runtime.enable");
        channel.Send("Inspector.enable");
        channel.Send("Fetch.enable", 0, static (writer, _) =>
        {
            writer.WriteStartArray("patterns"u8);
            writer.WriteStartObject();
            writer.WriteString("urlPattern"u8, Origin + "/*");
            writer.WriteEndObject();
            writer.WriteEndArray();
        });
        channel.Send("Page.setInterceptFileChooserDialog", 0, static (writer, _) => writer.WriteBoolean("enabled"u8, true));
        channel.Send("Page.addScriptToEvaluateOnNewDocument", BrowserRunner.ReadPageScript(), static (writer, script) => writer.WriteString("source"u8, script));
        await channel.AskAsync("Emulation.setFocusEmulationEnabled", 0, static (writer, _) => writer.WriteBoolean("enabled"u8, true), cancellationToken).ConfigureAwait(false);
        _channel = channel;

        if (_isPaused)
        {
            pictures.SetPaused(true);
        }

        await channel.AskAsync("Page.navigate", 0, static (writer, _) => writer.WriteString("url"u8, Origin + "/"), cancellationToken).ConfigureAwait(false);
    }

    private static bool IsSandboxBlocked()
    {
        return OperatingSystem.IsLinux() && File.Exists(UserNamespaces) && File.ReadAllText(UserNamespaces).Trim() == "1";
    }

    private async Task<string> AttachAsync(BrowserChannel channel, CancellationToken cancellationToken)
    {
        while (true)
        {
            var answer = await channel.AskAsync(string.Empty, "Target.getTargets", 0, static (_, _) => { }, cancellationToken).ConfigureAwait(false);

            foreach (var target in answer.GetProperty("targetInfos"u8).EnumerateArray())
            {
                if (!target.GetProperty("type"u8).ValueEquals("webview"u8))
                {
                    continue;
                }

                var attached = await channel.AskAsync(string.Empty, "Target.attachToTarget", target.GetProperty("targetId"u8).GetString()!, static (writer, target) =>
                {
                    writer.WriteString("targetId"u8, target);
                    writer.WriteBoolean("flatten"u8, true);
                }, cancellationToken).ConfigureAwait(false);
                return attached.GetProperty("sessionId"u8).GetString()!;
            }

            await Task.Delay(s_pollDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private void SendView(HtmlPictures pictures)
    {
        pictures.SetView((int)Math.Round(_width * _scale), (int)Math.Round(_height * _scale), _scale);
    }

    private void UpdateView()
    {
        var size = _size.IsEmpty ? new GameSize(MakeEven(_view.Width, _viewScale), MakeEven(_view.Height, _viewScale)) : _size;
        var scale = _viewScale;

        if (!_size.IsEmpty)
        {
            var fit = Math.Min((double)_view.Width / size.Width, (double)_view.Height / size.Height);
            scale = Math.Clamp(Math.Ceiling(fit * _viewScale), 1, MaxScale);
        }

        if (size.Width == _width && size.Height == _height && scale == _scale)
        {
            return;
        }

        _width = size.Width;
        _height = size.Height;
        _scale = scale;

        if (_pictures is { } pictures)
        {
            SendView(pictures);
        }
    }

    private static int MakeEven(int side, double scale)
    {
        for (var i = 0; i < Math.Min(4, side); i++)
        {
            if ((side - i) * scale % 2 == 0)
            {
                return side - i;
            }
        }

        return side;
    }

    private int GetModifiers()
    {
        var modifiers = 0;

        foreach (var usage in _pressedKeys)
        {
            modifiers |= usage switch
            {
                0xE2 or 0xE6 => 1,
                0xE0 or 0xE4 => 2,
                0xE1 or 0xE5 => 8,
                _ => 0,
            };
        }

        return modifiers;
    }

    internal void OnMessage(BrowserMessage message)
    {
        if (message.Method.SequenceEqual("Fetch.requestPaused"u8))
        {
            AnswerRequest(JsonElement.Parse(message.Content));
        }
        else if (message.Method.SequenceEqual("Page.javascriptDialogOpening"u8))
        {
            Ask(JsonElement.Parse(message.Content));
        }
        else if (message.Method.SequenceEqual("Page.javascriptDialogClosed"u8))
        {
            SetState(EngineResult.Open());
        }
        else if (message.Method.SequenceEqual("Runtime.consoleAPICalled"u8))
        {
            WriteConsole(JsonElement.Parse(message.Content));
        }
        else if (message.Method.SequenceEqual("Runtime.exceptionThrown"u8))
        {
            WriteException(JsonElement.Parse(message.Content).GetProperty("exceptionDetails"u8));
        }
        else if (message.Method.SequenceEqual("Inspector.targetCrashed"u8))
        {
            _channel?.Dispose();
        }
    }

    private void OnPicture(GameSize size)
    {
        if (_isPaused)
        {
            _frames.Clear();
            return;
        }

        if (!_isRunning)
        {
            _isRunning = true;
            RunningChanged?.Invoke();
        }

        FrameReady?.Invoke();
    }

    private void AnswerRequest(JsonElement content)
    {
        var id = content.GetProperty("requestId"u8).GetString()!;
        var url = new Uri(content.GetProperty("request"u8).GetProperty("url"u8).GetString()!);
        var path = HtmlFiles.Find(_root, url.AbsolutePath);
        byte[]? body = null;

        try
        {
            body = path is null ? null : File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        if (body is null && url.AbsolutePath != "/favicon.ico")
        {
            _log.Write("not found", url.AbsolutePath);
        }

        _channel?.Send("Fetch.fulfillRequest", (Id: id, Body: body, Type: body is null ? string.Empty : HtmlFiles.GetContentType(path!)), static (writer, response) =>
        {
            writer.WriteString("requestId"u8, response.Id);
            writer.WriteNumber("responseCode"u8, response.Body is null ? 404 : 200);

            if (response.Body is null)
            {
                return;
            }

            writer.WriteStartArray("responseHeaders"u8);
            WriteHeader(writer, "Content-Type", response.Type);
            WriteHeader(writer, "Cache-Control", "no-store");
            writer.WriteEndArray();
            writer.WriteBase64String("body"u8, response.Body);
        });
    }

    private static void WriteHeader(Utf8JsonWriter writer, string name, string value)
    {
        writer.WriteStartObject();
        writer.WriteString("name"u8, name);
        writer.WriteString("value"u8, value);
        writer.WriteEndObject();
    }

    private void Ask(JsonElement content)
    {
        var type = content.GetProperty("type"u8).GetString();

        if (type == "beforeunload")
        {
            AnswerDialog(true);
            return;
        }

        var ok = new EngineChoice(EngineChoiceKind.Answer, "OK", Allow);
        SetState(EngineResult.Question("The game says", content.GetProperty("message"u8).GetString() ?? string.Empty, type == "alert" ? [ok] : [ok, new EngineChoice(EngineChoiceKind.Answer, "Cancel", "dismiss")]));
    }

    private void AnswerDialog(bool isAccepted)
    {
        _channel?.Send("Page.handleJavaScriptDialog", isAccepted, static (writer, isAccepted) => writer.WriteBoolean("accept"u8, isAccepted));
    }

    private void WriteConsole(JsonElement content)
    {
        var parts = content.GetProperty("args"u8).EnumerateArray().Select(static argument =>
            argument.TryGetProperty("value"u8, out var value) ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText() : argument.TryGetProperty("description"u8, out var description) ? description.ToString() : string.Empty);
        _log.Write(content.GetProperty("type"u8).GetString()!, string.Join(' ', parts));
    }

    private void WriteException(JsonElement details)
    {
        var text = details.TryGetProperty("exception"u8, out var exception) && exception.TryGetProperty("description"u8, out var description) ? description.GetString() : details.GetProperty("text"u8).GetString();
        _log.Write("exception", text ?? string.Empty);
    }

    private void Watch()
    {
        _reloadTimer = _timeProvider.CreateTimer(_ => Reload(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _watcher = new FileSystemWatcher(_root) { IncludeSubdirectories = true };
        _watcher.Changed += OnFileChanged;
        _watcher.Created += OnFileChanged;
        _watcher.Deleted += OnFileChanged;
        _watcher.Renamed += OnFileChanged;
        _watcher.EnableRaisingEvents = true;
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        if (!e.FullPath.EndsWith(".meta", StringComparison.Ordinal))
        {
            _reloadTimer?.Change(s_reloadDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private async Task WaitForEndAsync(Browser browser)
    {
        await browser.Channel.Closed.ConfigureAwait(false);
        await StopAsync(browser).ConfigureAwait(false);
    }

    private async Task StopAsync(Browser browser)
    {
        if (Interlocked.CompareExchange(ref _browser, null, browser) != browser)
        {
            return;
        }

        _channel = null;
        _watcher?.Dispose();
        _reloadTimer?.Dispose();
        await browser.DisposeAsync().ConfigureAwait(false);
        _log.Dispose();

        _pictures?.Dispose();
        _pictures = null;
        _frames.Clear();
        _pressedKeys.Clear();
        _pressedButtons = 0;
        _isRunning = false;
        RunningChanged?.Invoke();
        SetState(EngineResult.Closed());
    }

    private void SetState(EngineResult state)
    {
        TaskCompletionSource change;

        lock (_lock)
        {
            _state = state;
            _isStateTaken = false;
            change = _change;
            _change = CreateChange();
        }

        change.TrySetResult();
    }
}
