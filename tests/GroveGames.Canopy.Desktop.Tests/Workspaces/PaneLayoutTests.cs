using GroveGames.Canopy.Desktop.Workspaces;

namespace GroveGames.Canopy.Desktop.Tests.Workspaces;

public sealed class PaneLayoutTests : IDisposable
{
    private readonly string _directory;

    public PaneLayoutTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void GameShare_AfterARestart_IsWhereTheUserPutIt()
    {
        new PaneLayout(_directory).SetGameShare(0.4);

        Assert.Equal(0.4, new PaneLayout(_directory).GameShare);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"gameShare":7}""")]
    public void GameShare_BrokenFile_IsTheDefault(string content)
    {
        File.WriteAllText(Path.Combine(_directory, "layout.json"), content);

        Assert.Equal(0.6, new PaneLayout(_directory).GameShare);
    }
}
