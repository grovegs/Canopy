using System.Collections.Immutable;
using System.Globalization;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Workspaces;

public sealed class LocalWorkspace : IWorkspace, IAsyncDisposable
{
    private const int MaxQuickExits = 3;
    private const int IdDigits = 16;
    private const int MaxIcon = 8 * 1024 * 1024;
    private static readonly TimeSpan s_viewDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan s_quickExit = TimeSpan.FromMinutes(1);

    private readonly Project _project;
    private readonly IEngine? _engine;
    private readonly GameLink? _link;
    private readonly GameSizes _sizes;
    private readonly TimeProvider _timeProvider;
    private readonly SynchronizationContext _context;
    private readonly WorkspaceInfo _info;
    private readonly WorkspaceActions _actions;
    private readonly AgentChat _chat;
    private readonly ProjectFiles _files;
    private readonly SharedGame? _game;
    private readonly LinkGameStream? _linkStream;
    private readonly IViewStream? _resized;
    private readonly ITimer _viewTimer;
    private WorkspaceState? _state;
    private WorkspaceNotice _notice;
    private GameSize _view;
    private CancellationTokenSource? _engineSource;
    private Task _engineTask;
    private string _branch;
    private string _repository;
    private bool _isAgentAsked;
    private bool _isAsking;
    private bool _isStarted;
    private bool _isResizing;
    private bool _isRunningCommand;
    private readonly ImmutableArray<IAgent> _agents;
    private bool _disposed;

    public Project Project => _project;
    public WorkspaceInfo Info => _info;
    public IReadOnlyList<ChatMessage> Messages => _chat.Messages;

    public GameLink? Link => _link;

    public WorkspaceState State => _state ??= new WorkspaceState(
        _chat.Title.Length > 0 ? _chat.Title : _project.Name,
        _branch,
        _isStarted,
        _chat.IsWorking,
        _isAsking,
        _game?.IsRunning == true,
        _chat.HasSaved,
        _chat.CanChooseAgent,
        _chat.Activity,
        _chat.Agent?.Name ?? string.Empty,
        _chat.Agent?.Icon ?? string.Empty,
        _sizes.GetChosen(_project.Key),
        _chat.Notice,
        _notice,
        _chat.Permission,
        null,
        _chat.Options,
        _chat.Queue,
        _chat.Usage,
        _repository);

    public event Action? StateChanged;
    public event Action<int>? MessagesChanged;

    internal event Action<LocalWorkspace, string>? CloseRequested;

    public LocalWorkspace(Project project, ImmutableArray<IAgent> agents, IEngine? engine, GameLink? link, GameSizes sizes, TimeProvider timeProvider, string tabId = "", string notice = "")
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(sizes);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(tabId);
        ArgumentNullException.ThrowIfNull(notice);

        _project = project;
        _engine = engine;
        _link = link;
        _sizes = sizes;
        _timeProvider = timeProvider;
        _context = SynchronizationContext.Current ?? new SynchronizationContext();
        _info = new WorkspaceInfo(ulong.Parse(tabId.Length > 0 ? tabId.AsSpan(0, IdDigits) : project.Key, NumberStyles.HexNumber, CultureInfo.InvariantCulture), project.Name, project.Directory, engine?.Name ?? string.Empty, engine?.Icon ?? string.Empty, GitWorktrees.IsWorktree(project.Directory), tabId);
        _actions = new WorkspaceActions();
        _files = new ProjectFiles(project.Directory, timeProvider);
        _notice = new WorkspaceNotice("No game running", string.Empty, []);
        _engineTask = Task.CompletedTask;
        _branch = string.Empty;
        _repository = string.Empty;
        _viewTimer = timeProvider.CreateTimer(_ => _context.Post(_ => ResizeEngine(), null), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        var stream = engine?.GetStream(project.Directory);

        if (link is not null && OperatingSystem.IsMacOS() && (stream is null or ILinkedStream))
        {
            var player = stream as ILinkedStream;
            player?.Link();
            _linkStream = new LinkGameStream(link, player);
            stream = _linkStream;
        }

        if (stream is not null)
        {
            _game = new SharedGame(stream);
        }

        if (stream is IViewStream resized)
        {
            resized.ViewChanged += OnViewChanged;
            _resized = resized;
        }

        if (_game is not null)
        {
            _game.RunningChanged += () => _context.Post(static workspace => ((LocalWorkspace)workspace!).Change(), this);
        }

        _chat = new AgentChat(agents, project, engine?.GetInstructions(project.Directory) ?? string.Empty, _actions);
        _chat.Changed += Change;
        _chat.MessagesChanged += first => MessagesChanged?.Invoke(first);
        _chat.Ready += StartEngine;
        _chat.TurnEnded += OnTurnEnded;

        if (notice.Length > 0)
        {
            _chat.AddNotice(notice);
        }

        _agents = agents;

        foreach (var agent in agents)
        {
            agent.Usage.Changed += OnUsageChanged;
        }
    }

