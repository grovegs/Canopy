using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using GroveGames.Canopy.Desktop.Games;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Workspaces;

// Opens what can be set for a tab, which is the size of its game.
internal sealed class WorkspaceSettingsButton : Button
{
    private const string Drawing = "M3,8 H3.01 M8,8 H8.01 M13,8 H13.01";

    private readonly IWorkspace _workspace;
    private readonly IWorkspaces _workspaces;
    private readonly GameSizeMenu _menu;
    private readonly Flyout _flyout;

    protected override Type StyleKeyOverride => typeof(Button);

    public WorkspaceSettingsButton(IWorkspace workspace, IWorkspaces workspaces)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(workspaces);

        _workspace = workspace;
        _workspaces = workspaces;
        _menu = new GameSizeMenu();
        _flyout = new Flyout { Content = _menu, Placement = PlacementMode.BottomEdgeAlignedRight };
        Flyout = _flyout;
        IsVisible = workspace.Info.EngineName.Length > 0;
        Classes.Add("quiet");
        AutomationProperties.SetName(this, "Settings");
        var drawing = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(Drawing), StrokeThickness = 2.6, StrokeLineCap = PenLineCap.Round, Width = 16, Height = 16 };
        drawing.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, this.GetObservable(ForegroundProperty));
        Content = drawing;
        _flyout.Opening += (_, _) => _menu.Show(_workspaces.Sizes, _workspace.State.Size);
        _menu.SizeChosen += Choose;
        _menu.AddChosen += AddSize;
        _menu.RemoveChosen += RemoveSize;
        workspace.StateChanged += ShowSize;
        ShowSize();
    }

    private void Choose(GameSize size)
    {
        _flyout.Hide();
        _workspace.Resize(size);
    }

    private void AddSize(GameSize size)
    {
        _workspaces.AddSize(size);
        Choose(size);
    }

    private void RemoveSize(GameSize size)
    {
        _flyout.Hide();
        _workspaces.RemoveSize(size);
    }

    private void ShowSize()
    {
        ToolTip.SetTip(this, $"Settings. Game size: {GameSizeMenu.Describe(_workspace.State.Size)}");
    }
}
