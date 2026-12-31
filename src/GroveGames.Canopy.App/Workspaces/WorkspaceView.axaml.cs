using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using GroveGames.Canopy.App.Chats;
using GroveGames.Canopy.App.Games;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Workspaces;

public sealed partial class WorkspaceView : UserControl
{
    private const double MinGameWidth = 240;
    private const double MinChatWidth = 320;
    private const string RenameIcon = "M2.5,13.5 L3.3,10.3 L11,2.5 L13.5,5 L5.7,12.7 Z M9.5,4 L12,6.5";
    private const string CloseIcon = "M4,4 L12,12 M12,4 L4,12";

    private static readonly WorkspaceNotice s_lost = new("The game comes back with the connection.", string.Empty, []);
    private static readonly WorkspaceNotice s_offline = new("Not connected", string.Empty, []);
    private static readonly WorkspaceNotice s_reconnecting = new("Reconnecting…", string.Empty, [], isWorking: true);

    private readonly IWorkspace _workspace;
    private readonly IWorkspaces _workspaces;
    private readonly ChatPane _chat;
    private readonly ChatMenu _menu;
    private readonly GameSizeMenu _sizes;
    private readonly PaneLayout _layout;
    private readonly PageSlide _slide;
    private PaneMode _mode;
    private readonly IGameView? _game;
    private WorkspaceNotice? _notice;
    private RemoteComputer? _lost;
    private RemoteComputerStatus _lostStatus;
    private bool _isClosing;

    public IWorkspace Workspace => _workspace;

    public event Action? RenameRequested;
    public event Action? CloseRequested;
    public event Action? DeleteRequested;
    public event Action? SetupRequested;

    internal WorkspaceView(IWorkspace workspace, IWorkspaces workspaces, PaneLayout layout, Func<IWorkspace, IGameView?>? openLocalGame)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(workspaces);
        ArgumentNullException.ThrowIfNull(layout);

        _workspace = workspace;
        _layout = layout;
        _slide = new PageSlide();
        InitializeComponent();
        var chat = new ChatPane(workspace, layout.IsTouch, allowed => layout.AllowSending(workspace, allowed));
        chat.GameRequested += layout.RequestGame;
        chat.BackRequested += layout.RequestBack;
        chat.SetupRequested += () => SetupRequested?.Invoke();
        _chat = chat;
        _workspaces = workspaces;
        _menu = chat.Menu;
        _sizes = new GameSizeMenu();
        _sizes.SizeChosen += ChooseSize;
        _sizes.AddChosen += AddSize;
        _sizes.RemoveChosen += RemoveSize;

        AddToMenu();
        ChatHost.Child = chat;

        if (openLocalGame?.Invoke(workspace) is { } local)
        {
            _game = AddGame(local);
        }
        else if (workspace.OpenGame() is { } stream)
        {
            _game = AddGame(new StreamGameView(stream));
        }

