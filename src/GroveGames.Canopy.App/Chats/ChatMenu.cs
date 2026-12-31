using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using GroveGames.Canopy.App.Motions;

namespace GroveGames.Canopy.App.Chats;

internal sealed class ChatMenu : Button
{
    private const string Dots = "M3,8 H3.01 M8,8 H8.01 M13,8 H13.01";
    private const string Back = "M10,3 L5,8 L10,13";
    private const string Forward = "M6,3 L11,8 L6,13";
    private const double MenuWidth = 250;

    private readonly List<ChatMenuItem> _items;
    private readonly StackPanel _rows;
    private readonly Flyout _flyout;

    protected override Type StyleKeyOverride => typeof(Button);

    public ChatMenu()
    {
        _items = [];
        _rows = new StackPanel { Spacing = 2, Width = MenuWidth };
        _flyout = new GrowingFlyout { Content = _rows, Placement = PlacementMode.BottomEdgeAlignedLeft };
        _flyout.Opening += (_, _) => ShowItems();
        Flyout = _flyout;
        Content = CreateDrawing(Dots, 3.2);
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
        _rows.Children.Add(CreateRow(Back, title, string.Empty, false, ShowItems));
        _rows.Children.Add(page);
    }

    public void OpenToTheLeft()
    {
        _flyout.Placement = PlacementMode.BottomEdgeAlignedRight;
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

            var row = CreateRow(item.Icon, item.Label, item.Details, item.IsPage, () => Run(item));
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

    private static Button CreateRow(string icon, string label, string details, bool isPage, Action action)
    {
        var drawing = CreateDrawing(icon, 1.4);
        drawing.Margin = new Thickness(0, 0, 12, 0);
        var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        var more = new TextBlock { Text = details, VerticalAlignment = VerticalAlignment.Center };
        more.Classes.Add("secondary");
        Grid.SetColumn(name, 1);
        Grid.SetColumn(more, 2);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Children = { drawing, name, more } };

        if (isPage)
        {
            var arrow = CreateDrawing(Forward, 1.4);
            arrow.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(arrow, 3);
            row.Children.Add(arrow);
        }

        var button = new Button { Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.Classes.Add("menu");
        button.Click += (_, _) => action();
        return button;
    }

    private static Avalonia.Controls.Shapes.Path CreateDrawing(string data, double thickness)
    {
        var drawing = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(data), Width = 16, Height = 16, StrokeThickness = thickness, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        drawing.Classes.Add("icon");
        return drawing;
    }
}
