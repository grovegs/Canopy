using Avalonia;

namespace GroveGames.Canopy.App.Games;

internal static class GamePicture
{
    private const double MaxGap = 4;

    public static Rect Fit(Size bounds, int width, int height)
    {
        var scale = Math.Min(bounds.Width / width, bounds.Height / height);
        var size = new Size(width * scale, height * scale);
        return new Rect(new Point((bounds.Width - size.Width) / 2, (bounds.Height - size.Height) / 2), size);
    }

    public static Rect Fit(Size bounds, int width, int height, double scaling)
    {
        var gapX = bounds.Width * scaling - width;
        var gapY = bounds.Height * scaling - height;

        return gapX is >= 0 and < MaxGap && gapY is >= 0 and < MaxGap
            ? new Rect(Math.Floor(gapX / 2) / scaling, Math.Floor(gapY / 2) / scaling, width / scaling, height / scaling)
            : Fit(bounds, width, height);
    }
}
