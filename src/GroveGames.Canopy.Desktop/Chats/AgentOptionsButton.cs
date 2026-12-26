using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using GroveGames.Canopy.Host.Agents;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Desktop.Chats;

// Shows what is chosen about the agent, such as its model, and opens a menu to change it.
internal sealed class AgentOptionsButton : Button
{
    private const double MaxMenuHeight = 520;

    private readonly IWorkspace _workspace;
    private readonly StackPanel _items;
    private readonly TextBlock _text;
    private readonly Flyout _flyout;

    protected override Type StyleKeyOverride => typeof(Button);

    public AgentOptionsButton(IWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        _workspace = workspace;
        _items = new StackPanel { Spacing = 2, Width = 240 };
        _text = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        _flyout = new Flyout { Content = new ScrollViewer { Content = _items, MaxHeight = MaxMenuHeight }, Placement = PlacementMode.TopEdgeAlignedLeft };
        _flyout.Opening += (_, _) => ShowItems();
        Flyout = _flyout;
        Content = _text;
        Classes.Add("pill");
        workspace.StateChanged += ShowChosen;
        ShowChosen();
    }

    // The first option is the one that matters most. A second one shows only when the user changed it.
    private void ShowChosen()
    {
        var options = _workspace.State.Options;
        IsVisible = !options.IsEmpty;
        _text.Inlines!.Clear();

        for (var i = 0; i < options.Length; i++)
        {
            var option = options[i];

            if (i == 0)
            {
                _text.Inlines.Add(new Run(GetName(option)));
            }
            else if (option.Choices.Length > 0 && option.Value != option.Choices[0].Value)
            {
                var run = new Run("  " + GetName(option));
                run.Classes.Add("secondary");
                _text.Inlines.Add(run);
            }
        }
    }

    private void ShowItems()
    {
        _items.Children.Clear();

        foreach (var option in _workspace.State.Options)
        {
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

    private static string GetName(AgentOption option)
    {
        foreach (var choice in option.Choices)
        {
            if (choice.Value == option.Value)
            {
                return choice.Name;
            }
        }

        return option.Value;
    }
}
