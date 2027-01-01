using Avalonia;
using GroveGames.Canopy.App.Games;

namespace GroveGames.Canopy.App.Tests.Games;

public sealed class GamePictureTests
{
    [Fact]
    public void Fit_PictureAlmostAsLargeAsItsPlace_IsNotStretched()
    {
        Assert.Equal(new Rect(0, 0, 300, 200), GamePicture.Fit(new Size(301, 201), 300, 200, 1));
        Assert.Equal(new Rect(0.5, 0, 300, 200), GamePicture.Fit(new Size(301, 200.5), 600, 400, 2));
    }

    [Fact]
    public void Fit_SmallerOrLargerPicture_FillsItsPlace()
    {
        Assert.Equal(new Rect(0, 50, 300, 150), GamePicture.Fit(new Size(300, 250), 200, 100, 1));
        Assert.Equal(new Rect(0, 0, 299, 199.333), Round(GamePicture.Fit(new Size(299, 199.4), 300, 200, 1)));
    }

    private static Rect Round(Rect rect)
    {
        return new Rect(rect.X, 0, rect.Width, Math.Round(rect.Height, 3));
    }
}
