using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Games;

internal sealed class GameSizeButton : Button
{
    private const double MenuWidth = 250;

    private readonly IWorkspace _workspace;
    private readonly TextBlock _text;

    protected override Type StyleKeyOverride => typeof(Button);

    public GameSizeButton(IWorkspace workspace, GameSizeMenu menu, Action opening, bool isTouch)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(opening);

        _workspace = workspace;
        _text = new TextBlock { IsVisible = !isTouch };
        var flyout = new Flyout { Content = new Decorator { Child = menu, Width = MenuWidth }, Placement = PlacementMode.BottomEdgeAlignedRight };
        flyout.Opening += (_, _) => opening();
        Flyout = flyout;
        Content = Icons.CreateLabel(Icons.Create(Icons.Size), _text);
        Classes.AddRange(isTouch ? ["round", "quiet"] : ["pill", "quiet"]);
        ToolTip.SetTip(this, "Size of the game");
        workspace.StateChanged += ShowSize;
        ShowSize();
    }

    private void ShowSize()
    {
        var size = _workspace.State.Size;
        _text.Text = size.IsEmpty ? "Auto size" : GameSizeMenu.Describe(size);
        AutomationProperties.SetName(this, $"Game size: {GameSizeMenu.Describe(size)}");
    }
}
