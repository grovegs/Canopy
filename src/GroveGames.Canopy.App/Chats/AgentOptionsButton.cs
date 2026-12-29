using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Workspaces;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App.Chats;

internal sealed class AgentOptionsButton : Button
{
    private const double MaxMenuHeight = 520;

    private readonly IWorkspace _workspace;
    private readonly StackPanel _items;
    private readonly TextBlock _text;
    private readonly Flyout _flyout;
    private readonly Path _icon;
    private string _iconData;

    protected override Type StyleKeyOverride => typeof(Button);

    public AgentOptionsButton(IWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        _workspace = workspace;
        _items = new StackPanel { Spacing = 2, Width = 240 };
        _iconData = string.Empty;
        _icon = new Path { Name = "AgentIcon", Width = 14, Height = 14, Stretch = Stretch.Uniform, StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        _icon.Classes.Add("icon");
        _text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        _flyout = new Flyout { Content = new ScrollViewer { Content = _items, MaxHeight = MaxMenuHeight }, Placement = PlacementMode.TopEdgeAlignedLeft };
        _flyout.Opening += (_, _) => ShowItems();
        Flyout = _flyout;
        Content = new DockPanel { Children = { _icon, _text } };
        Classes.Add("pill");
        workspace.StateChanged += ShowChosen;
        ShowChosen();
        ShowIconOnly(false);
    }

    public void ShowIconOnly(bool isIconOnly)
    {
        _text.IsVisible = !isIconOnly || !_icon.IsVisible;
        _icon.Margin = new Thickness(0, 0, _text.IsVisible ? 8 : 0, 0);
    }

    private void ShowChosen()
    {
        var state = _workspace.State;
        var isFirst = true;
        ShowIcon(state);
        _text.Inlines!.Clear();

        foreach (var option in state.Options)
        {
            if (option.Id == AgentOption.ModeId)
            {
                continue;
            }

            if (isFirst)
            {
                _text.Inlines.Add(new Run(option.GetChosenName()));
                isFirst = false;
            }
            else if (option.Choices.Length > 0 && option.Value != option.Choices[0].Value)
            {
                var run = new Run("  " + option.GetChosenName());
                run.Classes.Add("secondary");
                _text.Inlines.Add(run);
            }
        }

        IsHitTestVisible = !isFirst;
        IsVisible = !isFirst || state.AgentName.Length > 0;

        if (isFirst)
        {
            _text.Inlines.Add(new Run(state.AgentName));
        }
    }

    private void ShowIcon(WorkspaceState state)
    {
        _icon.IsVisible = state.AgentIcon.Length > 0;

        if (_iconData == state.AgentIcon)
        {
            return;
        }

        _iconData = state.AgentIcon;
        _icon.Data = _iconData.Length > 0 ? Geometry.Parse(_iconData) : null;
        ToolTip.SetTip(this, state.AgentName);
        AutomationProperties.SetName(_icon, state.AgentName);
    }

    private void ShowItems()
    {
        _items.Children.Clear();

        foreach (var option in _workspace.State.Options)
        {
            if (option.Id == AgentOption.ModeId)
            {
                continue;
            }

            var title = new TextBlock { Text = option.Name, Margin = new Thickness(8, _items.Children.Count > 0 ? 10 : 2, 8, 2), FontSize = 12 };
            title.Classes.Add("secondary");
            _items.Children.Add(title);

            foreach (var choice in option.Choices)
            {
                var row = MenuRow.Create(choice.Name, string.Empty, choice.Value == option.Value, () => Choose(option, choice));

                if (choice.Description.Length > 0)
                {
                    ToolTip.SetTip(row, choice.Description);
                }

                _items.Children.Add(row);
            }
        }
    }

    private void Choose(AgentOption option, AgentChoice choice)
    {
        _flyout.Hide();
        _workspace.Choose(option.Id, choice.Value);
    }
}
