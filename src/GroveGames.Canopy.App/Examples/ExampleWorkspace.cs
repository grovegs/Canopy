using System.Collections.Immutable;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Examples;

internal sealed class ExampleWorkspace : IWorkspace, IDisposable
{
    private const string Name = "Example game";
    private const string Icon = "M1,3 L15,3 L15,13 L1,13 Z M1,6 L15,6 M6,8 L4,9.5 L6,11 M10,8 L12,9.5 L10,11";
    private const string Welcome = "This is an example, to try Canopy without a computer. **The game is real, my answers are prepared**, and nothing you write leaves this device.\n\nOpen the game and catch some leaves. Then ask me for a change:\n\n- Make the leaves faster\n- Make them slower\n- Add more leaves\n- Make them golden";
    private const string Unknown = "In this example I only know a few changes: **faster**, **slower**, **more** or **golden** leaves.\n\nWith Canopy on your computer, your own agent answers here and works on your own game.";
    private static readonly TimeSpan s_thinking = TimeSpan.FromSeconds(1.2);

    private readonly TimeProvider _timeProvider;
    private readonly ExampleGame _game;
    private readonly WorkspaceInfo _info;
    private readonly List<ChatMessage> _messages;
    private readonly ImmutableArray<AgentMeter> _usage;
    private CancellationTokenSource _turn;
    private WorkspaceState _state;
    private ExampleChange _asked;
    private string _title;
    private GameSize _size;
    private int _lastPermission;

    public WorkspaceInfo Info => _info;
    public WorkspaceState State => _state;
    public IReadOnlyList<ChatMessage> Messages => _messages;

    public event Action? StateChanged;
    public event Action<int>? MessagesChanged;

    public ExampleWorkspace(ExampleGame game, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _game = game;
        _timeProvider = timeProvider;
        _info = new WorkspaceInfo(1, Name, string.Empty, "HTML", Icon);
        _messages = [new ChatMessage(ChatMessageKind.Agent, Welcome)];
        _turn = new CancellationTokenSource();
        _title = Name;
        var now = timeProvider.GetUtcNow();
        _usage = [new AgentMeter("5 hours", string.Empty, 38, now.AddHours(3)), new AgentMeter("Week", string.Empty, 19, now.AddDays(4))];
        _state = CreateState(string.Empty, null);
    }

    public static ExampleChange FindChange(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return Mentions(text, "slow") ? ExampleChange.Slower
            : Mentions(text, "fast") || Mentions(text, "speed") ? ExampleChange.Faster
            : Mentions(text, "gold") || Mentions(text, "yellow") || Mentions(text, "color") ? ExampleChange.Golden
            : Mentions(text, "more") || Mentions(text, "add") ? ExampleChange.More
            : ExampleChange.None;
    }

    public IGameStream? OpenGame()
    {
        return _game;
    }

    public void Resize(GameSize size)
    {
        _size = size;
        _game.Resize(size);
        Show(_state.Activity, _state.Permission);
    }

    public void Start()
    {
    }

    public Task<bool> AskAsync(string text, ImmutableArray<string> files = default, int place = 0)
    {
        if (_state.IsWorking || string.IsNullOrWhiteSpace(text))
        {
            return Task.FromResult(false);
        }

        Add(ChatMessageKind.User, text);
        Show("Thinking…", null);
        _ = ReplyAsync(FindChange(text), _turn.Token);
        return Task.FromResult(true);
    }

    public Task<string?> AddFileAsync(string path, CancellationToken cancellationToken)
    {
        return Task.FromResult<string?>(null);
    }

    public Task<ImmutableArray<AgentCommand>> GetCommandsAsync()
    {
        return Task.FromResult(ImmutableArray<AgentCommand>.Empty);
    }

    public Task<ImmutableArray<string>> FindFilesAsync(string text)
    {
        return Task.FromResult(ImmutableArray<string>.Empty);
    }

    public Task<bool> TakeBackAsync(int id)
    {
        return Task.FromResult(false);
    }

    public void Choose(string optionId, string value)
    {
    }

    public void Interrupt()
    {
        EndTurn();
        Show(string.Empty, null);
    }

