using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.App.Workspaces;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

public sealed partial class ChatPane : UserControl
{
    private const int NothingNew = int.MaxValue;
    private const double MinInputHeight = 120;
    private const double MinWaitingHeight = 100;
    private const double MaxWaitingShare = 0.3;
    private const double MaxInputShare = 0.4;
    private const double EndDistance = 120;
    private const double LostHeight = 40;
    private const double OpenRowSpacing = 4;
    private const int MessagesAtOnce = 20;
    private const double ClosedInputInset = -4;
    private const double TouchLostHeight = 52;
    private const string NewIcon = "M13,9 V13 A1,1 0 0 1 12,14 H3 A1,1 0 0 1 2,13 V4 A1,1 0 0 1 3,3 H7 M6.5,9.5 L7,7.3 L12.3,2 L14,3.7 L8.7,9 Z";
    private const string HistoryIcon = "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z M8,4.5 V8 L10.5,9.5";

    private static readonly WorkspaceNotice s_lost = new("Not connected", "This goes on when the computer is back.", []);
    private static readonly TimeSpan s_appearing = TimeSpan.FromMilliseconds(200);
    private static readonly bool s_isPhone = OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();

    private readonly IWorkspace _workspace;
    private readonly SuggestionList _suggestions;
    private readonly ChatMenu _menu;
    private readonly AgentOptionsButton _options;
    private readonly ModeButton _mode;
    private readonly ProjectLabel _project;
    private readonly bool _isTouch;
    private readonly Overlay _history;
    private readonly Func<Action, bool>? _allowSending;
    private WorkspaceNotice? _notice;
    private WorkspacePermission? _permission;
    private WaitingMessage? _edited;
    private bool _isStackOpen;
    private string _draft;
    private Control[] _draftFiles;
    private int _firstNew;
    private bool _isSending;
    private bool _isUsable;
    private bool _isAsking;
    private bool _isAnswered;
    private bool _isStopping;
    private int _waitingWhenStopped;
    private RemoteComputer? _lost;
    private RemoteComputerStatus _lostStatus;
    private bool _isPastingText;
    private bool _isGameElsewhere;

    internal ChatMenu Menu => _menu;

    public event Action? GameRequested;
    public event Action? BackRequested;
    public event Action? SetupRequested;

    public ChatPane(IWorkspace workspace, bool isTouch = false, Func<Action, bool>? allowSending = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        _workspace = workspace;
        _isTouch = isTouch;
        _allowSending = allowSending;
        _firstNew = NothingNew;
        _draft = string.Empty;
        _draftFiles = [];
        _isUsable = true;
        InitializeComponent();
        Input.Margin = new Thickness(ClosedInputInset, 0, 0, 0);

        Input.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
        Input.PastingFromClipboard += OnPasting;
        Input.PropertyChanged += OnInputChanged;
        AddFileButton.Click += OnAddFileClick;
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDropHandler(this, OnDrop);
        _suggestions = new SuggestionList(workspace, Input);
        SuggestionsHost.Child = _suggestions;
        _options = new AgentOptionsButton(workspace);
        _mode = new ModeButton(workspace, hasIcon: !isTouch);
        UsageHost.Child = new UsageButton(workspace, timeProvider ?? TimeProvider.System);
        (isTouch ? OptionsHost : BelowOptionsHost).Child = _options;
        (isTouch ? ModeHost : BelowModeHost).Child = _mode;
        _project = new ProjectLabel(workspace.Info, isTouch);
        _project.SetupRequested += () => SetupRequested?.Invoke();
        (isTouch ? ProjectHost : BelowProjectHost).Child = _project;
        SendButton.Click += OnSendClick;
        RetryButton.Click += (_, _) => _lost?.TryAgain();
        StopButton.Click += (_, _) => Stop(_workspace.Interrupt);
        WaitingStack.Click += (_, _) => TurnStack();
        WaitingCountButton.Click += (_, _) => TurnStack();
        SendNowButton.Click += (_, _) => Stop(_workspace.SendNow);
        CancelEditButton.Click += (_, _) => _ = CancelEditAsync();
        _history = new Overlay(HistoryView, HistoryView, isTouch ? OverlayKind.Page : OverlayKind.Menu);
        CloseHistoryButton.Click += (_, _) => ShowSaved(false);

        if (isTouch)
        {
            _history.CloseBySwipe(() => ShowSaved(false));
        }

        _menu = new ChatMenu();
        _menu.Add(new ChatMenuItem(NewIcon, "New chat", workspace.StartNew, isEnabled: () => !workspace.State.IsWorking && (workspace.Messages.Count > 0 || (workspace.State.CanChooseAgent && workspace.State.AgentName.Length > 0))));
        _menu.Add(new ChatMenuItem(HistoryIcon, "History", () => ShowSaved(true), isEnabled: () => !workspace.State.IsWorking && workspace.State.HasSaved));
        (isTouch ? CornerMenuHost : MenuHost).Child = _menu;
        Scroller.ScrollChanged += OnScrollChanged;
        EndButton.Click += (_, _) => Scroller.GlideToEnd();
        AllowButton.Click += (_, _) => Answer(AgentPermissionAnswer.Allow);
        AlwaysAllowButton.Click += (_, _) => Answer(AgentPermissionAnswer.AlwaysAllow);
        DenyButton.Click += (_, _) => Answer(AgentPermissionAnswer.Deny);

        if (isTouch)
        {
            UseTouch();
        }
        else
        {
            _options.Classes.Add("quiet");
            _mode.Classes.Add("quiet");
            ((Flyout)_options.Flyout!).Placement = ((Flyout)_mode.Flyout!).Placement = PlacementMode.TopEdgeAlignedRight;
        }

        workspace.StateChanged += ShowState;
        workspace.MessagesChanged += OnMessagesChanged;
        ShowMessages(0);
        ShowState();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Input.MaxHeight = Math.Max(MinInputHeight, e.NewSize.Height * MaxInputShare);
        WaitingScroll.MaxHeight = Math.Max(MinWaitingHeight, e.NewSize.Height * MaxWaitingShare);
    }

