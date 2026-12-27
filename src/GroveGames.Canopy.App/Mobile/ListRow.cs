using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App.Mobile;

// One line of a list on a phone, wide enough for a finger.
internal static class ListRow
{
    public const string AddIcon = "M8,2 V14 M2,8 H14";

    public static Button Create(string icon, Control text, Control? end, Action action)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 28, Children = { text } };
        Grid.SetColumn(text, 1);

        if (icon.Length > 0)
        {
            var drawing = CreateDrawing(icon, 1.4);
            drawing.Margin = new Thickness(0, 0, 14, 0);
            row.Children.Add(drawing);
        }

        if (end is not null)
        {
            Grid.SetColumn(end, 2);
            row.Children.Add(end);
        }

        var button = new Button { Content = row };
        button.Classes.Add("row");
        button.Click += (_, _) => action();
        return button;
    }

    // A name and, when there is something to say about it, a line below.
    public static StackPanel CreateText(string text, string details, bool needsAnswer)
    {
        var panel = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = text, FontSize = 17, TextTrimming = TextTrimming.CharacterEllipsis } } };

        if (details.Length > 0)
        {
            var line = new TextBlock { Text = details, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
            line.Classes.Add(needsAnswer ? "attention" : "secondary");
            panel.Children.Add(line);
        }

        return panel;
    }

    private static Path CreateDrawing(string data, double thickness)
    {
        var drawing = new Path { Data = Geometry.Parse(data), Width = 20, Height = 20, Stretch = Stretch.Uniform, StrokeThickness = thickness, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center };
        drawing.Classes.Add("icon");
        return drawing;
    }
}
