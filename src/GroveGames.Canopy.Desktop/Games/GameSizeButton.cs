using Avalonia.Controls;
using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Games;

// Shows the size of a tab's game and opens the menu to choose another.
internal sealed class GameSizeButton : Button
{
    private readonly IWorkspace _workspace;
    private readonly IWorkspaces _workspaces;
    private readonly GameSizeMenu _menu;
    private readonly Flyout _flyout;

    protected override Type StyleKeyOverride => typeof(Button);

    public GameSizeButton(IWorkspace workspace, IWorkspaces workspaces)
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
        ToolTip.SetTip(this, "Size of the game");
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
        Content = $"{GameSizeMenu.Describe(_workspace.State.Size)} ▾";
    }
}