    internal void SetUsable(bool isUsable, RemoteComputer? lost, RemoteComputerStatus lostStatus)
    {
        var isBack = _lost is not null && lost is null;
        _lost = lost;
        _lostStatus = lostStatus;
        _isUsable = isUsable;
        ShowSending();
        StopButton.IsEnabled = AddFileButton.IsEnabled = OptionsPanel.IsEnabled = _mode.IsEnabled = _options.IsEnabled = isUsable;
        _isAnswered &= !isBack;
        _isStopping &= !isBack;
        PermissionButtons.IsEnabled = isUsable && !_isAnswered;
        WaitingPanel.IsEnabled = StartActions.IsEnabled = HistoryList.IsEnabled = _menu.IsEnabled = isUsable;
        HistoryText.IsVisible &= lost is null;
        ShowState();

        if (isBack && _history.IsOpen)
        {
            ShowSaved(true);
        }
    }

    internal bool IsHistoryOpen => _history.IsOpen;

    internal bool CloseHistory()
    {
        if (!_history.IsOpen)
        {
            return false;
        }

        ShowSaved(false);
        return true;
    }

    internal void SetSettingUp(bool isSettingUp)
    {
        _project.SetSettingUp(isSettingUp);
    }

    internal void ShowGameButton(bool isShown)
    {
        _isGameElsewhere = isShown && _workspace.Info.EngineName.Length > 0;
        ShowGame();
    }

    private void ShowGame()
    {
        var state = _workspace.State;
        GameButton.IsVisible = _isGameElsewhere && !Input.IsFocused;
        ProjectHost.IsVisible = !Input.IsFocused && !Activity.IsVisible && !SendingText.IsVisible;
        GameText.Text = state.IsAsking ? $"{_workspace.Info.EngineName} asks" : "Game";
        AutomationProperties.SetName(GameButton, state.IsGameRunning ? "Show the game, it is running" : "Show the game");
        GameDot.IsVisible = state.IsAsking || state.IsGameRunning;
        GameDot.Classes.Set("attention", state.IsAsking);
        GameDot.Classes.Set("working", !state.IsAsking);
    }

