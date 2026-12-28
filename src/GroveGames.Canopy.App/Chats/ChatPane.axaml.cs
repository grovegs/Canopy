using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

// Shows the conversation of a tab, wherever the agent runs.
public sealed partial class ChatPane : UserControl
{
    private const int NothingNew = int.MaxValue;
    private const double MinInputHeight = 120;
    private const double MaxInputShare = 0.4;
    private const string NewIcon = "M13,9 V13 A1,1 0 0 1 12,14 H3 A1,1 0 0 1 2,13 V4 A1,1 0 0 1 3,3 H7 M6.5,9.5 L7,7.3 L12.3,2 L14,3.7 L8.7,9 Z";
    private const string HistoryIcon = "M8,1.5 A6.5,6.5 0 1 1 7.99,1.5 Z M8,4.5 V8 L10.5,9.5";

    private static readonly bool s_isPhone = OperatingSystem.IsIOS() || OperatingSystem.IsAndroid();

    private readonly IWorkspace _workspace;
    private readonly SuggestionList _suggestions;
    private readonly ChatMenu _menu;
    private readonly AgentOptionsButton _options;
    private readonly bool _isTouch;
    private WorkspaceNotice? _notice;
    private WorkspacePermission? _permission;
    private int _firstNew;
    private bool _isSending;
    private bool _isPastingText;
    private bool _isGameElsewhere;

    internal ChatMenu Menu => _menu;

    public event Action? GameRequested;
    public event Action? BackRequested;

    public ChatPane(IWorkspace workspace, bool isTouch = false)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        _workspace = workspace;
        _isTouch = isTouch;
        _firstNew = NothingNew;
        InitializeComponent();

        Header.Text = workspace.Info.Name;
        ShowEngine(workspace.Info);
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
        OptionsHost.Child = _options;
        SendButton.Click += OnSendClick;
        StopButton.Click += (_, _) => _workspace.Interrupt();
        TakeBackButton.Click += OnTakeBackClick;
        SendNowButton.Click += (_, _) => _workspace.SendNow();
        BackButton.Click += (_, _) => ShowSaved(false);
        _menu = new ChatMenu();
        _menu.Add(new ChatMenuItem(NewIcon, "New chat", workspace.StartNew, isEnabled: () => !workspace.State.IsWorking && (workspace.Messages.Count > 0 || (workspace.State.CanChooseAgent && workspace.State.AgentName.Length > 0))));
        _menu.Add(new ChatMenuItem(HistoryIcon, "History", () => ShowSaved(true), isEnabled: () => !workspace.State.IsWorking && workspace.State.HasSaved));
        MenuHost.Child = _menu;
        Scroller.ScrollChanged += OnScrollChanged;
        AllowButton.Click += (_, _) => Answer(AgentPermissionAnswer.Allow);
        AlwaysAllowButton.Click += (_, _) => Answer(AgentPermissionAnswer.AlwaysAllow);
        DenyButton.Click += (_, _) => Answer(AgentPermissionAnswer.Deny);

        if (isTouch)
        {
            UseTouch();
        }

