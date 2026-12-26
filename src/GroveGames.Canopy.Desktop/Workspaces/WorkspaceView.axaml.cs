using Avalonia.Controls;
using GroveGames.Canopy.Desktop.Chats;
using GroveGames.Canopy.Desktop.Games;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Desktop.Workspaces;

// What one tab holds: a project with its agent, its engine and its running game.
public sealed partial class WorkspaceView : UserControl, IAsyncDisposable
{
    private const int MaxQuickExits = 3;
    private static readonly TimeSpan s_quickExit = TimeSpan.FromMinutes(1);

    private readonly Project _project;
    private readonly IEngine? _engine;
    private readonly GameLink? _link;
    private readonly ChatPane _chat;
    private readonly TimeProvider _timeProvider;
    private IGameView? _game;
    private CancellationTokenSource? _engineSource;
    private Task _engineTask;
    private bool _isAgentAsked;
    private bool _isAsking;
    private bool _isStarted;
    private bool _disposed;

    public Project Project => _project;
    public ChatPane Chat => _chat;
    public bool IsStarted => _isStarted;
    public IEngine? Engine => _engine;
    public string Title => _chat.Title.Length > 0 ? _chat.Title : _project.Name;
    public bool NeedsAnswer => _isAsking || _chat.NeedsAnswer;

    public event Action<WorkspaceView, string>? CloseRequested;
    public event Action? ActivityChanged;

    public WorkspaceView(Project project, IAgent agent, IEngine? engine, GameLink? link, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _project = project;
        _engine = engine;
        _link = link;
        _timeProvider = timeProvider;
        _engineTask = Task.CompletedTask;
        InitializeComponent();
        _chat = new ChatPane(agent, project, engine?.GetInstructions(project.Directory) ?? string.Empty);
        _chat.Ready += OnChatReady;
        _chat.TurnEnded += OnTurnEnded;
        _chat.ActivityChanged += () => ActivityChanged?.Invoke();
        ChatHost.Child = _chat;
        ShowStatus("No game running");
    }

    // A tab does nothing until it is first looked at, so many tabs do not start many engines at once.
    public void Show()
    {
        IsVisible = true;

        if (!_isStarted)
        {
            _isStarted = true;

            if (_engine?.GetStream(_project.Directory) is { } stream)
            {
                AddGame(new StreamGameView(stream));
            }
            else if (_link is not null && OperatingSystem.IsMacOS())
            {
                AddGame(new GameView(_link));
                _link.Start();
            }

            _ = _chat.StartAsync();
        }

        SetPaused(false);
    }

    public void Hide()
    {
        IsVisible = false;
        SetPaused(true);
    }

    // Returns false when the user must decide something before the engine can close.
    public async Task<bool> CloseEngineAsync(string answer)
    {
        if (_engine is null || !_isStarted)
        {
            return true;
        }

        await StopWatchingAsync();
        ShowStatus($"Closing {_engine.Name}…");
        var result = await _engine.CloseAsync(_project.Directory, answer, CancellationToken.None);

        switch (result.Status)
        {
            case EngineStatus.Question:
                ShowQuestion(result, value => CloseRequested?.Invoke(this, value));
                return false;
            case EngineStatus.Failed:
                ShowStatus($"{_engine.Name} did not close.", result.Details);
                AddAction("Try again", true, () => CloseRequested?.Invoke(this, string.Empty));
                return false;
            default:
                ShowClosed();
                return true;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await StopWatchingAsync();
        _link?.Dispose();
        await _chat.DisposeAsync();
    }

    private void AddGame<T>(T game) where T : Control, IGameView
    {
        _game = game;
        game.RunningChanged += OnRunningChanged;
        GameHost.Children.Add(game);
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

    // Opens the engine, and opens it again when it crashes, unless it keeps crashing right away.
    private async Task RunEngineAsync(IEngine engine, string answer, CancellationTokenSource source)
    {
        var quickExits = 0;
        ShowStatus($"Opening {engine.Name}… The first time can take several minutes, and macOS may ask to allow access to the folder.");

        try
        {
            while (true)
            {
                var result = await engine.OpenAsync(_project.Directory, answer, source.Token);
                answer = string.Empty;

                if (result.Status != EngineStatus.Open)
                {
                    ShowProblem(engine, result);
                    break;
                }

                ShowReady(engine);
                var opened = _timeProvider.GetTimestamp();
                await WatchAsync(engine, source.Token);
                quickExits = _timeProvider.GetElapsedTime(opened) < s_quickExit ? quickExits + 1 : 0;

                if (quickExits == MaxQuickExits)
                {
                    ShowStatus($"{engine.Name} keeps stopping right after it opens.");
                    AddAction("Try again", true, StartEngine);
                    break;
                }

                ShowStatus($"{engine.Name} stopped unexpectedly. Opening it again…");
            }
        }
        catch (OperationCanceledException)
        {
            // The tab is closing the engine.
            return;
        }
        catch (IOException exception)
        {
            ShowStatus($"{engine.Name} did not open.", exception.Message);
            AddAction("Try again", true, StartEngine);
        }

        if (_engineSource == source)
        {
            _engineSource = null;
            source.Dispose();
        }
    }

    // Returns when the engine is gone, and asks what it asks until then.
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

    private async void AnswerEngine(IEngine engine, string answer)
    {
        ShowStatus($"Answering {engine.Name}…");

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

        ShowStatus($"{engine.Name} did not open.", result.Details);
        AddAction("Try again", true, StartEngine);
    }

    // Every engine asks through here, so nothing it needs to know hides behind a dialog nobody sees.
    private void ShowQuestion(EngineResult question, Action<string> answer)
    {
        ShowStatus(question.Text, question.Details);
        SetAsking(true);

        for (var i = 0; i < question.Choices.Length; i++)
        {
            var choice = question.Choices[i];
            AddAction(choice.Label, i == 0, choice.Kind switch
            {
                EngineChoiceKind.AskAgent => () => AskAgent(choice.Value),
                _ => () => answer(choice.Value),
            });
        }
    }

    private void ShowClosed()
    {
        ShowStatus($"{_engine!.Name} is closed.");
        AddAction($"Open {_engine.Name}", true, StartEngine);
    }

    private async void AskAgent(string message)
    {
        if (await _chat.AskAsync(message))
        {
            _isAgentAsked = true;
            ShowStatus("Waiting for the agent. The engine opens when it is done.");
        }
    }

    private void SetAsking(bool isAsking)
    {
        _isAsking = isAsking;
        ShowPanel();
        ActivityChanged?.Invoke();
    }

    private void SetPaused(bool isPaused)
    {
        _game?.SetPaused(isPaused);
    }

    private void ShowStatus(string text, string details = "")
    {
        StatusText.Text = text;
        StatusDetails.Text = details;
        StatusDetails.IsVisible = details.Length > 0;
        StatusActions.Children.Clear();
        SetAsking(false);
    }

    private void AddAction(string label, bool isPrimary, Action action)
    {
        var button = new Button { Content = label };
        button.Click += (_, _) => action();

        if (isPrimary)
        {
            button.Classes.Add("accent");
        }

        StatusActions.Children.Add(button);
    }

    private void OnChatReady()
    {
        StartEngine();
    }

    private void OnTurnEnded()
    {
        if (_isAgentAsked)
        {
            _isAgentAsked = false;
            StartEngine();
        }
    }

    private void OnRunningChanged()
    {
        ShowPanel();
    }

    // A question covers the running game, which stands still until it is answered.
    private void ShowPanel()
    {
        StatusPanel.IsVisible = _isAsking || _game is not { IsRunning: true };
    }
}
