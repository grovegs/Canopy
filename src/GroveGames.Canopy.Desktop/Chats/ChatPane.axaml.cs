using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Desktop.Chats;

public sealed partial class ChatPane : UserControl, IAsyncDisposable
{
    private readonly IAgent _agent;
    private readonly Queue<AgentEvent> _permissions;
    private readonly StringBuilder _reply;
    private readonly CancellationTokenSource _disposeSource;
    private readonly Project _project;
    private readonly string _instructions;
    private readonly ChatLog _log;
    private string _lastPrompt;
    private IAgentSession? _session;
    private MarkdownView? _replyView;
    private bool _isWorking;
    private bool _disposed;

    public bool IsWorking => _isWorking;
    public string Title => _log.Title;
    public bool NeedsAnswer => _permissions.Count > 0;

    public event Action? Ready;
    public event Action? TurnEnded;
    public event Action? ActivityChanged;

    public ChatPane(IAgent agent, Project project, string instructions)
    {
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(instructions);

        _agent = agent;
        _project = project;
        _instructions = instructions;
        _log = new ChatLog(project.ChatPath);
        _log.Load();
        _lastPrompt = string.Empty;
        _permissions = new Queue<AgentEvent>();
        _reply = new StringBuilder();
        _disposeSource = new CancellationTokenSource();
        InitializeComponent();

        Input.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
        SendButton.Click += OnSendClick;
        HistoryButton.Click += OnHistoryClick;
        NewChatButton.Click += OnNewChatClick;
        AllowButton.Click += OnAllowClick;
        AlwaysAllowButton.Click += OnAlwaysAllowClick;
        DenyButton.Click += OnDenyClick;
    }

