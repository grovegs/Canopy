using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ModeButton : Button
{
    private const double MaxNameWidth = 130;

    private readonly IWorkspace _workspace;
    private readonly StackPanel _items;
    private readonly TextBlock _text;
    private readonly Flyout _flyout;

    protected override Type StyleKeyOverride => typeof(Button);

    public ModeButton(IWorkspace workspace, bool hasIcon)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        _workspace = workspace;
        _items = new StackPanel { Spacing = 2, Width = 280 };
        _text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = MaxNameWidth };
        _flyout = new GrowingFlyout { Content = _items, Placement = PlacementMode.TopEdgeAlignedLeft };
        _flyout.Opening += (_, _) => ShowItems();
        Flyout = _flyout;
        Content = hasIcon ? Icons.CreateLabel(Icons.Create(Icons.Shield), _text) : _text;
        Classes.Add("pill");
        ToolTip.SetTip(this, "How often the agent asks");
        workspace.StateChanged += ShowChosen;
        ShowChosen();
    }

    private void ShowChosen()
    {
        IsVisible = TryGetMode(out var mode);
        _text.Text = mode.GetChosenName();
        AutomationProperties.SetName(this, $"Mode: {_text.Text}");
    }

    private void ShowItems()
    {
        _items.Children.Clear();

        if (!TryGetMode(out var mode))
        {
            return;
        }

        foreach (var choice in mode.Choices)
        {
            _items.Children.Add(MenuRow.Create(choice.Name, string.Empty, choice.Value == mode.Value, () => Choose(choice), description: choice.Description));
        }
    }

    private void Choose(AgentChoice choice)
    {
        _flyout.Hide();
        _workspace.Choose(AgentOption.ModeId, choice.Value);
    }

    private bool TryGetMode(out AgentOption mode)
    {
        foreach (var option in _workspace.State.Options)
        {
            if (option.Id == AgentOption.ModeId)
            {
                mode = option;
                return true;
            }
        }

        mode = default;
        return false;
    }
}