    private void UseTouch()
    {
        BelowRow.IsVisible = false;
        LeaveButton.IsVisible = true;
        CloseHistoryButton.IsVisible = false;
        LeaveButton.Click += (_, _) => BackRequested?.Invoke();
        GameButton.Click += (_, _) => GameRequested?.Invoke();
        HeaderRow.Margin = new Thickness(12, 8);
        Header.Classes.Remove("secondary");
        Header.FontWeight = FontWeight.Medium;
        Corner.Classes.Add("capsule");
        var usage = (UsageButton)UsageHost.Child!;
        _menu.UseTouch();
        usage.UseTouch();

        HideWhileOpen(Corner, _menu.Flyout!, usage.Flyout!);
        HideWhileOpen(OptionsPanel, _options.Flyout!, _mode.Flyout!);

        MessageBox.CornerRadius = new CornerRadius(28);
        WaitingCountButton.Padding = SendNowButton.Padding = new Thickness(8, 10);

        _options.Padding = _mode.Padding = new Thickness(12, 0);
        AddFileButton.Focusable = _options.Focusable = _mode.Focusable = SendButton.Focusable = StopButton.Focusable = false;
        Input.GotFocus += (_, _) => ShowMessageBox();
        Input.LostFocus += (_, _) => Dispatcher.Post(ShowMessageBox);
        ((GrowingFlyout)_options.Flyout!).OpenUpwardsOverButton(PaneLayout.TouchEdge);
        ((GrowingFlyout)_mode.Flyout!).OpenUpwardsOverButton(PaneLayout.TouchEdge);
        _options.Flyout!.Closed += (_, _) => ShowMessageBox();
        _mode.Flyout!.Closed += (_, _) => ShowMessageBox();
    }

    private static void HideWhileOpen(Control buttons, params ReadOnlySpan<FlyoutBase> menus)
    {
        foreach (var menu in menus)
        {
            menu.Opened += (_, _) => buttons.Opacity = 0;
            menu.Closed += (_, _) => buttons.Opacity = 1;
        }
    }

    private void ShowMessageBox()
    {
        var hasText = !string.IsNullOrWhiteSpace(Input.Text);
        var hasMessage = hasText || Files.IsVisible;
        SendButton.Classes.Set("accent", hasMessage);
        SendButton.IsVisible = hasMessage || !_workspace.State.IsWorking;
        Grid.SetColumn(StopButton, SendButton.IsVisible ? 2 : 3);

        if (!_isTouch)
        {
            return;
        }

        ShowGame();

        var isOpen = hasText || Input.IsFocused || _options.Flyout!.IsOpen || _mode.Flyout!.IsOpen;
        Input.Margin = new Thickness(isOpen ? 0 : ClosedInputInset, 0, 0, 0);
        Grid.SetRow(Input, isOpen ? 0 : 1);
        Grid.SetColumn(Input, isOpen ? 0 : 1);
        Grid.SetColumnSpan(Input, isOpen ? 4 : 1);
        OptionsPanel.IsVisible = isOpen;
        InputGrid.RowSpacing = isOpen ? OpenRowSpacing : 0;
    }

    private void ShowState()
    {
        var state = _workspace.State;
        _project.Show(state.Repository, state.Branch, state.IsStarted);
        var wasShown = ChatView.IsVisible;
        ShowNotice(state.Agent is null || _lost is null ? state.Agent : s_lost);
        ShowPermission(state.Permission);
        ShowActivity(state);
        StopButton.IsVisible = state.IsWorking;
        ShowMessageBox();

        Header.Text = ChatView.IsVisible && _workspace.Messages.Count == 0 && state.Title == _workspace.Info.Name ? "New chat" : state.Title;

        if (!state.IsWorking)
        {
            CompleteReply();
        }

        ShowWaiting(state.Queue);

        if (!wasShown && ChatView.IsVisible && !_isTouch)
        {
            Input.Focus();
        }
    }

    private void Stop(Action stop)
    {
        _isStopping = true;
        _waitingWhenStopped = _workspace.State.Queue.Length;
        stop();
        ShowActivity(_workspace.State);
    }

    private void ShowSending()
    {
        SendButton.IsEnabled = _isUsable && !Files.Children.OfType<AttachedFile>().Any(static file => file.Path is null);
    }

