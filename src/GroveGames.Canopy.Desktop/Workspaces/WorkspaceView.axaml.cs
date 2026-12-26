using Avalonia;
using Avalonia.Controls;
using GroveGames.Canopy.Desktop.Chats;
using GroveGames.Canopy.Desktop.Games;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Workspaces;

// Shows one tab: its game on the left and its chat on the right.
public sealed partial class WorkspaceView : UserControl
{
    private const double MinGameWidth = 240;
    private const double MinChatWidth = 320;

    private readonly IWorkspace _workspace;
    private readonly IGameView? _game;
    private readonly GameSizeButton _sizeButton;
    private WorkspaceNotice? _notice;
    private bool _isFitted;

    public IWorkspace Workspace => _workspace;

    // The window puts it into its title bar, so the game keeps the whole height.
    internal Control SizeButton => _sizeButton;

    public WorkspaceView(IWorkspace workspace, IWorkspaces workspaces)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(workspaces);

        _workspace = workspace;
        _sizeButton = new GameSizeButton(workspace, workspaces);
        InitializeComponent();
        ChatHost.Child = new ChatPane(workspace);

        if (workspace is LocalWorkspace { Link: { } link } && OperatingSystem.IsMacOS())
        {
            _game = AddGame(new GameView(link));
        }
        else if (workspace.OpenGame() is { } stream)
        {
            _game = AddGame(new StreamGameView(stream));
        }

        workspace.StateChanged += ShowState;
        ShowState();
    }

    public void Show()
    {
        IsVisible = true;
        _workspace.Start();
        _game?.SetPaused(false);
    }

    public void Hide()
    {
        IsVisible = false;
        _game?.SetPaused(true);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        PlaceChat(availableSize);
        return base.MeasureOverride(availableSize);
    }

    // The chat starts where the picture ends. A game that follows the window leaves the choice to the user.
    private void PlaceChat(Size available)
    {
        var picture = _workspace.State.Picture;
        var columns = Columns.ColumnDefinitions;

        if (picture.IsEmpty || !double.IsFinite(available.Width) || !double.IsFinite(available.Height))
        {
            if (_isFitted)
            {
                _isFitted = false;
                Splitter.IsEnabled = true;
                columns[0].Width = new GridLength(3, GridUnitType.Star);
                columns[2].Width = new GridLength(2, GridUnitType.Star);
            }

            return;
        }

        var width = Math.Round(available.Height * picture.Width / picture.Height);
        var most = Math.Max(MinGameWidth, available.Width - Splitter.Width - MinChatWidth);
        _isFitted = true;
        Splitter.IsEnabled = false;
        columns[0].Width = new GridLength(Math.Clamp(width, MinGameWidth, most));
        columns[2].Width = new GridLength(1, GridUnitType.Star);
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
        InvalidateMeasure();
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
