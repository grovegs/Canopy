using Avalonia;

namespace GroveGames.Canopy.Desktop.Games;

internal static class GamePicture
{
    // As large as fits, in the middle.
    public static Rect Fit(Size bounds, int width, int height)
    {
        var scale = Math.Min(bounds.Width / width, bounds.Height / height);
        var size = new Size(width * scale, height * scale);
        return new Rect(new Point((bounds.Width - size.Width) / 2, (bounds.Height - size.Height) / 2), size);
    }
}
