using Avalonia.Automation;
using Avalonia.Controls;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.App.Workspaces;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ChatMenu : Button
{
    private const string Dots = "M3,8 H3.01 M8,8 H8.01 M13,8 H13.01";
    private const string Back = "M10,3 L5,8 L10,13";
    private const double MenuWidth = 250;

    private readonly List<ChatMenuItem> _items;
    private readonly StackPanel _rows;
    private readonly Flyout _flyout;
    private bool _isTouch;

    protected override Type StyleKeyOverride => typeof(Button);

    public ChatMenu()
    {
        _items = [];
        _rows = new StackPanel { Spacing = 2, Width = MenuWidth };
        _flyout = new GrowingFlyout { Content = _rows, Placement = PlacementMode.BottomEdgeAlignedLeft };
        _flyout.Opening += (_, _) => ShowItems();
        Flyout = _flyout;
        Content = CommandRow.CreateDrawing(Dots, 3.2);
        Classes.Add("round");
        AutomationProperties.SetName(this, "More");
        ToolTip.SetTip(this, "More");
    }

    public void Add(ChatMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        _items.Add(item);
    }

    public void ShowPage(string title, Control page)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(page);

        _rows.Children.Clear();
        _rows.Children.Add(new CommandRow(Back, title, isPage: false, _isTouch, ShowItems));
        _rows.Children.Add(page);
    }

    public void UseTouch()
    {
        _isTouch = true;
        _flyout.Placement = PlacementMode.BottomEdgeAlignedRight;
        _flyout.VerticalOffset = -PaneLayout.TouchButtonSize;
    }

    public void Close()
    {
        _flyout.Hide();
    }

    private void ShowItems()
    {
        _rows.Children.Clear();

        foreach (var item in _items)
        {
            if (item.StartsGroup)
            {
                _rows.Children.Add(new Separator());
            }

            var row = new CommandRow(item.Icon, item.Label, item.IsPage, _isTouch, () => Run(item));
            row.IsEnabled = item.IsEnabled;
            _rows.Children.Add(row);
        }
    }

    private void Run(ChatMenuItem item)
    {
        if (!item.IsPage)
        {
            Close();
        }

        item.Action();
    }
}
