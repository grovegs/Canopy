using System.Collections.Immutable;
using System.Text;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Workspaces;

internal sealed class AgentChat : IAsyncDisposable
{
    private const string RunningCommand = "Working on it…";
    private const string Thinking = "Thinking…";

    private readonly ImmutableArray<IAgent> _agents;
    private readonly Project _project;
    private readonly string _instructions;
    private readonly WorkspaceActions _actions;
    private readonly ChatLog _log;
    private readonly Queue<WorkspacePermission> _permissions;
    private readonly List<PendingMessage> _pending;
    private readonly List<ChatMessage> _messages;
    private readonly List<WaitingMessage> _takenWhileStopping;
    private readonly StringBuilder _reply;
    private readonly CancellationTokenSource _disposeSource;
    private IAgent? _agent;
    private ImmutableArray<IAgent> _installed;
    private IAgentSession? _session;
    private WorkspaceNotice? _notice;
    private ImmutableArray<AgentSetting> _settings;
    private ImmutableArray<AgentSetting> _sessionSettings;
    private AgentFeatures _features;
    private Task _featuresTask;
    private string? _acceptedHolder;
    private string _chatVersion;
    private string _lastPrompt;
    private ImmutableArray<string> _lastFiles;
    private string _activity;
    private int _lastPendingId;
    private bool _isOffering;
    private bool _awaitsTaken;
    private bool _isStopping;
    private bool _isSendingNow;
    private bool _isReplyShown;
    private bool _isReplyLonger;
    private bool _isWorking;
    private bool _isSwitching;
    private bool _isChoosing;
    private bool _disposed;

    public IAgent? Agent => _agent;
    public bool CanChooseAgent => _installed.Length > 1;
    public string Title => _log.Title;
    public bool HasSaved => _log.HasSaved;
    public bool IsWorking => _isWorking;
    public string Activity => _isWorking ? _activity : string.Empty;
    public WorkspaceNotice? Notice => _notice;
    public WorkspacePermission? Permission => _permissions.TryPeek(out var permission) ? permission : null;
    public ChatLog Log => _log;
    public ImmutableArray<WaitingMessage> Queue => [.. _pending.Select(static pending => pending.Message)];
    public ImmutableArray<AgentOption> Options => _features.Options;
    public ImmutableArray<AgentMeter> Usage => _agent?.Usage.Meters ?? [];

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

    public AgentChat(ImmutableArray<IAgent> agents, Project project, string instructions, WorkspaceActions actions)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(instructions);
        ArgumentNullException.ThrowIfNull(actions);

