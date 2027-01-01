namespace GroveGames.Canopy.Desktop.Tests;

public sealed class SystemMotionTests
{
    [Fact]
    public void IsAllowed_AskedTwice_AnswersTheSame()
    {
        Assert.Equal(SystemMotion.IsAllowed(), SystemMotion.IsAllowed());
    }
}