    private void ShowActivity(WorkspaceState state)
    {
        var isOffline = _lost is not null && _lostStatus == RemoteComputerStatus.Offline;
        _isStopping &= state.IsWorking && state.Queue.Length >= _waitingWhenStopped;
        var isSending = _isAsking && _lost is null && !state.IsWorking;
        Activity.Text = isOffline ? "Not connected" : _lost is not null ? "Reconnecting…" : _isStopping ? "Stopping…" : state.Activity;
        SendingText.IsVisible = isSending;
        Activity.IsVisible = _lost is not null || (state.IsWorking && _isUsable);
        ConnectionWaiting.IsVisible = _lost is not null && !isOffline;
        RetryButton.IsVisible = isOffline;
        GameHost.IsVisible = _lost is null;
        ProjectHost.IsVisible = _isTouch && !Input.IsFocused && !Activity.IsVisible && !isSending;
        ActivityRow.MinHeight = _lost is null ? 0 : _isTouch ? TouchLostHeight : LostHeight;
    }

    private void ShowWaiting(ImmutableArray<WaitingMessage> queue)
    {
        var isSeveral = queue.Length > 1;
        _isStackOpen &= isSeveral;
        WaitingPanel.IsVisible = !queue.IsEmpty;
        WaitingStack.IsVisible = isSeveral && !_isStackOpen;
        WaitingScroll.IsVisible = !WaitingStack.IsVisible;
        WaitingText.IsVisible = !isSeveral;
        WaitingActions.IsVisible = isSeveral;
        WaitingCountButton.Content = _isStackOpen ? "Show less" : $"{queue.Length} waiting";
        WaitingDivider.IsVisible = SendNowButton.IsVisible = _workspace.State.IsWorking;
        WaitingStackText.Text = isSeveral ? WaitingBubble.Shorten(queue[^1]) : string.Empty;
        AutomationProperties.SetName(WaitingStack, $"Show {queue.Length} waiting messages");
        EditRow.IsVisible = _edited is not null;
        var bubbles = WaitingList.Children;

        for (var i = bubbles.Count - 1; i >= 0; i--)
        {
            if (!queue.Any(message => IsShown((WaitingBubble)bubbles[i], message)))
            {
                bubbles.RemoveAt(i);
            }
        }

        for (var i = 0; i < queue.Length; i++)
        {
            if (i < bubbles.Count && IsShown((WaitingBubble)bubbles[i], queue[i]))
            {
                continue;
            }

            var bubble = new WaitingBubble(queue[i], _isTouch, () => _workspace.State is { IsWorking: true, Queue.Length: 1 }, () => _edited is null);
            bubble.EditRequested += OnEditRequested;
            bubble.RemoveRequested += OnRemoveRequested;
            bubble.SendRequested += () => Stop(_workspace.SendNow);
            bubbles.Insert(i, bubble);
            Dispatcher.Post(WaitingScroll.ScrollToEnd, DispatcherPriority.Loaded);
        }

        if (bubbles.Count > queue.Length)
        {
            bubbles.RemoveRange(queue.Length, bubbles.Count - queue.Length);
        }
    }

    private void TurnStack()
    {
        _isStackOpen = !_isStackOpen;
        ShowWaiting(_workspace.State.Queue);
    }

    private static bool IsShown(WaitingBubble bubble, WaitingMessage message)
    {
        return bubble.Message.Id == message.Id && bubble.Message.Text == message.Text && bubble.Message.Files.SequenceEqual(message.Files);
    }

    private void ShowNotice(WorkspaceNotice? notice)
    {
        ChatView.IsVisible = notice is null;
        StartView.IsVisible = notice is not null;

        var gameHost = notice is null ? GameHost : StartGameHost;

        if (gameHost.Child is null)
        {
            (notice is null ? StartGameHost : GameHost).Child = null;
            gameHost.Child = GameButton;
        }

        if (notice is null || notice == _notice)
        {
            return;
        }

        _notice = notice;
        StartWaiting.IsVisible = notice.IsWorking;
        StartTitle.Text = notice.Text;
        StartText.Text = notice.Details;
        StartActions.Children.Clear();

        foreach (var action in notice.Actions)
        {
            var button = new Button { Content = CreateLabel(action), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = action.Icon.Length > 0 ? HorizontalAlignment.Left : HorizontalAlignment.Center };
            button.Classes.Set("accent", action.IsPrimary);
            button.Click += (_, _) => _workspace.Run(action.Id);
            StartActions.Children.Add(button);
        }
    }

    private static object CreateLabel(WorkspaceAction action)
    {
        if (action.Icon.Length == 0)
        {
            return action.Label;
        }

