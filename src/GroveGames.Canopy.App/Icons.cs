using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App;

internal static class Icons
{
    public const string Cross = "M1,1 L9,9 M9,1 L1,9";
    public const string Check = "M1,6 L4.5,9.5 L11,2";
    public const string Plus = "M8,2 V14 M2,8 H14";
    public const string Branch = "M4,5 V11 M12,5 V6 Q12,8 10,8 H4 M4,1 A2,2 0 1 1 4,5 A2,2 0 1 1 4,1 M4,11 A2,2 0 1 1 4,15 A2,2 0 1 1 4,11 M12,1 A2,2 0 1 1 12,5 A2,2 0 1 1 12,1";
    public const string Copy = "M6,6 H13.5 V13.5 H6 Z M3.5,10 H2.5 V2.5 H10 V3.5";
    public const string Pen = "M2.5,13.5 L3.3,10.3 L11,2.5 L13.5,5 L5.7,12.7 Z M9.5,4 L12,6.5";
    public const string Bin = "M3,4.5 H13 M6,4.5 V2.5 H10 V4.5 M4.2,4.5 L4.9,13.5 H11.1 L11.8,4.5";
    public const string Size = "M2,6 V2 H6 M10,2 H14 V6 M14,10 V14 H10 M6,14 H2 V10";
    public const string Shield = "M8,1.5 L13.5,3.5 V7.5 C13.5,11 11,13.5 8,14.5 C5,13.5 2.5,11 2.5,7.5 V3.5 Z";

    private const double LabelSize = 16;

    public static Control CreateLabel(Path icon, TextBlock text)
    {
        ArgumentNullException.ThrowIfNull(icon);
        ArgumentNullException.ThrowIfNull(text);

        icon.Width = icon.Height = LabelSize;
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { icon, text } };
    }

    public static Path Create(string data)
    {
        ArgumentException.ThrowIfNullOrEmpty(data);

        var icon = new Path { Data = Geometry.Parse(data), StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        icon.Classes.Add("icon");
        return icon;
    }
}
