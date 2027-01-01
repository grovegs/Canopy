using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class OpenTabsFileTests
{
    [Fact]
    public void Load_AfterSave_ReturnsTheSameTabs()
    {
        var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        new OpenTabsFile(root).Save(new OpenTabs(["/a", "/b"], ["/b", "/c"], 1));

        var tabs = new OpenTabsFile(root).Load();

        Directory.Delete(root, recursive: true);
        Assert.Equal(["/a", "/b"], tabs.Directories);
        Assert.Equal(["/b", "/c"], tabs.Recent);
        Assert.Equal(1, tabs.Selected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("{}")]
    public void Load_MissingOrBrokenFile_ReturnsNoTabs(string? content)
    {
        var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;

        if (content is not null)
        {
            File.WriteAllText(Path.Combine(root, "tabs.json"), content);
        }

        var tabs = new OpenTabsFile(root).Load();

        Directory.Delete(root, recursive: true);
        Assert.Empty(tabs.Directories);
        Assert.Empty(tabs.Recent);
    }
}
