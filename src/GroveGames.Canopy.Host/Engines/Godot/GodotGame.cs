using System.Buffers.Binary;
using System.ComponentModel;
using System.Text;
using System.Threading.Channels;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Engines.Godot;

// One project's running game. It runs again when its files change.
internal sealed class GodotGame : IGameStream
{
    private const int MinSide = 16;
    private const int MaxSide = 8192;
    private static readonly TimeSpan s_changeDelay = TimeSpan.FromSeconds(1);

    private readonly Project _project;
    private readonly string? _editor;
    private readonly TimeProvider _timeProvider;
    private readonly GameLog _log;
    private readonly FrameBuffer _frames;
    private readonly Lock _lock;
    private readonly Channel<bool> _runs;
    private CancellationTokenSource? _source;
    private Task _running;
    private volatile GodotChannel? _channel;
    private FileSystemWatcher? _watcher;
    private ITimer? _changeTimer;
    private TaskCompletionSource _change;
    private EngineResult _state;
    private volatile bool _isRunning;
    private bool _isPaused;
    private GameSize _size;
    private GameSize _view;

    public bool IsRunning => _isRunning;
    public bool HasFrame => _frames.HasFrame;

    public event Action? RunningChanged;
    public event Action? FrameReady;

    public GodotGame(Project project, string? editor, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _project = project;
        _editor = editor;
        _timeProvider = timeProvider;
        _log = new GameLog(project.EngineLogPath);
        _frames = new FrameBuffer();
        _lock = new Lock();
        _runs = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
        _running = Task.CompletedTask;
        _change = CreateChange();
        _state = EngineResult.Closed();
        _view = new GameSize(1280, 720);
    }

    public async Task<EngineResult> OpenAsync(CancellationToken cancellationToken)
    {
        if (_source is not null)
        {
            return EngineResult.Open();
        }

        if (!OperatingSystem.IsMacOS())
        {
            return EngineResult.Failed("Godot games only run on macOS for now.");
        }

        var usesCSharp = new GodotProject(_project.Directory).UsesCSharp;

        if ((_editor ?? await GodotEditor.FindAsync(usesCSharp, cancellationToken).ConfigureAwait(false)) is not { } editor)
        {
            return EngineResult.Failed(usesCSharp
                ? "This project uses C#. Install the .NET edition of Godot in the Applications folder, then try again."
                : "Install Godot in the Applications folder, then try again.");
        }

        if (await GodotEditor.GetVersionAsync(editor, cancellationToken).ConfigureAwait(false) is not { } version || version < GodotEditor.Oldest)
        {
            return EngineResult.Failed($"Canopy needs Godot {GodotEditor.Oldest} or newer. This one does not say it is: {editor}");
        }

        PrivateFiles.CreateDirectory(_project.GodotPath);
        var runner = Path.Combine(_project.GodotPath, "runner.gd");
        await WriteRunnerAsync(runner, cancellationToken).ConfigureAwait(false);
        _log.Restart();
        var first = await PrepareAsync(editor, cancellationToken).ConfigureAwait(false);

        _source = new CancellationTokenSource();
        _runs.Reader.TryRead(out _);
        Watch();
        SetState(EngineResult.Open());
        _running = RunAsync(editor, runner, first, _source.Token);
        return EngineResult.Open();
    }