    public async Task StartAsync()
    {
        ShowStart(_agent.Name, "Checking your sign-in…");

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
            // The window is closing.
        }
    }

    // Sends a message for the user. Returns false when the agent is busy or not signed in.
    public async Task<bool> AskAsync(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        if (_isWorking || !ChatView.IsVisible)
        {
            return false;
        }

        ShowSaved(false);
        AddUserMessage(text);
        _log.Append(new ChatEntry(ChatEntryKind.User, text));
        await SendToAgentAsync(text);
        return true;
    }

    // An empty name goes back to the first message.
    public void Rename(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        _log.Append(new ChatEntry(ChatEntryKind.Title, name));
        ActivityChanged?.Invoke();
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

    private void ShowStart(string title, string text)
    {
        ChatView.IsVisible = false;
        StartView.IsVisible = true;
        StartTitle.Text = title;
        StartText.Text = text;
        StartActions.Children.Clear();
    }

    private void AddStartAction(string label, bool isPrimary, Func<Task> action)
    {
        var button = new Button { Content = label, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center };
        button.Click += async (_, _) => await action();

        if (isPrimary)
        {
            button.Classes.Add("accent");
        }

        StartActions.Children.Add(button);
    }

    private void ShowSignIn(AgentStatus status)
    {
        if (status == AgentStatus.NotInstalled)
        {
            ShowStart($"{_agent.Name} isn't ready on this computer", $"Install or repair it in a terminal, then check again:\n\n{_agent.InstallHint}");
            AddStartAction("Check again", true, StartAsync);
            return;
        }

        ShowStart($"Sign in to {_agent.Name}", "Your browser opens to sign in. Canopy never sees your password.");

        for (var i = 0; i < _agent.SignInMethods.Length; i++)
        {
            var method = _agent.SignInMethods[i];
            AddStartAction(method.Label, i == 0, () => SignInAsync(method.Id));
        }
    }

    private async Task SignInAsync(string methodId)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_disposeSource.Token);
        ShowStart("Finish in your browser", "This continues by itself once you have signed in.");
        AddStartAction("Cancel", false, () => cancel.CancelAsync());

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
        Messages.Children.Clear();
        _permissions.Clear();
        _replyView = null;
        ShowPermission();
        SetWorking(false);
        Header.Text = $"{_agent.Name}  ·  {_project.Name}";
        ShowConversation();
        NewChatButton.IsVisible = Messages.Children.Count > 0;
        HistoryButton.IsVisible = _log.HasSaved;
        ShowSaved(false);
        StartView.IsVisible = false;
        ChatView.IsVisible = true;
        Input.Focus();
        ActivityChanged?.Invoke();
    }

    private void ShowConversation()
    {
        foreach (var entry in _log.Load())
        {
            if (entry.Kind == ChatEntryKind.User)
            {
                AddUserMessage(entry.Text);
                continue;
            }

            var view = new MarkdownView();
            view.SetText(entry.Text);
            AddMessage(view);
        }

        ScrollToEnd(true);
    }

    private void ShowSaved(bool isShown)
    {
        HistoryView.IsVisible = isShown;
        HistoryButton.Content = isShown ? "Back" : "History";
        HistoryList.Children.Clear();

        if (!isShown)
        {
            return;
        }

        foreach (var chat in _log.ListSaved())
        {
            var date = new TextBlock { Text = chat.ChangedAt.ToString("MMM d yyyy, HH:mm", CultureInfo.InvariantCulture), FontSize = 11 };
            date.Classes.Add("secondary");
            var title = new TextBlock { Text = chat.Title, TextTrimming = TextTrimming.CharacterEllipsis };
            var button = new Button
            {
                Content = new StackPanel { Spacing = 2, Children = { title, date } },
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            };
            button.Click += async (_, _) => await SwitchAsync(() => _log.Open(chat));
            HistoryList.Children.Add(button);
        }
    }

    // Nothing can be sent until the agent has let go of the conversation it was in.
    private async Task SwitchAsync(Action change)
    {
        if (_isWorking || !ChatView.IsEnabled)
        {
            return;
        }

        ChatView.IsEnabled = false;
        await CloseSessionAsync();
        ChatView.IsEnabled = true;

        if (_disposed)
        {
            return;
        }

        _reply.Clear();
        change();
        OpenChat();
    }

    private async Task CloseSessionAsync()
    {
        if (_session is { } session)
        {
            _session = null;
            await session.DisposeAsync();
        }
    }

    private async Task SendAsync()
    {
        var text = Input.Text?.Trim();

        if (string.IsNullOrEmpty(text) || _isWorking)
        {
            return;
        }

        Input.Text = string.Empty;
        await AskAsync(text);
    }

    private async Task SendToAgentAsync(string text)
    {
        _lastPrompt = text;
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
            // The window is closing.
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            SetWorking(false);
            AddNotice(exception.Message);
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

            // Text that arrives while the window draws is shown together in the next round.
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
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
                Activity.Text = agentEvent.Title + "…";
                break;
            case AgentEventKind.PermissionRequested:
                _permissions.Enqueue(agentEvent);
                ShowPermission();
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
        ShowPermission();
        SetWorking(false);
        TurnEnded?.Invoke();

        if (error.Length > 0)
        {
            AddNotice(error);
        }
    }

    private void CompleteReply()
    {
        ShowReply();

        if (_reply.Length > 0)
        {
            _log.Append(new ChatEntry(ChatEntryKind.Agent, _reply.ToString()));
        }

        _reply.Clear();
        _replyView = null;
    }

    // The CLI no longer has the conversation, for example because it cleaned up old ones.
    private async Task RestartAsync()
    {
        _log.SetSession(null);
        await CloseSessionAsync();
        AddNotice($"{_agent.Name} no longer remembers the messages above and starts fresh.");
        await SendToAgentAsync(_lastPrompt);
    }

    private void ShowReply()
    {
        if (_reply.Length == 0)
        {
            return;
        }

        if (_replyView is null)
        {
            _replyView = new MarkdownView();
            AddMessage(_replyView);
        }

        var follow = IsAtEnd();
        _replyView.SetText(_reply.ToString());
        ScrollToEnd(follow);
    }

    private void AddUserMessage(string text)
    {
        var bubble = new Border { Child = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap } };
        bubble.Classes.Add("user");
        AddMessage(bubble);
        ScrollToEnd(true);
    }

    private void AddNotice(string text)
    {
        var notice = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        notice.Classes.Add("notice");
        AddMessage(notice);
    }

    private void AddMessage(Control message)
    {
        var follow = IsAtEnd();
        Messages.Children.Add(message);
        NewChatButton.IsVisible = true;
        ScrollToEnd(follow);
    }

    private bool IsAtEnd()
    {
        return Scroller.Offset.Y + Scroller.Viewport.Height >= Scroller.Extent.Height - 40;
    }

    private void ScrollToEnd(bool follow)
    {
        if (follow)
        {
            Dispatcher.UIThread.Post(Scroller.ScrollToEnd, DispatcherPriority.Loaded);
        }
    }

    private void SetWorking(bool isWorking)
    {
        _isWorking = isWorking;
        Activity.Text = "Thinking…";
        Activity.IsVisible = isWorking;
        NewChatButton.IsEnabled = !isWorking;
        HistoryButton.IsEnabled = !isWorking;
        SendButton.Content = isWorking ? "Stop" : "Send";
        ActivityChanged?.Invoke();
    }

    private void ShowPermission()
    {
        PermissionCard.IsVisible = _permissions.TryPeek(out var permission);
        PermissionTitle.Text = permission.Title;
        PermissionText.Text = permission.Text;
        AlwaysAllowButton.IsVisible = permission.CanAlwaysAllow;
        ActivityChanged?.Invoke();
    }

    private async Task AnswerAsync(AgentPermissionAnswer answer)
    {
        if (_session is null || !_permissions.TryDequeue(out var permission))
        {
            return;
        }

        ShowPermission();
        await _session.AnswerAsync(permission.Id, answer, _disposeSource.Token);
    }

    private async void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            await SendAsync();
        }
    }

    private async void OnSendClick(object? sender, RoutedEventArgs e)
    {
        if (_isWorking && _session is not null)
        {
            await _session.InterruptAsync(_disposeSource.Token);
            return;
        }

        await SendAsync();
    }

    private async void OnNewChatClick(object? sender, RoutedEventArgs e)
    {
        await SwitchAsync(_log.StartNew);
    }

    private void OnHistoryClick(object? sender, RoutedEventArgs e)
    {
        ShowSaved(!HistoryView.IsVisible);
    }

    private async void OnAllowClick(object? sender, RoutedEventArgs e)
    {
        await AnswerAsync(AgentPermissionAnswer.Allow);
    }

    private async void OnAlwaysAllowClick(object? sender, RoutedEventArgs e)
    {
        await AnswerAsync(AgentPermissionAnswer.AlwaysAllow);
    }

    private async void OnDenyClick(object? sender, RoutedEventArgs e)
    {
        await AnswerAsync(AgentPermissionAnswer.Deny);
    }
}
