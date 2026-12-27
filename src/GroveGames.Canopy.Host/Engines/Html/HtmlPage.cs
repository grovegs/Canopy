using System.Buffers;
using System.Buffers.Text;
using System.Text.Json;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Html;

// One project's game page in its browser.
internal sealed class HtmlPage : IGameStream
{
    // Requests for it never leave the browser: it asks Canopy for them. As a localhost name it counts as a secure page.
    private const string Origin = "http://game.canopy.localhost";
    private const string Allow = "accept";
    private const double ScrollStep = 50;
    private const double MaxScale = 2;
    private static readonly TimeSpan s_startTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_reloadDelay = TimeSpan.FromMilliseconds(300);

    private readonly string _root;
    private readonly string _profile;
    private readonly GameLog _log;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock;
    private readonly HashSet<ushort> _pressedKeys;
    private volatile Browser? _browser;
    private volatile BrowserChannel? _channel;
    private FileSystemWatcher? _watcher;
    private ITimer? _reloadTimer;
    private TaskCompletionSource _change;
    private EngineResult _state;
    private bool _isStateTaken;
    private byte[] _writeBuffer;
    private byte[] _readyBuffer;
    private int _readyLength;
    private volatile bool _isRunning;
    private bool _isPaused;
    private int _pressedButtons;
    private GameSize _size;
    private GameSize _view;
    private double _viewScale;
    private int _width;
    private int _height;
    private double _scale;

    public bool IsRunning => _isRunning;

    public bool HasFrame
    {
        get
        {
            lock (_lock)
            {
                return _readyLength > 0;
            }
        }
    }

    public event Action? RunningChanged;
    public event Action? FrameReady;

    public HtmlPage(string page, Project project, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(page);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _root = Path.GetDirectoryName(Path.GetFullPath(page))!;
        _profile = project.BrowserPath;
        _log = new GameLog(project.EngineLogPath);
        _timeProvider = timeProvider;
        _lock = new Lock();
        _pressedKeys = [];
        _change = CreateChange();
        _state = EngineResult.Closed();
        _writeBuffer = [];
        _readyBuffer = [];
        _view = new GameSize(800, 600);
        _viewScale = 2;
        _width = _view.Width;
        _height = _view.Height;
        _scale = _viewScale;
    }

