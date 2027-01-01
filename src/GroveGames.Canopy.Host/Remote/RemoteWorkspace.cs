using System.Collections.Immutable;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

internal sealed class RemoteWorkspace : IWorkspace
{
    private readonly RemoteWorkspaces _workspaces;
    private readonly WorkspaceInfo _info;
    private readonly List<ChatMessage> _messages;
    private readonly RemoteGameStream _game;
    private WorkspaceState _state;
    private bool _isStarted;
    private bool _isOld;

    public WorkspaceInfo Info => _info;
    public WorkspaceState State => _state;
    public IReadOnlyList<ChatMessage> Messages => _messages;
    public RemoteGameStream Game => _game;

    public event Action? StateChanged;
    public event Action<int>? MessagesChanged;

    public RemoteWorkspace(RemoteWorkspaces workspaces, WorkspaceInfo info)
    {
        ArgumentNullException.ThrowIfNull(workspaces);
        ArgumentNullException.ThrowIfNull(info);

        _workspaces = workspaces;
        _info = info;
        _messages = [];
        _game = new RemoteGameStream(workspaces, info.Id);
        _state = new WorkspaceState(info.Name, string.Empty, false, false, false, false, false, false, string.Empty, string.Empty, string.Empty, default, new WorkspaceNotice(info.Name, string.Empty, []), new WorkspaceNotice(string.Empty, string.Empty, []), null, null, []);
    }

    public IGameStream? OpenGame()
    {
        return _game;
    }

    public void Resize(GameSize size)
    {
        Send(RemoteCommandKind.Resize, size.IsEmpty ? string.Empty : size.ToString());
    }

    public void Start()
    {
        if (!_isStarted)
        {
            _isStarted = true;
            Send(RemoteCommandKind.Start);
        }
    }

    public async Task<bool> AskAsync(string text, ImmutableArray<string> files = default, int place = 0)
    {
        ArgumentNullException.ThrowIfNull(text);

        return await _workspaces.RequestAsync(RemoteCommandKind.Ask, _info.Id, text, place, files) is { IsDone: true };
    }

    public Task<string?> AddFileAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        return _workspaces.SendFileAsync(_info.Id, path, cancellationToken);
    }

    public async Task<ImmutableArray<AgentCommand>> GetCommandsAsync()
    {
        return await _workspaces.RequestAsync(RemoteCommandKind.GetCommands, _info.Id, string.Empty) is { } reply ? reply.Commands : [];
    }

    public async Task<ImmutableArray<string>> FindFilesAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return await _workspaces.RequestAsync(RemoteCommandKind.FindFiles, _info.Id, text) is { } reply ? reply.Files : [];
    }

    public async Task<bool> TakeBackAsync(int id)
    {
        return await _workspaces.RequestAsync(RemoteCommandKind.TakeBack, _info.Id, string.Empty, id) is { IsDone: true };
    }

    public void Choose(string optionId, string value)
    {
        Send(RemoteCommandKind.Choose, $"{optionId}\n{value}");
    }

    public void Interrupt()
    {
        Send(RemoteCommandKind.Interrupt);
    }

    public void SendNow()
    {
        Send(RemoteCommandKind.SendNow);
    }

    public void Run(int actionId)
    {
        Send(RemoteCommandKind.Run, string.Empty, actionId);
    }

    public void Answer(string permissionId, AgentPermissionAnswer answer)
    {
        Send(RemoteCommandKind.Answer, permissionId, (int)answer);
    }

    public void Rename(string name)
    {
        Send(RemoteCommandKind.Rename, name);
    }

    public void StartNew()
    {
        Send(RemoteCommandKind.StartNew);
    }

    public void OpenSaved(string chatId)
    {
        Send(RemoteCommandKind.OpenSaved, chatId);
    }

    public async Task<ImmutableArray<SavedChat>> GetSavedAsync()
    {
        return await _workspaces.RequestAsync(RemoteCommandKind.GetSaved, _info.Id, string.Empty) is { } reply ? reply.Saved : [];
    }

    public async Task<byte[]?> ReadIconAsync()
    {
        return (await _workspaces.RequestAsync(RemoteCommandKind.ReadIcon, _info.Id, string.Empty))?.Icon;
    }

    internal void Resume()
    {
        _isOld = false;

        if (_isStarted)
        {
            Send(RemoteCommandKind.Start);
        }

        _game.Resume();
    }

    internal void Show(WorkspaceState state)
    {
        if (_isOld && state.IsGameRunning && !state.IsAsking)
        {
            state = state.HideGame(new WorkspaceNotice("Update Canopy on the other computer to see the game.", string.Empty, []));
        }

        _state = state;
        _game.SetRunning(state.IsGameRunning);
        StateChanged?.Invoke();
    }

    internal void ShowOld()
    {
        if (!_isOld)
        {
            _isOld = true;
            Show(_state);
        }
    }

    internal void Show(RemoteChat chat)
    {
        if (chat.First < 0 || chat.First > _messages.Count)
        {
            return;
        }

        var messages = chat.Messages;

        if (chat.Known > 0 && chat.First < _messages.Count && messages.Length > 0 && chat.Known <= _messages[chat.First].Text.Length)
        {
            messages = messages.SetItem(0, new ChatMessage(messages[0].Kind, string.Concat(_messages[chat.First].Text.AsSpan(0, chat.Known), messages[0].Text)));
        }

        _messages.RemoveRange(chat.First, _messages.Count - chat.First);
        _messages.AddRange(messages);
        MessagesChanged?.Invoke(chat.First);
    }

    private void Send(RemoteCommandKind kind, string text = "", int number = 0)
    {
        _workspaces.Send(kind, _info.Id, text, number);
    }
}