        workspace.StateChanged += ShowState;
        workspace.MessagesChanged += OnMessagesChanged;
        ShowMessages(0);
        ShowState();
    }

    // A long message can be read while it is written, and the conversation stays in sight.
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Input.MaxHeight = Math.Max(MinInputHeight, e.NewSize.Height * MaxInputShare);
    }

    // The game has its own page when it does not fit next to the chat.
    internal void ShowGameButton(bool isShown)
    {
        _isGameElsewhere = isShown && _workspace.Info.EngineName.Length > 0;
        ShowGame();
    }

    private void ShowGame()
    {
        var state = _workspace.State;
        GameButton.IsVisible = _isGameElsewhere && !Input.IsFocused;
        GameText.Text = state.IsAsking ? $"{_workspace.Info.EngineName} asks" : state.IsGameRunning ? "Game is running" : "Game";
        GameDot.IsVisible = state.IsAsking || state.IsGameRunning;
        GameDot.Classes.Set("attention", state.IsAsking);
        GameDot.Classes.Set("working", !state.IsAsking);
    }

    private void ShowEngine(WorkspaceInfo info)
    {
        if (info.EngineIcon.Length == 0)
        {
            return;
        }

        EngineIcon.IsVisible = true;
        EngineIcon.Data = Geometry.Parse(info.EngineIcon);
        ToolTip.SetTip(EngineIcon, info.EngineName);
        AutomationProperties.SetName(EngineIcon, info.EngineName);
    }

    private void UseTouch()
    {
        LeaveButton.IsVisible = true;
        LeaveButton.Click += (_, _) => BackRequested?.Invoke();
        GameButton.Click += (_, _) => GameRequested?.Invoke();
        HeaderRow.Margin = new Thickness(12, 8);
        Header.Classes.Remove("secondary");
        Header.FontWeight = FontWeight.Medium;
        MessageBox.CornerRadius = new CornerRadius(28);
        _menu.Classes.Remove("quiet");
        _menu.Classes.Add("round");

        // A button that took the focus would close the keyboard and move away from under the finger.
        AddFileButton.Focusable = _options.Focusable = SendButton.Focusable = StopButton.Focusable = false;
        Input.GotFocus += (_, _) => ShowMessageBox();
        Input.LostFocus += (_, _) => Dispatcher.UIThread.Post(ShowMessageBox);
        _options.Flyout!.Closed += (_, _) => ShowMessageBox();
    }

    // Only one button matters at a time: stop while the agent works, and send as soon as there is something to send.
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

        // One line until the user writes, so that more of the conversation is in sight.
        var isOpen = hasText || Input.IsFocused || _options.Flyout!.IsOpen;
        Grid.SetRow(Input, isOpen ? 0 : 1);
        Grid.SetColumn(Input, isOpen ? 0 : 1);
        Grid.SetColumnSpan(Input, isOpen ? 4 : 1);
        OptionsHost.IsVisible = isOpen;
    }

    private void ShowState()
    {
        var state = _workspace.State;
        var wasShown = ChatView.IsVisible;
        ShowNotice(state.Agent);
        ShowPermission(state.Permission);
        Activity.Text = state.Activity;
        Activity.IsVisible = state.IsWorking;
        StopButton.IsVisible = state.IsWorking;
        ShowMessageBox();

        if (_isTouch)
        {
            Header.Text = state.Title;
            HeaderDetails.Text = _workspace.Info.Name;
            HeaderDetails.IsVisible = state.Title != _workspace.Info.Name;
        }

        if (!state.IsWorking)
        {
            CompleteReply();
        }

        WaitingRow.IsVisible = state.Waiting is not null;
        SendNowButton.IsVisible = state.IsWorking;
        WaitingText.Text = string.Join(' ', state.Waiting?.Describe().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? []);

        // The keyboard comes when the user wants to write.
        if (!wasShown && ChatView.IsVisible && !_isTouch)
        {
            Input.Focus();
        }
    }

    private void ShowNotice(WorkspaceNotice? notice)
    {
        ChatView.IsVisible = notice is null;
        StartView.IsVisible = notice is not null;

        // The engine can ask something before there is an agent.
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
        // The rest of the state changes while the user reads. An agent that starts again also starts to count again.
        if (permission?.Id == _permission?.Id && permission?.Text == _permission?.Text)
        {
            return;
        }

        _permission = permission;
        PermissionCard.IsVisible = permission is not null;
        PermissionTitle.Text = permission?.Title;
        var text = permission?.Text.Trim('\r', '\n');
        PermissionText.Text = permission is not null && string.IsNullOrWhiteSpace(text) ? $"{_workspace.State.AgentName} did not say what exactly it wants to do." : text;

        // Else it stays where the user has scrolled the one before to, and shows only the end of this one.
        PermissionScroll.ScrollToHome();
        AlwaysAllowButton.IsVisible = permission?.CanAlwaysAllow == true;
    }

    // Text that arrives while the window draws is shown together in the next round.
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
            Dispatcher.UIThread.Post(() => ShowMessages(_firstNew), DispatcherPriority.Background);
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
                shown.Add(CreateMessage(message));
            }

            // A message after this one, or no work, means that it is finished.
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
            Dispatcher.UIThread.Post(Scroller.ScrollToEnd, DispatcherPriority.Loaded);
        }
    }

    private static Control CreateMessage(ChatMessage message)
    {
        switch (message.Kind)
        {
            case ChatMessageKind.User:
                var bubble = new Border { Child = new SelectableTextBlock { Text = message.Text, TextWrapping = TextWrapping.Wrap } };
                bubble.Classes.Add("user");
                return bubble;
            case ChatMessageKind.Result:
                var result = new SelectableTextBlock { Text = message.Text, TextWrapping = TextWrapping.Wrap };
                result.Classes.Add("secondary");
                return result;
            case ChatMessageKind.Notice:
                var notice = new SelectableTextBlock { Text = message.Text, TextWrapping = TextWrapping.Wrap };
                notice.Classes.Add("notice");
                return notice;
            default:
                var view = new MarkdownView();
                view.SetText(message.Text);
                return view;
        }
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
        return Scroller.Offset.Y + Scroller.Viewport.Height >= Scroller.Extent.Height - 40;
    }

    // The keyboard and a turned phone change the room, and the last message has to stay in sight.
    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.ViewportDelta == default)
        {
            return;
        }

        var end = Scroller.Offset.Y - e.OffsetDelta.Y + Scroller.Viewport.Height - e.ViewportDelta.Y;

        if (end >= Scroller.Extent.Height - e.ExtentDelta.Y - 40)
        {
            Dispatcher.UIThread.Post(Scroller.ScrollToEnd, DispatcherPriority.Loaded);
        }
    }

    private async void ShowSaved(bool isShown)
    {
        HistoryView.IsVisible = isShown;
        HistoryList.Children.Clear();

        if (!isShown)
        {
            return;
        }

        var saved = await _workspace.GetSavedAsync();

        if (!HistoryView.IsVisible)
        {
            return;
        }

        HistoryList.Children.Clear();

        foreach (var chat in saved)
        {
            var date = new TextBlock { Text = chat.ChangedAt.ToString("MMM d yyyy, HH:mm", CultureInfo.InvariantCulture), FontSize = 11 };
            date.Classes.Add("secondary");
            var title = new TextBlock { Text = chat.Title, TextTrimming = TextTrimming.CharacterEllipsis };
            var button = new Button
            {
                Content = new StackPanel { Spacing = 2, Children = { title, date } },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            button.Click += (_, _) => _workspace.OpenSaved(chat.Id);
            HistoryList.Children.Add(button);
        }
    }

    private async Task SendAsync()
    {
        var text = Input.Text?.Trim() ?? string.Empty;
        var files = Files.Children.OfType<AttachedFile>().ToArray();

        // A file that is still on its way would be missing.
        if ((text.Length == 0 && files.Length == 0) || Array.Exists(files, static file => file.Path is null) || _isSending)
        {
            return;
        }

        Input.Text = string.Empty;
        ShowSaved(false);

        if (s_isPhone)
        {
            // The keyboard would cover the reply.
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
        }

        _isSending = true;
        var isSent = await _workspace.AskAsync(text, [.. files.Select(static file => file.Path!)]);
        _isSending = false;

        if (isSent)
        {
            foreach (var file in files)
            {
                RemoveFile(file);
            }
        }

        // The connection is gone, for example.
        if (!isSent && string.IsNullOrEmpty(Input.Text))
        {
            Input.Text = text;
        }
    }

    private async Task AddFileAsync(string path)
    {
        FileError.IsVisible = false;
        var file = ShowFile(path);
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
    }

    // Phones lend a file to the app without a path that stays readable.
    private async Task AddPickedFileAsync(IStorageFile picked)
    {
        var folder = Directory.CreateTempSubdirectory("canopy-");

        try
        {
            var path = Path.Combine(folder.FullName, Path.GetFileName(picked.Name));

            await using (var source = await picked.OpenReadAsync())
            await using (var target = File.Create(path))
            {
                await source.CopyToAsync(target);
            }

            await AddFileAsync(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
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
        ShowMessageBox();
        return file;
    }

    private void RemoveFile(AttachedFile file)
    {
        file.Cancel();
        Files.Children.Remove(file);
        Files.IsVisible = Files.Children.Count > 0;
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

    // What the clipboard holds is known only later, so text is pasted in a second round.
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

    private async void OnTakeBackClick(object? sender, RoutedEventArgs e)
    {
        if (_workspace.State.Waiting is not { } waiting || !await _workspace.TakeBackAsync())
        {
            return;
        }

        Input.Text = string.IsNullOrEmpty(Input.Text) ? waiting.Text : $"{waiting.Text}\n\n{Input.Text}";

        foreach (var path in waiting.Files)
        {
            ShowFile(path).SetPath(path);
        }

        Input.CaretIndex = Input.Text.Length;
        Input.Focus();
    }
}
