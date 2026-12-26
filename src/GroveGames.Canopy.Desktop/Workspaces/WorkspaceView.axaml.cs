using Avalonia.Controls;
using Avalonia.Input;
using GroveGames.Canopy.Desktop.Chats;
using GroveGames.Canopy.Desktop.Games;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Workspaces;

// Shows one tab: its game on the left and its chat on the right.
public sealed partial class WorkspaceView : UserControl
{
    private const string RenameIcon = "M2.5,13.5 L3.3,10.3 L11,2.5 L13.5,5 L5.7,12.7 Z M9.5,4 L12,6.5";
    private const string SizeIcon = "M2,6 V2 H6 M10,2 H14 V6 M14,10 V14 H10 M6,14 H2 V10";
    private const string CloseIcon = "M4,4 L12,12 M12,4 L4,12";

    private readonly IWorkspace _workspace;
    private readonly IWorkspaces _workspaces;
    private readonly ChatMenu _menu;
    private readonly GameSizeMenu _sizes;
    private readonly PaneLayout _layout;
    private readonly IGameView? _game;
    private WorkspaceNotice? _notice;

    public IWorkspace Workspace => _workspace;

    public event Action? RenameRequested;
    public event Action? CloseRequested;

    internal WorkspaceView(IWorkspace workspace, IWorkspaces workspaces, PaneLayout layout)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(workspaces);
        ArgumentNullException.ThrowIfNull(layout);

        _workspace = workspace;
        _layout = layout;
        InitializeComponent();
        var chat = new ChatPane(workspace);
        _workspaces = workspaces;
        _menu = chat.Menu;
        _sizes = new GameSizeMenu();
        AddToMenu();
        ChatHost.Child = chat;

        if (workspace is LocalWorkspace { Link: { } link } local && OperatingSystem.IsMacOS() && local.OpenLinkPlayer() is { } player)
        {
            _game = AddGame(new GameView(link, player));
        }
        else if (workspace.OpenGame() is { } stream)
        {
            _game = AddGame(new StreamGameView(stream));
        }

        Splitter.DragCompleted += OnBorderDragged;
        workspace.StateChanged += ShowState;
        ShowState();
    }

    public void Show()
    {
        PlaceBorder();
        IsVisible = true;
        _workspace.Start();
        _game?.SetPaused(false);
    }

    public void Hide()
    {
        IsVisible = false;
        _game?.SetPaused(true);
    }

    private void AddToMenu()
    {
        _menu.Add(new ChatMenuItem(RenameIcon, "Rename", () => RenameRequested?.Invoke()));

        if (_workspace.Info.EngineName.Length > 0)
        {
            _sizes.SizeChosen += ChooseSize;
            _sizes.AddChosen += AddSize;
            _sizes.RemoveChosen += RemoveSize;
            _menu.Add(new ChatMenuItem(SizeIcon, "Game size", ShowSizes, startsGroup: true, isPage: true, details: () => GameSizeMenu.Describe(_workspace.State.Size)));
        }

        _menu.Add(new ChatMenuItem(CloseIcon, "Close tab", () => CloseRequested?.Invoke(), startsGroup: true));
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

    private void PlaceBorder()
    {
        Layout.ColumnDefinitions[0].Width = new GridLength(_layout.GameShare, GridUnitType.Star);
        Layout.ColumnDefinitions[2].Width = new GridLength(1 - _layout.GameShare, GridUnitType.Star);
    }

    private void OnBorderDragged(object? sender, VectorEventArgs e)
    {
        var game = Layout.ColumnDefinitions[0].ActualWidth;
        _layout.SetGameShare(game / (game + Layout.ColumnDefinitions[2].ActualWidth));
    }

    private T AddGame<T>(T game) where T : Control, IGameView
    {
        game.RunningChanged += ShowPanel;
        GameHost.Children.Add(game);
        return game;
    }

    private void ShowState()
    {
        ShowPanel();
        var notice = _workspace.State.Engine;

        if (notice == _notice)
        {
            return;
        }

        _notice = notice;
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
    }

    // A question covers the running game, which stands still until it is answered.
    private void ShowPanel()
    {
        StatusPanel.IsVisible = _workspace.State.IsAsking || _game is not { IsRunning: true };
    }
}
