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
    private const double MinChatHeight = 200;
    private const double DividerSize = 4;

    private readonly IWorkspace _workspace;
    private readonly IGameView? _game;
    private readonly GameSizeButton _sizeButton;
    private WorkspaceNotice? _notice;
    private ChatPlacement _placement;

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

    // The chat starts where the picture ends: beside a game that fills the height, below a wider one.
    // A game that follows the window leaves the border to the user.
    private void PlaceChat(Size available)
    {
        var picture = _workspace.State.Picture;

        if (picture.IsEmpty || !double.IsFinite(available.Width) || !double.IsFinite(available.Height))
        {
            SetPlacement(ChatPlacement.Free);
            return;
        }

        var width = Math.Round(available.Height * picture.Width / picture.Height);

        if (width <= available.Width - DividerSize - MinChatWidth)
        {
            SetPlacement(ChatPlacement.Beside);
            Layout.ColumnDefinitions[0].Width = new GridLength(Math.Max(width, MinGameWidth));
            return;
        }

        var height = Math.Round(available.Width * picture.Height / picture.Width);
        SetPlacement(ChatPlacement.Below);
        Layout.RowDefinitions[0].Height = new GridLength(Math.Clamp(height, 0, Math.Max(0, available.Height - DividerSize - MinChatHeight)));
    }

    private void SetPlacement(ChatPlacement placement)
    {
        if (_placement == placement)
        {
            return;
        }

        _placement = placement;
        var isBelow = placement == ChatPlacement.Below;
        var first = placement == ChatPlacement.Free ? new GridLength(3, GridUnitType.Star) : GridLength.Auto;
        var last = new GridLength(placement == ChatPlacement.Free ? 2 : 1, GridUnitType.Star);
        Layout.ColumnDefinitions = isBelow ? [] : [new ColumnDefinition(first), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(last)];
        Layout.RowDefinitions = isBelow ? [new RowDefinition(first), new RowDefinition(GridLength.Auto), new RowDefinition(last)] : [];
        Splitter.IsEnabled = placement == ChatPlacement.Free;
        Grid.SetColumn(Splitter, isBelow ? 0 : 1);
        Grid.SetColumn(ChatHost, isBelow ? 0 : 2);
        Grid.SetRow(Splitter, isBelow ? 1 : 0);
        Grid.SetRow(ChatHost, isBelow ? 2 : 0);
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
