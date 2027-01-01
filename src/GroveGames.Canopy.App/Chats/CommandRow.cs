using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App.Chats;

internal sealed class CommandRow : Button
{
    private const string Forward = "M6,3 L11,8 L6,13";
    private const double Thickness = 1.4;
    private const double TouchIconScale = 1.2;
    private const double TouchFontSize = 17;

    private readonly string _label;

    public string Label => _label;

    protected override Type StyleKeyOverride => typeof(Button);

    public CommandRow(string icon, string label, bool isPage, bool isTouch, Action action)
    {
        ArgumentException.ThrowIfNullOrEmpty(icon);
        ArgumentException.ThrowIfNullOrEmpty(label);
        ArgumentNullException.ThrowIfNull(action);

        _label = label;
        var drawing = CreateDrawing(icon, Thickness);
        drawing.Margin = isTouch ? new Thickness(2, 0, 16, 0) : new Thickness(0, 0, 12, 0);
        drawing.RenderTransform = isTouch ? new ScaleTransform(TouchIconScale, TouchIconScale) : null;
        var name = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(name, 1);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { drawing, name } };

        if (isPage)
        {
            var arrow = CreateDrawing(Forward, Thickness);
            arrow.Margin = new Thickness(6, 0, 0, 0);
            arrow.Classes.Add("secondary");
            Grid.SetColumn(arrow, 2);
            row.Children.Add(arrow);
        }

        Content = row;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Classes.Add("menu");

        if (isTouch)
        {
            FontSize = TouchFontSize;
        }

        Click += (_, _) => action();
    }

    public static Path CreateDrawing(string data, double thickness)
    {
        var drawing = new Path { Data = Geometry.Parse(data), Width = 16, Height = 16, StrokeThickness = thickness, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        drawing.Classes.Add("icon");
        return drawing;
    }
}
