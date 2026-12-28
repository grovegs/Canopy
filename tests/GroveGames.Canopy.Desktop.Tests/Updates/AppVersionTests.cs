using GroveGames.Canopy.Desktop.Updates;

namespace GroveGames.Canopy.Desktop.Tests.Updates;

public sealed class AppVersionTests
{
    private static AppVersion Parse(string text)
    {
        Assert.True(AppVersion.TryParse(text, out var version));
        return version;
    }

    [Theory]
    [InlineData("0.10.0", "0.9.9", true)]
    [InlineData("0.4.1-dev", "0.4.0-dev", true)]
    [InlineData("0.4.0", "0.4.0", false)]
    [InlineData("0.3.9", "0.4.0", false)]
    public void IsNewerThan_OtherVersion_ComparesNumbers(string version, string other, bool isNewer)
    {
        Assert.Equal(isNewer, Parse(version).IsNewerThan(Parse(other)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.3-beta")]
    public void TryParse_AnotherForm_Fails(string text)
    {
        Assert.False(AppVersion.TryParse(text, out _));
    }

    [Theory]
    [InlineData("0.0.0", true)]
    [InlineData("0.4.1-dev", false)]
    public void IsLocal_Version_IsTrueForTheOneOfTheRepository(string text, bool isLocal)
    {
        Assert.Equal(isLocal, Parse(text).IsLocal);
        Assert.Equal(text, Parse(text).ToString());
    }
}
