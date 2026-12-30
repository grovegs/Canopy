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

    public GameSizeButton(IWorkspace workspace, GameSizeMenu menu, Action opening)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(opening);

        _workspace = workspace;
        _text = new TextBlock();
        var flyout = new Flyout { Content = new Decorator { Child = menu, Width = MenuWidth }, Placement = PlacementMode.TopEdgeAlignedLeft };
        flyout.Opening += (_, _) => opening();
        Flyout = flyout;
        Content = Icons.CreateLabel(workspace.Info.EngineIcon, _text);
        Classes.AddRange(["pill", "quiet"]);
        ToolTip.SetTip(this, "Size of the game");
        workspace.StateChanged += ShowSize;
        ShowSize();
    }

    private void ShowSize()
    {
        _text.Text = GameSizeMenu.Describe(_workspace.State.Size);
        AutomationProperties.SetName(this, $"Game size: {_text.Text}");
    }
}
