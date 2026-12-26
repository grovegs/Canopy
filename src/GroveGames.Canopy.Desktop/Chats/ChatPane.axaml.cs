using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Chats;

// Shows the conversation of a tab, wherever the agent runs.
public sealed partial class ChatPane : UserControl
{
    private const int NothingNew = int.MaxValue;

    private readonly IWorkspace _workspace;
    private WorkspaceNotice? _notice;
    private WorkspacePermission? _permission;
    private int _firstNew;
    private bool _isSending;

    public ChatPane(IWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        _workspace = workspace;
        _firstNew = NothingNew;
        InitializeComponent();

        Header.Text = $"{workspace.Info.AgentName}  ·  {workspace.Info.Name}";
        Input.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
        SendButton.Click += OnSendClick;
        HistoryButton.Click += OnHistoryClick;
        NewChatButton.Click += OnNewChatClick;
        AllowButton.Click += (_, _) => Answer(AgentPermissionAnswer.Allow);
        AlwaysAllowButton.Click += (_, _) => Answer(AgentPermissionAnswer.AlwaysAllow);
        DenyButton.Click += (_, _) => Answer(AgentPermissionAnswer.Deny);
        workspace.StateChanged += ShowState;
        workspace.MessagesChanged += OnMessagesChanged;
        ShowMessages(0);
        ShowState();
    }

    private void ShowState()
    {
        var state = _workspace.State;
        var wasShown = ChatView.IsVisible;
        ShowNotice(state.Agent);
        ShowPermission(state.Permission);
        Activity.Text = state.Activity;
        Activity.IsVisible = state.IsWorking;
        NewChatButton.IsVisible = _workspace.Messages.Count > 0;
        NewChatButton.IsEnabled = !state.IsWorking;
        HistoryButton.IsVisible = state.HasSaved;
        HistoryButton.IsEnabled = !state.IsWorking;
        SendButton.Content = state.IsWorking ? "Stop" : "Send";

        if (!wasShown && ChatView.IsVisible)
        {
            Input.Focus();
        }
    }

    private void ShowNotice(WorkspaceNotice? notice)
    {
        ChatView.IsVisible = notice is null;
        StartView.IsVisible = notice is not null;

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
            var button = new Button { Content = action.Label, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            button.Classes.Set("accent", action.IsPrimary);
            button.Click += (_, _) => _workspace.Run(action.Id);
            StartActions.Children.Add(button);
        }
    }

    private void ShowPermission(WorkspacePermission? permission)
    {
        _permission = permission;
        PermissionCard.IsVisible = permission is not null;
        PermissionTitle.Text = permission?.Title;
        PermissionText.Text = permission?.Text;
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
        }

        NewChatButton.IsVisible = messages.Count > 0;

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

    private bool IsAtEnd()
    {
        return Scroller.Offset.Y + Scroller.Viewport.Height >= Scroller.Extent.Height - 40;
    }

    private async void ShowSaved(bool isShown)
    {
        HistoryView.IsVisible = isShown;
        HistoryButton.Content = isShown ? "Back" : "History";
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
        var text = Input.Text?.Trim();

        if (string.IsNullOrEmpty(text) || _isSending || _workspace.State.IsWorking)
        {
            return;
        }

        Input.Text = string.Empty;
        ShowSaved(false);
        _isSending = true;
        var isSent = await _workspace.AskAsync(text);
        _isSending = false;

        // Another device was faster, or the connection is gone.
        if (!isSent && string.IsNullOrEmpty(Input.Text))
        {
            Input.Text = text;
        }
    }

    private void Answer(AgentPermissionAnswer answer)
    {
        if (_permission is { } permission)
        {
            _workspace.Answer(permission.Id, answer);
        }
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
        if (_workspace.State.IsWorking)
        {
            _workspace.Interrupt();
            return;
        }

        await SendAsync();
    }

    private void OnNewChatClick(object? sender, RoutedEventArgs e)
    {
        _workspace.StartNew();
    }

    private void OnHistoryClick(object? sender, RoutedEventArgs e)
    {
        ShowSaved(!HistoryView.IsVisible);
    }
}