    public bool HasChat => _chat.Title.Length > 0 || _chat.HasSaved;

    public GameViewer? OpenGame()
    {
        return _game?.Open();
    }

    public void Resize(GameSize size)
    {
        if ((!size.IsEmpty && !size.IsValid) || State.Size == size)
        {
            return;
        }

        _sizes.Choose(_project.Key, size);
        Change();

        if (size.IsEmpty && !_view.IsEmpty)
        {
            _viewTimer.Change(s_viewDelay, Timeout.InfiniteTimeSpan);
            return;
        }

        ResizeEngine();
    }

    public GameViewer? OpenLinkPlayer()
    {
        return _linkStream is null ? null : _game?.Open(takesFrames: false);
    }

    public void Start()
    {
        if (_isStarted || _disposed)
        {
            return;
        }

        _isStarted = true;
        ReadGit();
        _link?.Start();
        _ = _chat.StartAsync();
    }

    public Task<bool> AskAsync(string text, ImmutableArray<string> files = default, int place = 0)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (_engine is not null && files.IsDefaultOrEmpty && text.TrimEnd() is ['/', .. var name] && _engine.Commands.Any(command => command.Name == name))
        {
            return Task.FromResult(TryRunCommand(_engine, name));
        }

        return _chat.AskAsync(text, files.IsDefault ? [] : files, canWait: true, place);
    }

    public async Task<ImmutableArray<AgentCommand>> GetCommandsAsync()
    {
        var commands = await _chat.GetCommandsAsync();

        if (_engine is null)
        {
            return commands;
        }

        var own = _engine.Commands.Select(static command => new AgentCommand(command.Name, command.Description)).ToArray();
        return [.. own, .. commands.Where(command => !own.Any(engineCommand => engineCommand.Name == command.Name))];
    }

    public Task<ImmutableArray<string>> FindFilesAsync(string text)
    {
        return _files.FindAsync(text, CancellationToken.None);
    }

    public Task<bool> TakeBackAsync(int id)
    {
        return _chat.TakeBackAsync(id);
    }

    public void Choose(string optionId, string value)
    {
        _chat.Choose(optionId, value);
    }

    public Task<string?> AddFileAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        return Task.FromResult(Path.Exists(path) ? Path.GetFullPath(path) : null);
    }

    public void Interrupt()
    {
        _chat.Interrupt();
    }

    public void SendNow()
    {
        _chat.SendNow();
    }

    public void Run(int actionId)
    {
        _actions.Run(actionId);
    }

    public void Answer(string permissionId, AgentPermissionAnswer answer)
    {
        _chat.Answer(permissionId, answer);
    }

    public void Rename(string name)
    {
        _chat.Rename(name);
    }

    public void StartNew()
    {
        _chat.Switch(_chat.Log.StartNew);
    }

    public void OpenSaved(string chatId)
    {
        ArgumentNullException.ThrowIfNull(chatId);

        _chat.Switch(() => _chat.Log.Open(chatId));
    }

    public Task<ImmutableArray<SavedChat>> GetSavedAsync()
    {
        return Task.FromResult(_chat.Log.ListSaved());
    }

    public Task<byte[]?> ReadIconAsync()
    {
        return Task.Run(ReadIcon);
    }

    public async Task<bool> CloseEngineAsync(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);

        if (_engine is null || !_isStarted)
        {
            return true;
        }

        await StopWatchingAsync();
        ShowProgress($"Closing {_engine.Name}…");
        var result = await _engine.CloseAsync(_project.Directory, answer, CancellationToken.None);

        switch (result.Status)
        {
            case EngineStatus.Question:
                ShowQuestion(result, value => CloseRequested?.Invoke(this, value));
                return false;
            case EngineStatus.Failed:
                ShowStatus($"{_engine.Name} did not close.", result.Details, _actions.Add("Try again", true, () => CloseRequested?.Invoke(this, string.Empty)));
                return false;
            default:
                return true;
        }
    }

    public void ShowClosed()
    {
        if (_engine is not null && _isStarted)
        {
            ShowStatus($"{_engine.Name} is closed.", string.Empty, _actions.Add($"Open {_engine.Name}", true, StartEngine));
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        foreach (var agent in _agents)
        {
            agent.Usage.Changed -= OnUsageChanged;
        }

        if (_resized is not null)
        {
            _resized.ViewChanged -= OnViewChanged;
        }

        await _viewTimer.DisposeAsync();
        await StopWatchingAsync();
        _link?.Dispose();

        if (OperatingSystem.IsMacOS())
        {
            _linkStream?.Dispose();
        }

        await _chat.DisposeAsync();
    }

    IGameStream? IWorkspace.OpenGame()
    {
        return OpenGame();
    }

    internal void ShowRepository()
    {
        if (_isStarted)
        {
            ReadGit();
            Change();
        }
    }

    private GameSize GetEngineSize()
    {
        return State.Size.IsEmpty ? _view : State.Size;
    }

    private void SetView(GameSize view)
    {
        if (_view == view || !view.IsValid || _disposed)
        {
            return;
        }

        _view = view;

        if (State.Size.IsEmpty)
        {
            _viewTimer.Change(s_viewDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void OnViewChanged(GameSize view)
    {
        _context.Post(_ => SetView(view), null);
    }

    private void ResizeEngine()
    {
        if (_engine is not null && _engineSource is { } source)
        {
            ResizeEngine(_engine, source.Token);
        }
    }

    private bool TryRunCommand(IEngine engine, string name)
    {
        if (_disposed || _isRunningCommand || _chat.Notice is not null)
        {
            return false;
        }

        _chat.StartCommand($"/{name}");

        if (_engineSource is { } source)
        {
            RunCommand(engine, name, source.Token);
        }
        else
        {
            _chat.EndCommand($"{engine.Name} is not open.");
        }

        return true;
    }

    private async void RunCommand(IEngine engine, string name, CancellationToken cancellationToken)
    {
        _isRunningCommand = true;
        string result;

        try
        {
            result = await engine.RunAsync(_project.Directory, name, cancellationToken);
        }
        catch (IOException exception)
        {
            result = exception.Message;
        }
        catch (OperationCanceledException)
        {
            result = $"{engine.Name} closed.";
        }

        _isRunningCommand = false;

        if (!_disposed)
        {
            _chat.EndCommand(result);
        }
    }

    private byte[]? ReadIcon()
    {
        try
        {
            return _engine?.FindGameIcon(_project.Directory) is { } path && new FileInfo(path).Length <= MaxIcon ? File.ReadAllBytes(path) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task StopWatchingAsync()
    {
        if (_engineSource is { } source)
        {
            _engineSource = null;
            await source.CancelAsync();
            await _engineTask;
            source.Dispose();
        }
    }

    private void StartEngine()
    {
        StartEngine(string.Empty);
    }

    private void StartEngine(string answer)
    {
        if (_engine is null || _engineSource is not null || _disposed)
        {
            return;
        }

        _engineSource = new CancellationTokenSource();
        _engineTask = RunEngineAsync(_engine, answer, _engineSource);
    }

    private async Task RunEngineAsync(IEngine engine, string answer, CancellationTokenSource source)
    {
        var quickExits = 0;
        ShowProgress($"Opening {engine.Name}… The first time can take several minutes, and macOS may ask to allow access to the folder.");

        try
        {
            while (true)
            {
                await engine.ResizeAsync(_project.Directory, GetEngineSize(), source.Token);
                var result = await engine.OpenAsync(_project.Directory, answer, source.Token);
                answer = string.Empty;

                if (result.Status != EngineStatus.Open)
                {
                    ShowProblem(engine, result);
                    break;
                }

                ShowReady(engine);
                ResizeEngine(engine, source.Token);
                var opened = _timeProvider.GetTimestamp();
                await WatchAsync(engine, source.Token);
                quickExits = _timeProvider.GetElapsedTime(opened) < s_quickExit ? quickExits + 1 : 0;

                if (quickExits == MaxQuickExits)
                {
                    ShowStatus($"{engine.Name} keeps stopping right after it opens.", string.Empty, _actions.Add("Try again", true, StartEngine));
                    break;
                }

                ShowProgress($"{engine.Name} stopped unexpectedly. Opening it again…");
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (IOException exception)
        {
            ShowStatus($"{engine.Name} did not open.", exception.Message, _actions.Add("Try again", true, StartEngine));
        }

        if (_engineSource == source)
        {
            _engineSource = null;
            source.Dispose();
        }
    }

    private async Task WatchAsync(IEngine engine, CancellationToken cancellationToken)
    {
        var known = EngineStatus.Open;

        while (await engine.WaitAsync(_project.Directory, known, cancellationToken) is { Status: not EngineStatus.Closed } result)
        {
            known = result.Status;

            if (known == EngineStatus.Question)
            {
                ShowQuestion(result, value => AnswerEngine(engine, value));
            }
            else
            {
                ShowReady(engine);
            }
        }
    }

    private async void ResizeEngine(IEngine engine, CancellationToken cancellationToken)
    {
        if (_isResizing)
        {
            return;
        }

        _isResizing = true;

        try
        {
            GameSize size;

            do
            {
                size = GetEngineSize();
                await engine.ResizeAsync(_project.Directory, size, cancellationToken);
            }
            while (size != GetEngineSize());
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException)
        {
        }
        finally
        {
            _isResizing = false;
        }
    }

    private async void AnswerEngine(IEngine engine, string answer)
    {
        ShowProgress($"Answering {engine.Name}…");

        try
        {
            await engine.AnswerAsync(_project.Directory, answer, CancellationToken.None);
        }
        catch (IOException exception)
        {
            ShowStatus($"{engine.Name} did not get the answer.", exception.Message);
        }
    }

    private void ShowReady(IEngine engine)
    {
        ShowStatus($"{engine.Name} is ready. Ask in the chat to run the game.");
    }

    private void ShowProblem(IEngine engine, EngineResult result)
    {
        if (result.Status == EngineStatus.Question)
        {
            ShowQuestion(result, StartEngine);
            return;
        }

        ShowStatus($"{engine.Name} did not open.", result.Details, _actions.Add("Try again", true, StartEngine));
    }

    private void ShowQuestion(EngineResult question, Action<string> answer)
    {
        var actions = new WorkspaceAction[question.Choices.Length];

        for (var i = 0; i < actions.Length; i++)
        {
            var choice = question.Choices[i];
            actions[i] = _actions.Add(choice.Label, i == 0, choice.Kind switch
            {
                EngineChoiceKind.AskAgent => () => AskAgent(choice.Value),
                _ => () => answer(choice.Value),
            });
        }

        ShowNotice(true, question.Text, question.Details, actions);
    }

    private async void AskAgent(string message)
    {
        if (await _chat.AskAsync(message, [], canWait: false))
        {
            _isAgentAsked = true;
            ShowProgress("Waiting for the agent. The engine opens when it is done.");
        }
    }

    private void ShowProgress(string text)
    {
        ShowNotice(false, text, string.Empty, [], isWorking: true);
    }

    private void ShowStatus(string text, string details = "", params ReadOnlySpan<WorkspaceAction> actions)
    {
        ShowNotice(false, text, details, actions);
    }

    private void ShowNotice(bool isAsking, string text, string details, ReadOnlySpan<WorkspaceAction> actions, bool isWorking = false)
    {
        _actions.Remove(_notice);
        _notice = new WorkspaceNotice(text, details, [.. actions], isWorking);
        _isAsking = isAsking;
        Change();
    }

    private void OnTurnEnded()
    {
        ReadGit();

        if (_isAgentAsked)
        {
            _isAgentAsked = false;

            if (_engine is not null && _engineSource is not null)
            {
                AnswerEngine(_engine, string.Empty);
                return;
            }

            StartEngine();
        }
    }

    private void ReadGit()
    {
        _branch = GitWorktrees.ReadBranch(_project.Directory) ?? string.Empty;
        _repository = GitWorktrees.ReadRepository(_project.Directory) ?? string.Empty;
    }

    private void OnUsageChanged()
    {
        _context.Post(static workspace => ((LocalWorkspace)workspace!).Change(), this);
    }

    private void Change()
    {
        _state = null;
        StateChanged?.Invoke();
    }
}