        _agents = agents;
        _installed = [];
        _project = project;
        _instructions = instructions;
        _actions = actions;
        _log = new ChatLog(project.ChatPath);
        _log.Load();
        _permissions = new Queue<WorkspacePermission>();
        _pending = [];
        _messages = [];
        _takenWhileStopping = [];
        _reply = new StringBuilder();
        _disposeSource = new CancellationTokenSource();
        _chatVersion = string.Empty;
        _lastPrompt = string.Empty;
        _lastFiles = [];
        _settings = [];
        _sessionSettings = [];
        _featuresTask = Task.CompletedTask;
        _activity = Thinking;
        _notice = new WorkspaceNotice(project.Name, string.Empty, []);
    }

    public async Task StartAsync()
    {
        _isChoosing = false;

        try
        {
            if (_agent is null)
            {
                ShowProgress(_project.Name, "Looking for your agents…");
            }

            var found = await Task.WhenAll(_agents.Select(agent => agent.IsInstalledAsync(_disposeSource.Token)));
            _installed = [.. _agents.Where((_, i) => found[i])];

            if ((FindOwner() ?? (_installed.Length == 1 ? _installed[0] : null)) is not { } agent)
            {
                if (_installed.IsEmpty)
                {
                    AskForAgent(_agents, "None of them is on this computer yet. Choose one to install it.");
                    return;
                }

                AskForAgent(_installed, "The conversation stays with it. You can choose another one for the next chat.");
                return;
            }

            _log.SetAgent(agent.Id);

            SetAgent(agent);
            ShowProgress(agent.Name, "Checking your sign-in…");
            var status = await agent.GetStatusAsync(_project.Directory, _disposeSource.Token);

            if (status == AgentStatus.Ready)
            {
                OpenChat();
                _featuresTask = LoadFeaturesAsync();
                Ready?.Invoke();
            }
            else
            {
                ShowSignIn(agent, status);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async Task<bool> AskAsync(string text, ImmutableArray<string> files, bool canWait, int place = 0)
    {
        if ((string.IsNullOrWhiteSpace(text) && files.IsEmpty) || _isSwitching || _disposed || _notice is not null || (_isWorking && !canWait))
        {
            return false;
        }

        AddPending(text, files, place);

        if (_isWorking)
        {
            Changed?.Invoke();
            _ = OfferAsync();
            return true;
        }

        await SendPendingAsync(Task.CompletedTask);
        return true;
    }

    public void AddNotice(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);

        AddMessage(ChatMessageKind.Notice, text);
    }

    public void StartCommand(string command)
    {
        ArgumentNullException.ThrowIfNull(command);

        AddMessage(ChatMessageKind.User, command);
        AddMessage(ChatMessageKind.Result, RunningCommand);
    }

    public void EndCommand(string result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (_messages.FindLastIndex(static message => message.Kind == ChatMessageKind.Result && message.Text == RunningCommand) is >= 0 and var index)
        {
            _messages[index] = new ChatMessage(ChatMessageKind.Result, result);
            MessagesChanged?.Invoke(index);
        }
    }

    public async Task<bool> TakeBackAsync(int id)
    {
        PendingMessage[] wanted = [.. _pending.Where(pending => id == 0 || pending.Message.Id == id)];

        foreach (var pending in wanted)
        {
            if (pending.IsGiven && await TakeBackAsync(pending))
            {
                pending.SetGiven(false);
            }
        }

        var isDone = wanted.Length > 0 && Array.TrueForAll(wanted, pending => !pending.IsGiven && _pending.Contains(pending));

        if (isDone)
        {
            _pending.RemoveAll(wanted.Contains);
            Changed?.Invoke();
        }

        EndAwaitedTurn();
        return isDone;
    }

    public void Choose(string optionId, string value)
    {
        ArgumentNullException.ThrowIfNull(optionId);
        ArgumentNullException.ThrowIfNull(value);

        if (_disposed || !Options.Any(option => option.Id == optionId && option.Choices.Any(choice => choice.Value == value)))
        {
            return;
        }

        SetSetting(optionId, value);
    }

    public async Task<ImmutableArray<AgentCommand>> GetCommandsAsync()
    {
        await _featuresTask;
        return _features.Commands;
    }

    public async void Interrupt()
    {
        if (_isWorking && _session is { } session)
        {
            _isStopping = true;
            _isSendingNow = false;
            await SendAsync(session, static (session, token) => session.InterruptAsync(token));
        }
    }

    public void SendNow()
    {
        if (_pending.Count == 0 || _awaitsTaken)
        {
            return;
        }

        if (!_isStopping)
        {
            Interrupt();
        }

        _isSendingNow = _isStopping;
    }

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

    public async void Switch(Action change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (_isWorking || _isSwitching || _disposed || (_notice is not null && !_isChoosing))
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

        _pending.Clear();
        _acceptedHolder = null;
        change();
        _log.Load();

        if (_notice is null && _agent is not null && (_installed.Length == 1 || FindOwner() == _agent))
        {
            _log.SetAgent(_agent.Id);
            OpenChat();
            return;
        }

        _messages.Clear();
        MessagesChanged?.Invoke(0);
        await StartAsync();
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

    private void ShowProgress(string text, string details, params ReadOnlySpan<WorkspaceAction> actions)
    {
        Show(new WorkspaceNotice(text, details, [.. actions], isWorking: true));
    }

    private void ShowNotice(string text, string details, params ReadOnlySpan<WorkspaceAction> actions)
    {
        Show(new WorkspaceNotice(text, details, [.. actions]));
    }

    private void Show(WorkspaceNotice notice)
    {
        _actions.Remove(_notice);
        _notice = notice;
        Changed?.Invoke();
    }

    private IAgent? FindOwner()
    {
        var id = _log.AgentId ?? (_log.Title.Length > 0 || _log.SessionId is not null ? _agents[0].Id : null);
        return _agents.FirstOrDefault(agent => agent.Id == id);
    }

    private void SetAgent(IAgent agent)
    {
        if (_agent == agent)
        {
            return;
        }

        _agent = agent;
        _features = default;
        _settings = AgentSettingsFile.Load(_project.GetAgentSettingsPath(agent.Id));
    }

    private void Choose(IAgent agent)
    {
        _log.SetAgent(agent.Id);
        _ = StartAsync();
    }

    private void AskForAgent(ImmutableArray<IAgent> offered, string details)
    {
        _agent = null;
        _isChoosing = true;

        var actions = offered.OrderBy(static agent => agent.Name, StringComparer.Ordinal).Select(agent => _actions.Add(agent.Name, false, () => Choose(agent), agent.Icon)).ToArray();
        ShowNotice("Which agent do you want to use?", details, actions);
    }

    private void ChooseAnother()
    {
        _log.StartNew();
        AskForAgent(_agents, "If it is not on this computer yet, Canopy can install it.");
    }

    private void ShowSignIn(IAgent agent, AgentStatus status)
    {
        WorkspaceAction[] others = _agents.Length > 1 && _messages.Count == 0 && _log.Title.Length == 0 ? [_actions.Add("Choose another agent", false, ChooseAnother)] : [];
        _isChoosing = true;

        if (status == AgentStatus.NotInstalled)
        {
            var (text, details) = _installed.Contains(agent)
                ? ($"{agent.Name} is installed but does not start", "Its installation seems to be broken. Installing it again may help.")
                : ($"{agent.Name} is not on this computer yet", "Canopy can install it with the installer of its maker.");
            ShowInstall(agent, text, details, others);
            return;
        }

        var methods = new WorkspaceAction[agent.SignInMethods.Length];

        for (var i = 0; i < methods.Length; i++)
        {
            var method = agent.SignInMethods[i];
            methods[i] = _actions.Add(method.Label, i == 0, () => _ = SignInAsync(agent, method.Id));
        }

        ShowNotice($"Sign in to {agent.Name}", "The browser opens on the computer with your project. Canopy never sees your password.", [.. methods, .. others]);
    }

    private void ShowInstall(IAgent agent, string text, string details, ReadOnlySpan<WorkspaceAction> others)
    {
        var install = _actions.Add($"Install {agent.Name}", true, () => _ = InstallAsync(agent));
        var check = _actions.Add("Check again", false, () => _ = StartAsync());
        ShowNotice(text, $"{details} It runs this command, which also works in a terminal:\n\n{agent.InstallCommand}", [install, check, .. others]);
    }

    private async Task InstallAsync(IAgent agent)
    {
        _isChoosing = false;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_disposeSource.Token);
        ShowProgress($"Installing {agent.Name}…", "This can take a few minutes.", _actions.Add("Cancel", false, cancel.Cancel));

        try
        {
            var result = await agent.InstallAsync(cancel.Token);

            if (result != AgentInstallResult.Installed)
            {
                _isChoosing = true;
                ShowInstall(agent, $"{agent.Name} could not be installed", result == AgentInstallResult.NeedsNode ? "It needs Node.js. Install that from nodejs.org first, then try again." : "Check your internet connection and try again.", []);
                return;
            }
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

    private async Task SignInAsync(IAgent agent, string methodId)
    {
        _isChoosing = false;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_disposeSource.Token);
        ShowProgress("Finish in the browser", "This continues by itself once you have signed in.", _actions.Add("Cancel", false, cancel.Cancel));

        try
        {
            await agent.SignInAsync(methodId, cancel.Token);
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
            _awaitsTaken = false;
            _pending.ForEach(static pending => pending.SetGiven(false));
            await session.DisposeAsync();
        }
    }

    private async Task LoadFeaturesAsync()
    {
        if (_agent is not { } agent)
        {
            return;
        }

        try
        {
            var features = await agent.GetFeaturesAsync(_project.Directory, _settings, _disposeSource.Token);

            if (_agent == agent)
            {
                _features = features;
                Changed?.Invoke();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void SetSetting(string optionId, string value)
    {
        _settings = Replace(_settings, optionId, value);
        AgentSettingsFile.Save(_project.GetAgentSettingsPath(_agent!.Id), _settings);

        _features = new AgentFeatures([.. Options.Select(option => option.Id == optionId ? new AgentOption(option.Id, option.Name, value, option.Choices) : option)], _features.Commands);
        Changed?.Invoke();
        _featuresTask = LoadFeaturesAsync();
    }

    private static ImmutableArray<AgentSetting> Replace(ImmutableArray<AgentSetting> settings, string optionId, string value)
    {
        return [.. settings.Where(setting => setting.Id != optionId), new AgentSetting(optionId, value)];
    }

    private ImmutableArray<AgentSetting> GetSettings()
    {
        return [.. Options.Where(option => _settings.Any(setting => setting.Id == option.Id)).Select(static option => new AgentSetting(option.Id, option.Value))];
    }

    private void AddPending(string text, ImmutableArray<string> files, int place)
    {
        var isKnownPlace = place > 0 && place <= _lastPendingId && !_pending.Exists(pending => pending.Message.Id == place);
        var added = new PendingMessage(new WaitingMessage(isKnownPlace ? place : ++_lastPendingId, text, files));
        var next = _pending.FindIndex(pending => pending.Message.Id > added.Message.Id);
        _pending.Insert(next < 0 ? _pending.Count : next, added);
    }

    private async Task OfferAsync()
    {
        if (_isOffering)
        {
            return;
        }

        _isOffering = true;

        while (_isWorking && _session is { } session && _pending.Find(static pending => !pending.IsGiven) is { IsCommand: false } next && HasSettings(GetSettings()))
        {
            next.SetGiven(true);

            if (!await GiveAsync(session, next))
            {
                next.SetGiven(false);
                break;
            }
        }

        _isOffering = false;
        EndAwaitedTurn();
    }

    private async Task<bool> GiveAsync(IAgentSession session, PendingMessage pending)
    {
        try
        {
            return await session.GiveAsync(pending.Key, pending.Message.Text, pending.Message.Files, _disposeSource.Token) && _session == session;
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
    }

    private async Task<bool> TakeBackAsync(PendingMessage pending)
    {
        try
        {
            return _session is { } session && await session.TakeBackAsync(pending.Key, _disposeSource.Token);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
    }

    private void TakePending(PendingMessage pending)
    {
        _awaitsTaken = false;
        _pending.Remove(pending);

        if (_isStopping)
        {
            _takenWhileStopping.Add(pending.Message);
        }

        AddUserMessage(pending.Message);

        if (!_isWorking)
        {
            _activity = Thinking;
        }

        SetWorking(true);
    }

    private void EndAwaitedTurn()
    {
        if (_awaitsTaken && !_pending.Exists(static pending => pending.IsGiven))
        {
            _awaitsTaken = false;
            EndTurn(string.Empty);
            _ = SendPendingAsync(Task.CompletedTask);
        }
    }

    private bool HasSettings(ImmutableArray<AgentSetting> settings)
    {
        return settings.Length == _sessionSettings.Length && !settings.Except(_sessionSettings).Any();
    }

    private async Task SendPendingAsync(Task closing)
    {
        await closing;

        if (_pending.Count == 0 || _isWorking || _isSwitching || _disposed || _notice is not null)
        {
            return;
        }

        var end = _pending[0].IsCommand ? 1 : _pending.FindIndex(static pending => pending.IsCommand);
        ImmutableArray<WaitingMessage> messages = [.. _pending.Take(end < 0 ? _pending.Count : end).Select(static pending => pending.Message)];
        _pending.RemoveRange(0, messages.Length);

        foreach (var message in messages)
        {
            AddUserMessage(message);
        }

        var joined = WaitingMessage.Join(messages)!;
        await SendAsync(joined.Text, joined.Files);
    }

    private void AddUserMessage(WaitingMessage message)
    {
        var description = message.Describe();
        AddMessage(ChatMessageKind.User, description);
        _log.Append(new ChatEntry(ChatEntryKind.User, description));
    }

    private async Task SendAsync(string text, ImmutableArray<string> files)
    {
        _lastPrompt = text;
        _lastFiles = files;
        _activity = Thinking;
        SetWorking(true);

        try
        {
            await _featuresTask;
            var settings = GetSettings();

            if (!_agent!.LocksChats && _log.SessionId is { } sessionId && await _agent.FindHolderAsync(sessionId, _disposeSource.Token) is { } holder && holder != _acceptedHolder)
            {
                await CloseSessionAsync();
                AskAboutHolder(_agent, sessionId, holder, false);
                return;
            }

            if (_session is not null && !_agent.LocksChats && _log.SessionId is { } ownId && _agent.GetChatVersion(ownId) != _chatVersion)
            {
                await CloseSessionAsync();
            }

            if (_session is not null && !HasSettings(settings))
            {
                await CloseSessionAsync();
            }

            if (_session is null)
            {
                _sessionSettings = settings;
                _session = await _agent.StartAsync(new AgentSessionOptions(_project.Directory, _instructions, _log.SessionId, settings), _disposeSource.Token);
                _ = ReadEventsAsync(_session);
            }

            await _session.SendAsync(text, files, _disposeSource.Token);
        }
        catch (OperationCanceledException)
        {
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
            case AgentEventKind.SessionInUse:
                _ = FindHolderAsync();
                break;
            case AgentEventKind.TextReceived:
                _reply.Append(agentEvent.Text);
                break;
            case AgentEventKind.MessageCompleted:
                CompleteReply();
                break;
            case AgentEventKind.MessageTaken:
                if (_pending.Find(pending => pending.Key == agentEvent.Id) is { } taken)
                {
                    TakePending(taken);
                }

                break;
            case AgentEventKind.ToolStarted:
                _activity = agentEvent.Title + "…";
                Changed?.Invoke();
                _ = OfferAsync();
                break;
            case AgentEventKind.PermissionRequested:
                _permissions.Enqueue(new WorkspacePermission(agentEvent.Id, agentEvent.Title, agentEvent.Text, agentEvent.CanAlwaysAllow));
                Changed?.Invoke();
                break;
            case AgentEventKind.TurnCompleted:
                _chatVersion = _log.SessionId is { } sessionId ? _agent!.GetChatVersion(sessionId) : string.Empty;
                CompleteTurn(agentEvent.IsError ? agentEvent.Text : string.Empty, agentEvent.WasInterrupted);
                break;
            case AgentEventKind.SettingChanged:
                _sessionSettings = Replace(_sessionSettings, agentEvent.Id, agentEvent.Text);
                SetSetting(agentEvent.Id, agentEvent.Text);
                break;
            case AgentEventKind.Notice:
                AddMessage(ChatMessageKind.Notice, agentEvent.Text);
                break;
            case AgentEventKind.SignInRequired:
                _ = CloseSessionAsync();
                ShowSignIn(_agent!, AgentStatus.SignedOut);
                break;
            case AgentEventKind.Stopped:
                var closing = CloseSessionAsync();
                EndTurn(agentEvent.Text.Length > 0 ? agentEvent.Text : _pending.Count == 0 ? $"{_agent!.Name} stopped. Send a message to start again." : $"{_agent!.Name} stopped and starts again.");
                _ = SendPendingAsync(closing);
                break;
        }
    }

    private void CompleteTurn(string error, bool wasInterrupted)
    {
        var cut = wasInterrupted && _isSendingNow ? WaitingMessage.Join([.. _takenWhileStopping]) : null;
        ForgetStop();

        if (!_awaitsTaken && _pending.Exists(static pending => pending.IsGiven))
        {
            _awaitsTaken = true;
            CompleteReply();
            _permissions.Clear();
            _activity = Thinking;

            if (error.Length > 0)
            {
                AddMessage(ChatMessageKind.Notice, error);
            }

            Changed?.Invoke();
            return;
        }

        foreach (var given in _pending.FindAll(static pending => pending.IsGiven))
        {
            TakePending(given);
        }

        if (cut is { } message)
        {
            CompleteReply();
            _permissions.Clear();
            _ = SendAsync(message.Text, message.Files);
            return;
        }

        EndTurn(error);
        _ = SendPendingAsync(Task.CompletedTask);
    }

    private void ForgetStop()
    {
        _isStopping = false;
        _isSendingNow = false;
        _takenWhileStopping.Clear();
    }

    private void EndTurn(string error)
    {
        ForgetStop();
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

    private async Task RestartAsync()
    {
        _log.SetSession(null);
        await CloseSessionAsync();
        AddMessage(ChatMessageKind.Notice, $"{_agent!.Name} no longer remembers the messages above and starts fresh.");
        await SendAsync(_lastPrompt, _lastFiles);
    }

    private async Task FindHolderAsync()
    {
        try
        {
            await CloseSessionAsync();
            var agent = _agent!;
            var sessionId = _log.SessionId!;
            AskAboutHolder(agent, sessionId, await agent.FindHolderAsync(sessionId, _disposeSource.Token), false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void AskAboutHolder(IAgent agent, string sessionId, string? holder, bool isStillOpen)
    {
        EndTurn(string.Empty);
        var again = _actions.Add(agent.LocksChats ? "Try again" : "Continue here anyway", holder is null, () => _ = SendAgainAsync(agent.LocksChats ? null : holder));
        var later = _actions.Add("Not now", false, LeaveHolder);
        _isChoosing = true;

        if (holder is null)
        {
            ShowNotice("Another program has this chat open", $"{agent.Name} lets only one program use a chat at a time. Close the chat or quit the program there, then try again.", again, later);
            return;
        }

        var close = _actions.Add($"Close {holder}", true, () => _ = CloseHolderAsync(agent, sessionId, holder));

        if (isStillOpen)
        {
            ShowNotice($"{holder} is still open", "It did not close. It may be asking you something in its own window, or still be running in the background. Quit it there, then go on here.", close, again, later);
            return;
        }

        var reason = agent.LocksChats
            ? $"{agent.Name} lets only one program use a chat at a time."
            : $"If both go on, {agent.Name} later remembers only the messages of one of them.";
        ShowNotice($"{holder} has this chat open", $"{reason} Canopy can close it and then send your message. Anything {holder} is doing now stops.", close, again, later);
    }

    private async Task CloseHolderAsync(IAgent agent, string sessionId, string holder)
    {
        _isChoosing = false;
        ShowProgress($"Closing {holder}…", string.Empty);

        try
        {
            if (await agent.CloseHolderAsync(sessionId, holder, _disposeSource.Token))
            {
                await SendAgainAsync(null);
                return;
            }

            AskAboutHolder(agent, sessionId, holder, true);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private Task SendAgainAsync(string? acceptedHolder)
    {
        CloseNotice();
        _acceptedHolder = acceptedHolder;
        return SendAsync(_lastPrompt, _lastFiles);
    }

    private void LeaveHolder()
    {
        CloseNotice();
        AddMessage(ChatMessageKind.Notice, "Your last message was not sent.");
        Changed?.Invoke();
    }

    private void CloseNotice()
    {
        _actions.Remove(_notice);
        _notice = null;
        _isChoosing = false;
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

    private void AddMessage(ChatMessageKind kind, string text)
    {
        CompleteReply();
        _messages.Add(new ChatMessage(kind, text));
        MessagesChanged?.Invoke(_messages.Count - 1);
    }

    private void SetWorking(bool isWorking)
    {
        _isWorking = isWorking;
        Changed?.Invoke();
    }
}
