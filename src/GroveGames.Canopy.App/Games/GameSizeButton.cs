using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Games;

internal sealed class GameSizeButton : Button
{
    private const double MenuWidth = 250;
    private const double IconSize = 16;

    private readonly IWorkspace _workspace;

    protected override Type StyleKeyOverride => typeof(Button);

    public GameSizeButton(IWorkspace workspace, GameSizeMenu menu, Action opening)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(opening);

        _workspace = workspace;
        var flyout = new Flyout { Content = new Decorator { Child = menu, Width = MenuWidth }, Placement = PlacementMode.BottomEdgeAlignedRight };
        flyout.Opening += (_, _) => opening();
        Flyout = flyout;
        var icon = Icons.Create(Icons.Size);
        icon.Width = icon.Height = IconSize;
        Content = icon;
        Classes.AddRange(["round", "quiet"]);
        workspace.StateChanged += ShowSize;
        ShowSize();
    }

    private void ShowSize()
    {
        var details = $"Game size: {GameSizeMenu.Describe(_workspace.State.Size)}";
        ToolTip.SetTip(this, details);
        AutomationProperties.SetName(this, details);
    }
}
