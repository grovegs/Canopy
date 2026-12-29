using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace GroveGames.Canopy.App;

internal static class Icons
{
    public const string Cross = "M1,1 L9,9 M9,1 L1,9";
    public const string Check = "M1,6 L4.5,9.5 L11,2";

    public static Path Create(string data)
    {
        ArgumentException.ThrowIfNullOrEmpty(data);

        var icon = new Path { Data = Geometry.Parse(data), StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        icon.Classes.Add("icon");
        return icon;
    }
}
