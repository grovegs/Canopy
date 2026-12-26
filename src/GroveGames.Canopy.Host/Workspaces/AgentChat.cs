using System.Text;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Workspaces;

// The conversation of one project with its agent.
internal sealed class AgentChat : IAsyncDisposable
{
    private const string Thinking = "Thinking…";

    private readonly IAgent _agent;
    private readonly Project _project;
    private readonly string _instructions;
    private readonly WorkspaceActions _actions;
    private readonly ChatLog _log;
    private readonly Queue<WorkspacePermission> _permissions;
    private readonly List<ChatMessage> _messages;
    private readonly StringBuilder _reply;
    private readonly CancellationTokenSource _disposeSource;
    private IAgentSession? _session;
    private WorkspaceNotice? _notice;
    private string _lastPrompt;
    private string _activity;
    private bool _isReplyShown;
    private bool _isReplyLonger;
    private bool _isWorking;
    private bool _isSwitching;
    private bool _disposed;

    public string Title => _log.Title;
    public bool HasSaved => _log.HasSaved;
    public bool IsWorking => _isWorking;
    public string Activity => _isWorking ? _activity : string.Empty;
    public WorkspaceNotice? Notice => _notice;
    public WorkspacePermission? Permission => _permissions.TryPeek(out var permission) ? permission : null;
    public ChatLog Log => _log;

    // A long reply arrives in many small pieces. Its text is put together only when somebody looks.
    public IReadOnlyList<ChatMessage> Messages
    {
        get
        {
            if (_isReplyLonger)
            {
                _isReplyLonger = false;
                _messages[^1] = new ChatMessage(ChatMessageKind.Agent, _reply.ToString());
            }

            return _messages;
        }
    }

    public event Action? Changed;
    public event Action<int>? MessagesChanged;
    public event Action? Ready;
    public event Action? TurnEnded;

    public AgentChat(IAgent agent, Project project, string instructions, WorkspaceActions actions)
    {
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(instructions);
        ArgumentNullException.ThrowIfNull(actions);

        _agent = agent;
        _project = project;
        _instructions = instructions;
        _actions = actions;
        _log = new ChatLog(project.ChatPath);
        _log.Load();
        _permissions = new Queue<WorkspacePermission>();
        _messages = [];
        _reply = new StringBuilder();
        _disposeSource = new CancellationTokenSource();
        _lastPrompt = string.Empty;
        _activity = Thinking;
        _notice = new WorkspaceNotice(agent.Name, string.Empty, []);
    }

    public async Task StartAsync()
    {
        ShowNotice(_agent.Name, "Checking your sign-in…");

        try
        {
            var status = await _agent.GetStatusAsync(_disposeSource.Token);

            if (status == AgentStatus.Ready)
            {
                OpenChat();
                Ready?.Invoke();
            }
            else
            {
                ShowSignIn(status);
            }
        }
        catch (OperationCanceledException)
        {
            // The tab is closing.
        }
    }