        Splitter.DragCompleted += OnBorderDragged;
        layout.ModeChanged += TurnMode;
        workspace.StateChanged += ShowState;
        ShowState();
    }

    public void Show()
    {
        IsVisible = true;
        _workspace.Start();
        ShowMode();
    }

    public void Hide()
    {
        _slide.Cancel();
        IsVisible = false;
        _game?.SetPaused(true);
    }

    public bool CloseHistory()
    {
        return _chat.CloseHistory();
    }

    public void SetSettingUp(bool isSettingUp)
    {
        _chat.SetSettingUp(isSettingUp);
    }

    public void SetClosing(bool isClosing)
    {
        _isClosing = isClosing;
        _chat.SetUsable(_lost is null && !_isClosing, _lost, _lostStatus);
    }

    internal void SetLost(RemoteComputer? lost)
    {
        var status = lost?.Status ?? default;

        if (_lost == lost && _lostStatus == status)
        {
            return;
        }

        _lost = lost;
        _lostStatus = status;
        _chat.SetUsable(_lost is null && !_isClosing, _lost, _lostStatus);
        ShowState();
    }

    private void AddToMenu()
    {
        _menu.Add(new ChatMenuItem(RenameIcon, "Rename", () => RenameRequested?.Invoke()));

        if (_workspace.Info.EngineName.Length > 0)
        {
            _menu.Add(new ChatMenuItem(Icons.Size, "Game size", ShowSizes, startsGroup: true, isPage: true, details: () => GameSizeMenu.Describe(_workspace.State.Size)));
        }

        _menu.Add(new ChatMenuItem(CloseIcon, "Close tab", () => CloseRequested?.Invoke(), startsGroup: true));

        if (_workspace.Info.TabId.Length > 0)
        {
            _menu.Add(new ChatMenuItem(Icons.Bin, "Delete", () => DeleteRequested?.Invoke()));
        }
    }

    private void ShowSizes()
    {
        _sizes.Show(_workspaces.Sizes, _workspace.State.Size);
        _menu.ShowPage("Game size", _sizes);
    }

    private void ChooseSize(GameSize size)
    {
        _menu.Close();
        _workspace.Resize(size);
    }

    private void AddSize(GameSize size)
    {
        _workspaces.AddSize(size);
        ChooseSize(size);
    }

    private void RemoveSize(GameSize size)
    {
        _menu.Close();
        _workspaces.RemoveSize(size);
    }

    private void TurnMode()
    {
        if (!IsVisible)
        {
            return;
        }

        _slide.Cancel();
        var (last, mode) = (_mode, _layout.Mode);

        if (last != mode && last != PaneMode.Both && mode != PaneMode.Both)
        {
            var isForward = mode == PaneMode.Game;
            Control[] leaving = [isForward ? ChatHost : GameArea];
            Control[] arriving = [isForward ? GameArea : ChatHost];
            arriving[0].IsVisible = true;
            _slide.Start(this, leaving, arriving, isForward, ShowMode);
        }

        ShowMode();
    }

    private void ShowMode()
    {
        if (!IsVisible)
        {
            return;
        }

        _mode = _layout.Mode;
        var (hasGame, hasChat) = (_layout.Mode != PaneMode.Chat, _layout.Mode != PaneMode.Game);
        var hasBoth = hasGame && hasChat;
        Grid.SetColumnSpan(GameArea, hasBoth ? 1 : 3);
        Grid.SetColumn(ChatHost, hasBoth ? 2 : 0);
        Grid.SetColumnSpan(ChatHost, hasBoth ? 1 : 3);
        GameArea.Margin = new Thickness(0, _layout.IsTouch && !hasBoth ? PaneLayout.BarHeight : 0, 0, 0);
        GameArea.IsVisible = hasGame || _slide.IsLeaving(GameArea);
        Splitter.IsVisible = hasBoth;
        ChatHost.IsVisible = hasChat || _slide.IsLeaving(ChatHost);
        _chat.ShowGameButton(!hasGame);
        SetColumn(0, hasBoth ? _layout.GameShare : hasGame ? 1 : 0, hasBoth ? MinGameWidth : 0);
        SetColumn(2, hasBoth ? 1 - _layout.GameShare : hasChat ? 1 : 0, hasBoth ? MinChatWidth : 0);
        _game?.SetPaused(!GameArea.IsVisible);
        ShowState();
    }

    private void SetColumn(int index, double share, double minWidth)
    {
        Layout.ColumnDefinitions[index].Width = new GridLength(share, GridUnitType.Star);
        Layout.ColumnDefinitions[index].MinWidth = minWidth;
    }

    private void OnBorderDragged(object? sender, VectorEventArgs e)
    {
        var game = Layout.ColumnDefinitions[0].ActualWidth;
        _layout.SetGameShare(game / (game + Layout.ColumnDefinitions[2].ActualWidth));
    }

    private IGameView AddGame(IGameView game)
    {
        game.RunningChanged += ShowPanel;
        GameHost.Children.Add((Control)game);
        return game;
    }

    private void ShowState()
    {
        ShowPanel();
        var notice = _lost is null ? _workspace.State.Engine : _layout.Mode != PaneMode.Game ? s_lost : _lostStatus == RemoteComputerStatus.Offline ? s_offline : s_reconnecting;

        if (notice == _notice)
        {
            return;
        }

        _notice = notice;
        StatusWaiting.IsVisible = notice.IsWorking;
        StatusText.Text = notice.Text;
        StatusDetails.Text = notice.Details;
        StatusDetails.IsVisible = notice.Details.Length > 0;
        StatusActions.Children.Clear();

        foreach (var action in notice.Actions)
        {
            var button = new Button { Content = action.Label };
            button.Classes.Set("accent", action.IsPrimary);
            button.Click += (_, _) => _workspace.Run(action.Id);
            StatusActions.Children.Add(button);
        }

        if (notice == s_offline)
        {
            var retry = new Button { Name = "RetryButton", Content = "Try again" };
            retry.Click += (_, _) => _lost?.TryAgain();
            StatusActions.Children.Add(retry);
        }
    }

    private void ShowPanel()
    {
        StatusPanel.IsVisible = _lost is not null || _workspace.State.IsAsking || !(_game is { IsRunning: true } || (_game is StreamGameView { ShownFrames: > 0 } && _workspace.State.IsGameRunning));
    }
}