    public void SendNow()
    {
    }

    public void Run(int actionId)
    {
    }

    public void Answer(string permissionId, AgentPermissionAnswer answer)
    {
        if (_state.Permission?.Id != permissionId)
        {
            return;
        }

        if (answer == AgentPermissionAnswer.Deny)
        {
            Add(ChatMessageKind.Agent, "OK, I left the game as it is.");
            Show(string.Empty, null);
            return;
        }

        Show("Editing leaves.js…", null);
        _ = ApplyAsync(_asked, _turn.Token);
    }

    public void Rename(string name)
    {
        _title = string.IsNullOrWhiteSpace(name) ? Name : name;
        Show(_state.Activity, _state.Permission);
    }

    public void StartNew()
    {
        EndTurn();
        _messages.Clear();
        _messages.Add(new ChatMessage(ChatMessageKind.Agent, Welcome));
        MessagesChanged?.Invoke(0);
        Show(string.Empty, null);
    }

    public void OpenSaved(string chatId)
    {
    }

    public Task<ImmutableArray<SavedChat>> GetSavedAsync()
    {
        return Task.FromResult(ImmutableArray<SavedChat>.Empty);
    }

    public Task<byte[]?> ReadIconAsync()
    {
        return Task.FromResult<byte[]?>(null);
    }

    public void Dispose()
    {
        _turn.Cancel();
        _turn.Dispose();
        _game.Dispose();
    }

    private static bool Mentions(string text, string word)
    {
        return text.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    private static string DescribeEdit(ExampleChange change)
    {
        return change switch
        {
            ExampleChange.Faster => "- const speed = 1;\n+ const speed = 1.6;",
            ExampleChange.Slower => "- const speed = 1;\n+ const speed = 0.6;",
            ExampleChange.More => "- const leaves = 7;\n+ const leaves = 14;",
            _ => "- const color = \"green\";\n+ const color = \"gold\";",
        };
    }

    private static string DescribeResult(ExampleChange change)
    {
        return change switch
        {
            ExampleChange.Faster => "The leaves fall faster now.",
            ExampleChange.Slower => "The leaves take their time now.",
            ExampleChange.More => "There are twice as many leaves now.",
            _ => "The leaves are golden now.",
        };
    }

    private async Task ReplyAsync(ExampleChange change, CancellationToken cancellationToken)
    {
        if (!await WaitAsync(cancellationToken))
        {
            return;
        }

        if (change == ExampleChange.None)
        {
            Add(ChatMessageKind.Agent, Unknown);
            Show(string.Empty, null);
            return;
        }

        _asked = change;
        Show("Waiting for your answer", new WorkspacePermission($"example-{++_lastPermission}", "Edit leaves.js", DescribeEdit(change), canAlwaysAllow: false));
    }

    private async Task ApplyAsync(ExampleChange change, CancellationToken cancellationToken)
    {
        if (!await WaitAsync(cancellationToken))
        {
            return;
        }

        _game.Apply(change);
        Add(ChatMessageKind.Agent, $"{DescribeResult(change)} Open the game to see it.");
        Show(string.Empty, null);
    }

    private async Task<bool> WaitAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(s_thinking, _timeProvider, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        return !cancellationToken.IsCancellationRequested;
    }

    private void EndTurn()
    {
        _turn.Cancel();
        _turn.Dispose();
        _turn = new CancellationTokenSource();
    }

    private void Add(ChatMessageKind kind, string text)
    {
        _messages.Add(new ChatMessage(kind, text));
        MessagesChanged?.Invoke(_messages.Count - 1);
    }

    private void Show(string activity, WorkspacePermission? permission)
    {
        _state = CreateState(activity, permission);
        StateChanged?.Invoke();
    }

    private WorkspaceState CreateState(string activity, WorkspacePermission? permission)
    {
        return new WorkspaceState(_title, string.Empty, isStarted: true, activity.Length > 0, isAsking: false, isGameRunning: true, hasSaved: false, canChooseAgent: false, activity, "Example", string.Empty, _size, null, new WorkspaceNotice(string.Empty, string.Empty, []), permission, null, [], default, _usage, _info.Name);
    }
}