        var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(action.Icon), Width = 16, Height = 16, StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        icon.Classes.Add("icon");
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { icon, new TextBlock { Text = action.Label } } };
    }

    private void ShowPermission(WorkspacePermission? permission)
    {
        if (permission?.Id == _permission?.Id && permission?.Text == _permission?.Text)
        {
            return;
        }

        _isAnswered = false;
        PermissionButtons.IsEnabled = _isUsable;
        _permission = permission;
        Motion.Appear(PermissionCard, permission is not null, s_appearing);
        PermissionTitle.Text = permission?.Title;
        var text = permission?.Text.Trim('\r', '\n');
        PermissionText.Text = permission is not null && string.IsNullOrWhiteSpace(text) ? $"{_workspace.State.AgentName} did not say what exactly it wants to do." : text;

        PermissionScroll.ScrollToHome();
        AlwaysAllowButton.IsVisible = permission?.CanAlwaysAllow == true;
    }

    private void OnMessagesChanged(int first)
    {
        var isLonger = first == Messages.Children.Count - 1 && first == _workspace.Messages.Count - 1 && first > 0;

        if (!isLonger)
        {
            ShowMessages(Math.Min(first, _firstNew));
            return;
        }

        if (_firstNew == NothingNew)
        {
            Dispatcher.Post(() => ShowMessages(_firstNew), DispatcherPriority.Background);
        }

        _firstNew = Math.Min(_firstNew, first);
    }

    private void ShowMessages(int first)
    {
        _firstNew = NothingNew;
        var messages = _workspace.Messages;

        if (first > messages.Count)
        {
            return;
        }

        if (first == 0)
        {
            ShowSaved(false);
        }

        var follow = first == 0 || IsAtEnd();
        var shown = Messages.Children;

        if (shown.Count > messages.Count)
        {
            shown.RemoveRange(messages.Count, shown.Count - messages.Count);
        }

        for (var i = first; i < messages.Count; i++)
        {
            var message = messages[i];
            follow |= i >= shown.Count && message.Kind == ChatMessageKind.User;

            if (i < shown.Count && message.Kind == ChatMessageKind.Agent && shown[i] is MarkdownView view)
            {
                view.SetText(message.Text);
            }
            else if (i < shown.Count)
            {
                shown[i] = CreateMessage(message);
            }
            else
            {
                shown.Add(i < messages.Count - MessagesAtOnce ? new LateMessage(message, CreateMessage) : CreateMessage(message));
            }

            if (i > 0)
            {
                (shown[i - 1] as MarkdownView)?.Complete();
            }
        }

        if (!_workspace.State.IsWorking)
        {
            CompleteReply();
        }

        if (follow)
        {
            Dispatcher.Post(Scroller.ScrollToEnd, DispatcherPriority.Loaded);
        }
    }

    private Control CreateMessage(ChatMessage message)
    {
        switch (message.Kind)
        {
            case ChatMessageKind.User:
                var sent = new SentMessage(message.Text, _isTouch, () => _isUsable && _edited is null);
                sent.EditRequested += WriteAgain;
                return sent;
            case ChatMessageKind.Result:
                var result = new ChatText { Text = message.Text, TextWrapping = TextWrapping.Wrap };
                result.Classes.Add("secondary");
                return result;
            case ChatMessageKind.Notice:
                var notice = new ChatText { Text = message.Text, TextWrapping = TextWrapping.Wrap };
                notice.Classes.Add("notice");
                return notice;
            default:
                var view = new MarkdownView();
                view.SetText(message.Text);
                return view;
        }
    }

    private void WriteAgain(string text)
    {
        Input.Text = string.IsNullOrWhiteSpace(Input.Text) ? text : $"{Input.Text}\n{text}";
        Input.CaretIndex = Input.Text.Length;
        Input.Focus();
    }

    private void CompleteReply()
    {
        if (Messages.Children.Count > 0)
        {
            (Messages.Children[^1] as MarkdownView)?.Complete();
        }
    }

    private bool IsAtEnd()
    {
        return Scroller.Offset.Y + Scroller.Viewport.Height >= Scroller.Extent.Height - MessagesPanel.EndDistance;
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        TopFade.IsVisible = Scroller.Offset.Y > 0;
        Motion.Appear(EndButton, Scroller.Offset.Y + Scroller.Viewport.Height < Scroller.Extent.Height - EndDistance, s_appearing);

        if (e.ViewportDelta == default)
        {
            return;
        }

        var end = Scroller.Offset.Y - e.OffsetDelta.Y + Scroller.Viewport.Height - e.ViewportDelta.Y;

        if (end >= Scroller.Extent.Height - e.ExtentDelta.Y - MessagesPanel.EndDistance)
        {
            Dispatcher.Post(Scroller.ScrollToEnd, DispatcherPriority.Loaded);
        }
    }

    private async void ShowSaved(bool isShown)
    {
        _history.Show(isShown);

        if (!isShown)
        {
            return;
        }

        HistoryList.IsEnabled = _isUsable;
        HistoryList.Children.Clear();
        HistoryText.IsVisible = false;

        HistoryWaiting.IsVisible = true;
        var saved = await _workspace.GetSavedAsync();

        if (!_history.IsOpen)
        {
            return;
        }

        HistoryList.Children.Clear();
        HistoryWaiting.IsVisible = false;
        HistoryText.IsVisible = saved.IsEmpty && _lost is null;

        foreach (var chat in saved)
        {
            var date = new TextBlock { Text = chat.ChangedAt.ToString("MMM d yyyy, HH:mm", CultureInfo.InvariantCulture), FontSize = 11 };
            date.Classes.Add("secondary");
            var title = new TextBlock { Text = chat.Title, TextTrimming = TextTrimming.CharacterEllipsis };
            var waiting = new Spinner { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
            waiting.Classes.Add("late");
            Grid.SetColumn(waiting, 1);
            var button = new Button
            {
                Content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { new StackPanel { Spacing = 2, Children = { title, date } }, waiting } },
            };
            button.Classes.Add("row");
            button.Click += (_, _) =>
            {
                waiting.IsVisible = true;
                HistoryList.IsEnabled = false;
                _workspace.OpenSaved(chat.Id);
            };
            HistoryList.Children.Add(button);
        }
    }

    private async Task SendAsync()
    {
        var text = Input.Text?.Trim() ?? string.Empty;
        var files = Files.Children.OfType<AttachedFile>().ToArray();

        if ((text.Length == 0 && files.Length == 0) || Array.Exists(files, static file => file.Path is null) || _isSending)
        {
            return;
        }

        if (_allowSending is not null && !_allowSending(() => _ = SendAsync()))
        {
            return;
        }

        Input.Text = string.Empty;
        ShowSaved(false);

        if (s_isPhone)
        {
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
        }

        _isSending = _isAsking = true;
        var asking = _workspace.AskAsync(text, [.. files.Select(static file => file.Path!)], _edited?.Id ?? 0);
        ShowActivity(_workspace.State);
        var isSent = await asking;
        _isSending = _isAsking = false;
        ShowActivity(_workspace.State);

        if (isSent)
        {
            foreach (var file in files)
            {
                RemoveFile(file);
            }

            EndEdit();
        }

        if (!isSent)
        {
            Input.Text = string.IsNullOrEmpty(Input.Text) ? text : $"{text}\n{Input.Text}";
        }
    }

    private Task AddFileAsync(string path)
    {
        FileError.IsVisible = false;
        return AddFileAsync(path, ShowFile(path));
    }

    private async Task AddFileAsync(string path, AttachedFile file)
    {
        var added = await _workspace.AddFileAsync(path, file.Removed);

        if (file.Removed.IsCancellationRequested)
        {
            return;
        }

        if (added is null)
        {
            RemoveFile(file);
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            FileError.Text = _workspace is LocalWorkspace ? $"{name} could not be added." : $"{name} could not be sent. It has to be a file of up to 100 MB.";
            FileError.IsVisible = true;
            return;
        }

        file.SetPath(added);
        ShowSending();
    }

    private async Task AddPickedFileAsync(IStorageFile picked)
    {
        FileError.IsVisible = false;
        var file = ShowFile(picked.Name);
        var folder = Directory.CreateTempSubdirectory("canopy-");

        try
        {
            var path = Path.Combine(folder.FullName, Path.GetFileName(picked.Name));

            await using (var source = await picked.OpenReadAsync())
            await using (var target = File.Create(path))
            {
                await source.CopyToAsync(target, file.Removed);
            }

            await AddFileAsync(path, file);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            RemoveFile(file);
            FileError.Text = $"{picked.Name} could not be read.";
            FileError.IsVisible = true;
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private AttachedFile ShowFile(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        var file = new AttachedFile(name.Length > 0 ? name : path);
        file.RemoveRequested += RemoveFile;
        Files.Children.Add(file);
        Files.IsVisible = true;
        ShowSending();
        ShowMessageBox();
        return file;
    }

    private void RemoveFile(AttachedFile file)
    {
        file.Cancel();
        Files.Children.Remove(file);
        Files.IsVisible = Files.Children.Count > 0;
        ShowSending();
        ShowMessageBox();
    }

    private bool AddFiles(IEnumerable<IStorageItem>? items)
    {
        var isAny = false;

        foreach (var item in items ?? [])
        {
            if (s_isPhone && item is IStorageFile picked)
            {
                isAny = true;
                _ = AddPickedFileAsync(picked);
            }
            else if (item.TryGetLocalPath() is { } path)
            {
                isAny = true;
                _ = AddFileAsync(path);
            }
        }

        return isAny;
    }

    private void Answer(AgentPermissionAnswer answer)
    {
        if (_permission is { } permission)
        {
            _isAnswered = true;
            PermissionButtons.IsEnabled = false;
            _workspace.Answer(permission.Id, answer);
        }
    }

    private async void OnAddFileClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } window)
        {
            AddFiles(await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = true }));
            Input.Focus();
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = ChatView.IsVisible && e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;

        if (ChatView.IsVisible && AddFiles(e.DataTransfer.TryGetFiles()))
        {
            Input.Focus();
        }
    }

    private async void OnPasting(object? sender, RoutedEventArgs e)
    {
        if (_isPastingText || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        e.Handled = true;

        if (!AddFiles(await clipboard.TryGetFilesAsync()))
        {
            _isPastingText = true;
            Input.Paste();
            _isPastingText = false;
        }
    }

    private async void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && _suggestions.Handle(e.Key))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _edited is not null)
        {
            e.Handled = true;
            await CancelEditAsync();
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && !s_isPhone)
        {
            e.Handled = true;
            await SendAsync();
        }
    }

    private void OnInputChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextBox.TextProperty)
        {
            ShowMessageBox();
        }
    }

    private async void OnSendClick(object? sender, RoutedEventArgs e)
    {
        await SendAsync();
    }

    private async void OnRemoveRequested(WaitingMessage message)
    {
        WaitingList.IsEnabled = false;
        await _workspace.TakeBackAsync(message.Id);
        WaitingList.IsEnabled = true;
    }

    private async void OnEditRequested(WaitingMessage message)
    {
        if (_edited is not null || _isSending)
        {
            return;
        }

        _isSending = true;
        WaitingList.IsEnabled = false;
        var isTaken = await _workspace.TakeBackAsync(message.Id);
        WaitingList.IsEnabled = true;
        _isSending = false;

        if (!isTaken)
        {
            return;
        }

        _edited = message;
        _draft = Input.Text ?? string.Empty;
        _draftFiles = [.. Files.Children];
        Files.Children.Clear();
        Files.IsVisible = false;
        Input.Text = message.Text;

        foreach (var path in message.Files)
        {
            ShowFile(path).SetPath(path);
        }

        ShowSending();

        Input.CaretIndex = message.Text.Length;
        Input.Focus();
        ShowEdit();
    }

    private async Task CancelEditAsync()
    {
        if (_edited is not { } message || _isSending)
        {
            return;
        }

        _isSending = true;
        var isBack = await _workspace.AskAsync(message.Text, message.Files, message.Id);
        _isSending = false;

        if (isBack)
        {
            EndEdit();
        }
    }

    private void EndEdit()
    {
        if (_edited is null)
        {
            return;
        }

        _edited = null;
        Files.Children.Clear();
        Files.Children.AddRange(_draftFiles);
        ShowSending();
        Files.IsVisible = Files.Children.Count > 0;
        _draftFiles = [];
        Input.Text = _draft;
        Input.CaretIndex = _draft.Length;
        ShowEdit();
    }

    private void ShowEdit()
    {
        ShowWaiting(_workspace.State.Queue);
        ShowMessageBox();
    }
}