    // Completes when the game is no longer in the known status.
    public async Task<EngineResult> WaitAsync(EngineStatus known, CancellationToken cancellationToken)
    {
        while (true)
        {
            Task change;

            lock (_lock)
            {
                if (_state.Status != known)
                {
                    return _state;
                }

                change = _change.Task;
            }

            await change.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Does nothing when it runs already.
    public void Restart()
    {
        _runs.Writer.TryWrite(true);
    }

    public void RunAgain()
    {
        lock (_lock)
        {
            if (_state.Status != EngineStatus.Question)
            {
                return;
            }
        }

        _runs.Writer.TryWrite(true);
    }

    public async Task CloseAsync()
    {
        if (Interlocked.Exchange(ref _source, null) is not { } source)
        {
            return;
        }

        _watcher?.Dispose();
        _changeTimer?.Dispose();
        await source.CancelAsync().ConfigureAwait(false);
        await _running.ConfigureAwait(false);
        source.Dispose();
        _log.Dispose();
        SetState(EngineResult.Closed());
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
            _view = new GameSize(Math.Clamp((int)Math.Round(width * scale), MinSide, MaxSide), Math.Clamp((int)Math.Round(height * scale), MinSide, MaxSide));

            if (_size.IsEmpty && _channel is { } channel)
            {
                SendSize(channel);
            }
        }
    }

    // The empty size is that of the view.
    public void SetSize(GameSize size)
    {
        lock (_lock)
        {
            if (size == _size)
            {
                return;
            }

            _size = size;

            if (_channel is { } channel)
            {
                SendSize(channel);
            }
        }
    }

    public void SetPaused(bool isPaused)
    {
        lock (_lock)
        {
            _isPaused = isPaused;
            _channel?.SendCommand("canopy:paused", GodotValue.Boolean(isPaused));
        }
    }

    public void SendPointer(GamePointerPhase phase, GamePointerButton button, double x, double y)
    {
        var number = button switch
        {
            GamePointerButton.Right => 2,
            GamePointerButton.Middle => 3,
            _ => 1,
        };

        _channel?.SendCommand("canopy:pointer", GodotValue.Integer((int)phase), GodotValue.Integer(number), GodotValue.Number(x), GodotValue.Number(y));
    }

    public void SendScroll(double x, double y)
    {
        _channel?.SendCommand("canopy:scroll", GodotValue.Number(x), GodotValue.Number(y));
    }

    public void SendKey(ushort usage, string text, bool isPressed)
    {
        ArgumentNullException.ThrowIfNull(text);

        var place = GodotKey.GetPlace(usage);

        if (place == 0)
        {
            return;
        }

        var unicode = text.Length > 0 && !char.IsControl(text[0]) && Rune.TryGetRuneAt(text, 0, out var rune) ? rune.Value : 0;

        _channel?.SendCommand("canopy:key", GodotValue.Integer(place), GodotValue.Integer(GodotKey.GetKey(place, text)), GodotValue.Integer(unicode), GodotValue.Boolean(isPressed));
    }

    public void ResetInput()
    {
        _channel?.SendCommand("canopy:reset");
    }

    private static TaskCompletionSource CreateChange()
    {
        return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static async Task WriteRunnerAsync(string path, CancellationToken cancellationToken)
    {
        await using var resource = typeof(GodotGame).Assembly.GetManifestResourceStream("GroveGames.Canopy.Host.Engines.Godot.runner.gd")!;
        await using var file = PrivateFiles.Open(path, FileMode.Create);
        await resource.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
    }

    // Until the tab closes. Files that change start the next run, and so does the user after the game ended.
    private async Task RunAsync(string editor, string runner, EngineResult result, CancellationToken cancellationToken)
    {
        GodotProcess? process = null;

        try
        {
            while (true)
            {
                var next = _runs.Reader.ReadAsync(cancellationToken).AsTask();

                // The picture of the last run stays until the next one has its own.
                _channel = null;

                if (process is not null)
                {
                    await process.DisposeAsync().ConfigureAwait(false);
                    process = null;
                }

                if (result.Status == EngineStatus.Open)
                {
                    SetState(result);

                    try
                    {
                        process = GodotProcess.Start(editor, _project.Directory, runner, Path.Combine(_project.GodotPath, "game.sock"), OnMessage, _log, _timeProvider);
                        result = await WatchAsync(process, next, cancellationToken).ConfigureAwait(false);
                    }
                    catch (IOException exception)
                    {
                        result = EngineResult.Question("Godot did not start.", exception.Message, [new EngineChoice(EngineChoiceKind.Answer, "Try again", string.Empty)]);
                    }
                }

                if (result.Status == EngineStatus.Question)
                {
                    ShowRunning(false);
                    SetState(result);
                    await next.ConfigureAwait(false);
                }

                process?.Mute();
                _log.Restart();

                do
                {
                    result = await PrepareAsync(editor, cancellationToken).ConfigureAwait(false);
                }
                while (_runs.Reader.TryRead(out _));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The tab closes.
        }

        _channel = null;

        if (process is not null)
        {
            await process.DisposeAsync().ConfigureAwait(false);
        }

        ShowRunning(false);
    }

    // Returns a question when the game ended, and the state of an open one when it should run again.
    private async Task<EngineResult> WatchAsync(GodotProcess process, Task next, CancellationToken cancellationToken)
    {
        if (await process.ConnectAsync(cancellationToken).ConfigureAwait(false) is { } channel)
        {
            lock (_lock)
            {
                SendDisplay(channel);
                SendSize(channel);
                _channel = channel;
            }

            channel.Start();
            _ = process.ReceivePicturesAsync(_frames, OnPicture, cancellationToken);
        }

        var exit = process.WaitForExitAsync(cancellationToken);

        if (await Task.WhenAny(exit, next).ConfigureAwait(false) == next)
        {
            await next.ConfigureAwait(false);
            return EngineResult.Open();
        }

        var again = new EngineChoice(EngineChoiceKind.Answer, "Run again", string.Empty);

        if (await exit.ConfigureAwait(false) == 0)
        {
            return EngineResult.Question("The game ended.", string.Empty, [again]);
        }

        var errors = process.Errors;
        return EngineResult.Question("The game stopped.", errors, [
            new EngineChoice(EngineChoiceKind.AskAgent, "Ask to fix it", $"The game stopped by itself. Find out why and fix it. The whole log is in {_project.EngineLogPath}. It starts with:\n\n{errors}"),
            again,
        ]);
    }

    // Builds and imports what changed. A question when the game cannot run.
    private async Task<EngineResult> PrepareAsync(string editor, CancellationToken cancellationToken)
    {
        try
        {
            var project = new GodotProject(_project.Directory);

            if (project.UsesCSharp && await BuildAsync(project.BuildPath, cancellationToken).ConfigureAwait(false) is { Length: > 0 } errors)
            {
                _log.Write(errors);
                return EngineResult.Question("The C# code does not build.", errors, [
                    new EngineChoice(EngineChoiceKind.AskAgent, "Ask to fix it", $"The C# code does not build, so the game cannot run. Fix these errors:\n\n{errors}"),
                    new EngineChoice(EngineChoiceKind.Answer, "Try again", string.Empty),
                ]);
            }

            await GodotProcess.ImportAsync(editor, _project.Directory, _log, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            // It goes wrong again when the game starts, and is told then.
            _log.Write(exception.Message);
        }

        return EngineResult.Open();
    }

    private static async Task<string> BuildAsync(string projectPath, CancellationToken cancellationToken)
    {
        return LoginShell.Find("dotnet", await LoginShell.GetPathAsync(cancellationToken).ConfigureAwait(false)) is { } dotnet
            ? await GodotProcess.BuildAsync(dotnet, projectPath, cancellationToken).ConfigureAwait(false)
            : "The .NET SDK is not installed, or not in the PATH of your shell.";
    }

    // Runs on the channel's thread.
    private void OnMessage(GodotMessage message)
    {
        if (message.Name.SequenceEqual("canopy:ready"u8))
        {
            lock (_lock)
            {
                _channel?.SendCommand("canopy:paused", GodotValue.Boolean(_isPaused));
            }
        }
    }

    // Runs on the thread of the pictures.
    private void OnPicture()
    {
        if (_isPaused)
        {
            _frames.Clear();
            return;
        }

        ShowRunning(true);
        FrameReady?.Invoke();
    }

    // What the editor says about the screen: its scale, dots per inch, the largest scale, its number and its brightness. Without it a point would be two pixels.
    private static void SendDisplay(GodotChannel channel)
    {
        var display = new byte[32];
        BinaryPrimitives.WriteSingleLittleEndian(display, 1);
        BinaryPrimitives.WriteSingleLittleEndian(display.AsSpan(4), 96);
        BinaryPrimitives.WriteSingleLittleEndian(display.AsSpan(8), 1);
        BinaryPrimitives.WriteDoubleLittleEndian(display.AsSpan(16), 1);
        BinaryPrimitives.WriteDoubleLittleEndian(display.AsSpan(24), 1);
        channel.Send("embed:ds_state", GodotValue.Data(display));
    }

    private void SendSize(GodotChannel channel)
    {
        var size = _size.IsEmpty ? _view : _size;
        channel.Send("embed:window_size", GodotValue.Size(size.Width, size.Height));
    }

    private void Watch()
    {
        _changeTimer = _timeProvider.CreateTimer(_ => _runs.Writer.TryWrite(true), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _watcher = new FileSystemWatcher(_project.Directory) { IncludeSubdirectories = true };
        _watcher.Changed += OnFileChanged;
        _watcher.Created += OnFileChanged;
        _watcher.Deleted += OnFileChanged;
        _watcher.Renamed += OnFileChanged;
        _watcher.EnableRaisingEvents = true;
    }

    // Several files usually change together.
    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        if (GodotProject.IsSource(Path.GetRelativePath(_project.Directory, e.FullPath)))
        {
            _changeTimer?.Change(s_changeDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void ShowRunning(bool isRunning)
    {
        if (_isRunning == isRunning)
        {
            return;
        }

        if (!isRunning)
        {
            _frames.Clear();
        }

        _isRunning = isRunning;
        RunningChanged?.Invoke();
    }

    private void SetState(EngineResult state)
    {
        TaskCompletionSource change;

        lock (_lock)
        {
            _state = state;
            change = _change;
            _change = CreateChange();
        }

        change.TrySetResult();
    }
}