    public async Task<bool> AskAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || _isWorking || _isSwitching || _disposed || _notice is not null)
        {
            return false;
        }

        AddMessage(ChatMessageKind.User, text);
        _log.Append(new ChatEntry(ChatEntryKind.User, text));
        await SendAsync(text);
        return true;
    }

    public async void Interrupt()
    {
        if (_isWorking && _session is { } session)
        {
            await SendAsync(session, static (session, token) => session.InterruptAsync(token));
        }
    }

    // Two devices can answer the same request. Only the first one counts.
    public async void Answer(string permissionId, AgentPermissionAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(permissionId);

        if (_session is not { } session || Permission?.Id != permissionId)
        {
            return;
        }

        _permissions.Dequeue();
        Changed?.Invoke();
        await SendAsync(session, (session, token) => session.AnswerAsync(permissionId, answer, token));
    }

    public void Rename(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        _log.Append(new ChatEntry(ChatEntryKind.Title, name));
        Changed?.Invoke();
    }

    // Nothing can be sent until the agent has let go of the conversation it was in.
    public async void Switch(Action change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (_isWorking || _isSwitching || _disposed || _notice is not null)
        {
            return;
        }

        _isSwitching = true;
        await CloseSessionAsync();
        _isSwitching = false;

        if (_disposed)
        {
            return;
        }

        change();
        OpenChat();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await _disposeSource.CancelAsync();
        await CloseSessionAsync();
        _disposeSource.Dispose();
    }

    private void ShowNotice(string text, string details, params ReadOnlySpan<WorkspaceAction> actions)
    {
        _actions.Remove(_notice);
        _notice = new WorkspaceNotice(text, details, [.. actions]);
        Changed?.Invoke();
    }

    private void ShowSignIn(AgentStatus status)
    {
        if (status == AgentStatus.NotInstalled)
        {
            ShowNotice($"{_agent.Name} isn't ready on this computer", $"Install or repair it in a terminal, then check again:\n\n{_agent.InstallHint}", _actions.Add("Check again", true, () => _ = StartAsync()));
            return;
        }

        var methods = new WorkspaceAction[_agent.SignInMethods.Length];

        for (var i = 0; i < methods.Length; i++)
        {
            var method = _agent.SignInMethods[i];
            methods[i] = _actions.Add(method.Label, i == 0, () => _ = SignInAsync(method.Id));
        }

        ShowNotice($"Sign in to {_agent.Name}", "The browser opens on the computer with your project. Canopy never sees your password.", methods);
    }

    private async Task SignInAsync(string methodId)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_disposeSource.Token);
        ShowNotice("Finish in the browser", "This continues by itself once you have signed in.", _actions.Add("Cancel", false, cancel.Cancel));

        try
        {
            await _agent.SignInAsync(methodId, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            if (_disposed)
            {
                return;
            }
        }

        await StartAsync();
    }

    private void OpenChat()
    {
        _actions.Remove(_notice);
        _notice = null;
        _permissions.Clear();
        _reply.Clear();
        _isReplyShown = false;
        _isReplyLonger = false;
        _isWorking = false;
        _messages.Clear();

        foreach (var entry in _log.Load())
        {
            _messages.Add(new ChatMessage(entry.Kind == ChatEntryKind.User ? ChatMessageKind.User : ChatMessageKind.Agent, entry.Text));
        }

        MessagesChanged?.Invoke(0);
        Changed?.Invoke();
    }

    private async Task CloseSessionAsync()
    {
        if (_session is { } session)
        {
            _session = null;
            await session.DisposeAsync();
        }
    }

    private async Task SendAsync(string text)
    {
        _lastPrompt = text;
        _activity = Thinking;
        SetWorking(true);

        try
        {
            if (_session is null)
            {
                _session = await _agent.StartAsync(new AgentSessionOptions(_project.Directory, _instructions, _log.SessionId), _disposeSource.Token);
                _ = ReadEventsAsync(_session);
            }

            await _session.SendAsync(text, _disposeSource.Token);
        }
        catch (OperationCanceledException)
        {
            // The tab is closing.
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            SetWorking(false);
            AddMessage(ChatMessageKind.Notice, exception.Message);
        }
    }

    private async Task SendAsync(IAgentSession session, Func<IAgentSession, CancellationToken, Task> send)
    {
        try
        {
            await send(session, _disposeSource.Token);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The tab is closing.
        }
    }

    private async Task ReadEventsAsync(IAgentSession session)
    {
        while (await session.Events.WaitToReadAsync())
        {
            var hasText = false;

            while (_session == session && session.Events.TryRead(out var agentEvent))
            {
                hasText |= agentEvent.Kind == AgentEventKind.TextReceived;
                Handle(agentEvent);
            }

            if (_session != session)
            {
                return;
            }

            if (hasText)
            {
                ShowReply();
            }
        }
    }

    private void Handle(AgentEvent agentEvent)
    {
        switch (agentEvent.Kind)
        {
            case AgentEventKind.SessionStarted:
                _log.SetSession(agentEvent.Id);
                break;
            case AgentEventKind.SessionLost:
                _ = RestartAsync();
                break;
            case AgentEventKind.TextReceived:
                _reply.Append(agentEvent.Text);
                break;
            case AgentEventKind.MessageCompleted:
                CompleteReply();
                break;
            case AgentEventKind.ToolStarted:
                _activity = agentEvent.Title + "…";
                Changed?.Invoke();
                break;
            case AgentEventKind.PermissionRequested:
                _permissions.Enqueue(new WorkspacePermission(agentEvent.Id, agentEvent.Title, agentEvent.Text, agentEvent.CanAlwaysAllow));
                Changed?.Invoke();
                break;
            case AgentEventKind.TurnCompleted:
                EndTurn(agentEvent.IsError ? agentEvent.Text : string.Empty);
                break;
            case AgentEventKind.SignInRequired:
                _ = CloseSessionAsync();
                ShowSignIn(AgentStatus.SignedOut);
                break;
            case AgentEventKind.Stopped:
                _ = CloseSessionAsync();
                EndTurn(agentEvent.Text.Length > 0 ? agentEvent.Text : $"{_agent.Name} stopped. Send a message to start again.");
                break;
        }
    }

    private void EndTurn(string error)
    {
        CompleteReply();
        _permissions.Clear();
        SetWorking(false);
        TurnEnded?.Invoke();

        if (error.Length > 0)
        {
            AddMessage(ChatMessageKind.Notice, error);
        }
    }

    private void CompleteReply()
    {
        ShowReply();

        if (_reply.Length > 0)
        {
            _log.Append(new ChatEntry(ChatEntryKind.Agent, Messages[^1].Text));
        }

        _reply.Clear();
        _isReplyShown = false;
    }

    // The CLI no longer has the conversation, for example because it cleaned up old ones.
    private async Task RestartAsync()
    {
        _log.SetSession(null);
        await CloseSessionAsync();
        AddMessage(ChatMessageKind.Notice, $"{_agent.Name} no longer remembers the messages above and starts fresh.");
        await SendAsync(_lastPrompt);
    }

    private void ShowReply()
    {
        if (_reply.Length == 0)
        {
            return;
        }

        if (!_isReplyShown)
        {
            _isReplyShown = true;
            _messages.Add(new ChatMessage(ChatMessageKind.Agent, string.Empty));
        }

        _isReplyLonger = true;
        MessagesChanged?.Invoke(_messages.Count - 1);
    }

    // Goes after a reply that is still being written, which then has all of its text.
    private void AddMessage(ChatMessageKind kind, string text)
    {
        if (_isReplyShown)
        {
            CompleteReply();
        }

        _messages.Add(new ChatMessage(kind, text));
        MessagesChanged?.Invoke(_messages.Count - 1);
    }

    private void SetWorking(bool isWorking)
    {
        _isWorking = isWorking;
        Changed?.Invoke();
    }
}