    public async Task<EngineResult> OpenAsync(CancellationToken cancellationToken)
    {
        if (_browser is not null)
        {
            return EngineResult.Open();
        }

        if (Browser.Find() is not { } path)
        {
            return EngineResult.Failed("An HTML game runs in a browser out of sight. Install Google Chrome or Microsoft Edge, then try again.");
        }

        // Its frames never get a larger scale than it was started with.
        var browser = Browser.Start(path, _profile, MaxScale, OnMessage, _timeProvider);

        try
        {
            using var timeout = new CancellationTokenSource(s_startTimeout, _timeProvider);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
            await StartAsync(browser.Channel, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await browser.DisposeAsync().ConfigureAwait(false);
            return EngineResult.Failed("The browser did not answer.");
        }
        catch
        {
            await browser.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        _browser = browser;
        Watch();
        _ = WaitForEndAsync(browser);
        return EngineResult.Open();
    }

    // Completes when the page is no longer in the known status, or asks something new.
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
        ArgumentNullException.ThrowIfNull(buffer);

        lock (_lock)
        {
            length = _readyLength;

            if (length == 0)
            {
                return false;
            }

            (buffer, _readyBuffer) = (_readyBuffer, buffer);
            _readyLength = 0;
            return true;
        }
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

    // The empty size is that of the view.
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

        if (_channel is not { } channel)
        {
            return;
        }

        if (isPaused)
        {
            channel.Send("Page.stopScreencast");
        }
        else
        {
            SendStart(channel);
        }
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
        _channel?.Send("Input.dispatchMouseEvent", (Left: _width / 2, Top: _height / 2, X: -x * ScrollStep, Y: -y * ScrollStep), static (writer, scroll) =>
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

        // A named key types nothing, except Enter and Space.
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

    internal async Task StartAsync(BrowserChannel channel, CancellationToken cancellationToken)
    {
        _log.Restart();

        // The browser may answer before it has opened a page of its own, so it does not get one.
        var created = await channel.AskAsync("Target.createTarget", 0, static (writer, _) => writer.WriteString("url"u8, "about:blank"u8), cancellationToken).ConfigureAwait(false);
        var target = created.GetProperty("targetId"u8).GetString()!;
        var attached = await channel.AskAsync("Target.attachToTarget", target, static (writer, target) =>
        {
            writer.WriteString("targetId"u8, target);
            writer.WriteBoolean("flatten"u8, true);
        }, cancellationToken).ConfigureAwait(false);
        channel.SetSession(attached.GetProperty("sessionId"u8).GetString()!);

        lock (_lock)
        {
            _readyLength = 0;
        }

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

        SendView(channel);

        // Otherwise the page is hidden, and the game stands still, soon after the display of this computer turns off.
        // The page crashes now and then when it opens before the browser is done with this.
        await channel.AskAsync("Emulation.setFocusEmulationEnabled", 0, static (writer, _) => writer.WriteBoolean("enabled"u8, true), cancellationToken).ConfigureAwait(false);
        _channel = channel;

        if (!_isPaused)
        {
            SendStart(channel);
        }

        channel.Send("Page.navigate", 0, static (writer, _) => writer.WriteString("url"u8, Origin + "/"));
    }

    // Without a limit the frames have the scale the browser was started with, whatever the page has now.
    private void SendStart(BrowserChannel channel)
    {
        channel.Send("Page.startScreencast", (Width: (int)Math.Ceiling(_width * _scale), Height: (int)Math.Ceiling(_height * _scale)), static (writer, max) =>
        {
            writer.WriteString("format"u8, "jpeg"u8);
            writer.WriteNumber("quality"u8, 85);
            writer.WriteNumber("maxWidth"u8, max.Width);
            writer.WriteNumber("maxHeight"u8, max.Height);
        });
    }

    private void SendView(BrowserChannel channel)
    {
        channel.Send("Emulation.setDeviceMetricsOverride", (Width: _width, Height: _height, Scale: _scale), static (writer, view) =>
        {
            writer.WriteNumber("width"u8, view.Width);
            writer.WriteNumber("height"u8, view.Height);
            writer.WriteNumber("deviceScaleFactor"u8, view.Scale);
            writer.WriteBoolean("mobile"u8, false);
        });
    }

    private void UpdateView()
    {
        var size = _size.IsEmpty ? _view : _size;
        var scale = _viewScale;

        if (!_size.IsEmpty)
        {
            // Enough pixels to look sharp in the view. Whole numbers, because games draw pixel art for them.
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

        if (_channel is { } channel)
        {
            SendView(channel);

            if (!_isPaused)
            {
                // A running screencast ignores a new limit.
                channel.Send("Page.stopScreencast");
                SendStart(channel);
            }
        }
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
        if (message.Method.SequenceEqual("Page.screencastFrame"u8))
        {
            ReceiveFrame(message.Content);
        }
        else if (message.Method.SequenceEqual("Fetch.requestPaused"u8))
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
            // The browser itself goes on without the page. Closing it makes the engine open again.
            _channel?.Dispose();
        }
    }

    private void ReceiveFrame(ReadOnlySpan<byte> content)
    {
        var reader = new Utf8JsonReader(content);
        reader.Read();
        var length = 0;
        var number = 0;

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            if (reader.ValueTextEquals("data"u8))
            {
                reader.Read();
                var needed = Base64.GetMaxDecodedFromUtf8Length(reader.ValueSpan.Length);

                if (_writeBuffer.Length < needed)
                {
                    _writeBuffer = new byte[needed * 2];
                }

                if (Base64.DecodeFromUtf8(reader.ValueSpan, _writeBuffer, out _, out length) != OperationStatus.Done)
                {
                    length = 0;
                }
            }
            else if (reader.ValueTextEquals("sessionId"u8))
            {
                reader.Read();
                number = reader.GetInt32();
            }
            else
            {
                reader.Skip();
            }
        }

        _channel?.Send("Page.screencastFrameAck", number, static (writer, number) => writer.WriteNumber("sessionId"u8, number));

        if (length == 0)
        {
            return;
        }

        lock (_lock)
        {
            (_writeBuffer, _readyBuffer) = (_readyBuffer, _writeBuffer);
            _readyLength = length;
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
            // The agent may be replacing it right now, and the page reloads after that.
        }

        // Every browser asks for this one, whether the page has it or not.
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

    // The page stands still until its dialog is answered, and nobody could see it.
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

    // Several files usually change together.
    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        if (!e.FullPath.EndsWith(".meta", StringComparison.Ordinal))
        {
            _reloadTimer?.Change(s_reloadDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Reload()
    {
        if (_channel is { } channel)
        {
            _log.Restart();
            channel.Send("Page.reload", 0, static (writer, _) => writer.WriteBoolean("ignoreCache"u8, true));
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

        lock (_lock)
        {
            _readyLength = 0;
        }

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
