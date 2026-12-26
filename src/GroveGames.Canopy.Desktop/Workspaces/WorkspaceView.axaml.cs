using Avalonia.Controls;
using Avalonia.Input;
using GroveGames.Canopy.Desktop.Chats;
using GroveGames.Canopy.Desktop.Games;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Workspaces;

// Shows one tab: its game on the left and its chat on the right.
public sealed partial class WorkspaceView : UserControl
{
    private readonly IWorkspace _workspace;
    private readonly PaneLayout _layout;
    private readonly IGameView? _game;
    private readonly GameSizeButton _sizeButton;
    private WorkspaceNotice? _notice;

    public IWorkspace Workspace => _workspace;

    // The window puts it into its title bar, so the game keeps the whole height.
    internal Control SizeButton => _sizeButton;

    internal WorkspaceView(IWorkspace workspace, IWorkspaces workspaces, PaneLayout layout)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(workspaces);
        ArgumentNullException.ThrowIfNull(layout);

        _workspace = workspace;
        _layout = layout;
        _sizeButton = new GameSizeButton(workspace, workspaces);
        InitializeComponent();
        ChatHost.Child = new ChatPane(workspace);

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
