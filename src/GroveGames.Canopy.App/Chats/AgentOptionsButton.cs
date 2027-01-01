using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Workspaces;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App.Chats;

internal sealed class AgentOptionsButton : Button
{
    private const double MaxMenuHeight = 520;

    private readonly IWorkspace _workspace;
    private readonly StackPanel _items;
    private readonly FirstFitPanel _names;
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
        _names = new FirstFitPanel();
        _flyout = new GrowingFlyout { Content = new ScrollViewer { Content = _items, MaxHeight = MaxMenuHeight }, Placement = PlacementMode.TopEdgeAlignedLeft };
        _flyout.Opening += (_, _) => ShowItems();
        Flyout = _flyout;
        Content = new DockPanel { Children = { _icon, _names } };
        Classes.Add("pill");
        workspace.StateChanged += ShowChosen;
        ShowChosen();
    }

    private void ShowChosen()
    {
        var state = _workspace.State;
        var (name, details) = (string.Empty, string.Empty);
        ShowIcon(state);

        foreach (var option in state.Options)
        {
            if (option.Id == AgentOption.ModeId)
            {
                continue;
            }

            if (name.Length == 0)
            {
                name = option.GetChosenName();
            }
            else if (option.Choices.Length > 0 && option.Value != option.Choices[0].Value)
            {
                details += "  " + option.GetChosenName();
            }
        }

        IsHitTestVisible = name.Length > 0;
        ShowName(name.Length > 0 ? name : state.AgentName, details);
    }

    private void ShowName(string name, string details)
    {
        IsVisible = name.Length > 0;
        AutomationProperties.SetName(this, name + details);
        var end = name.IndexOf(" (", StringComparison.Ordinal);
        var shortName = end > 0 ? name[..end] : name;
        _names.Children.Clear();
        AddName(name, details);
        AddName(shortName, details);
        AddName(shortName, string.Empty);

        if (_icon.IsVisible)
        {
            _names.Children.Add(new Control());
        }
    }

    private void AddName(string name, string details)
    {
        var text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, ClipToBounds = true, Margin = new Thickness(_icon.IsVisible ? 8 : 0, 0, 0, 0) };
        text.Inlines!.Add(new Run(name));

        if (details.Length > 0)
        {
            var run = new Run(details);
            run.Classes.Add("secondary");
            text.Inlines.Add(run);
        }

        _names.Children.Add(text);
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

            var title = new TextBlock { Text = option.Name, Margin = new Thickness(8, _items.Children.Count > 0 ? 12 : 6, 8, 4), FontSize = 12 };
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
