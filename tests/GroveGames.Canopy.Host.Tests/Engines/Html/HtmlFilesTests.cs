using GroveGames.Canopy.Host.Engines.Html;

namespace GroveGames.Canopy.Host.Tests.Engines.Html;

public sealed class HtmlFilesTests : IDisposable
{
    private readonly string _directory;

    public HtmlFilesTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private string Create(string file)
    {
        var path = Path.GetFullPath(Path.Combine(_directory, file));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        return path;
    }

    [Theory]
    [InlineData("index.html")]
    [InlineData("Assets/StreamingAssets/index.html")]
    [InlineData("Assets/StreamingAssets/Game/index.html")]
    public void FindPage_PlacesOfAGame_FindsIt(string file)
    {
        Assert.Equal(Create(file), HtmlFiles.FindPage(_directory));
    }

    [Theory]
    [InlineData("Assets/WebGLTemplates/Mine/index.html")]
    [InlineData("Assets/StreamingAssets/data.json")]
    [InlineData("docs/index.html")]
    public void FindPage_OtherPages_FindsNone(string file)
    {
        Create(file);

        Assert.Null(HtmlFiles.FindPage(_directory));
    }

    [Fact]
    public void Find_FilesOfTheGame_AreFoundByTheirUrl()
    {
        var root = Path.Combine(_directory, "Game");
        var page = Create("Game/index.html");
        var image = Create("Game/art/my king.png");

        Assert.Equal(page, HtmlFiles.Find(root, "/"));
        Assert.Equal(image, HtmlFiles.Find(root, "/art/my%20king.png"));
        Assert.Null(HtmlFiles.Find(root, "/art"));
        Assert.Null(HtmlFiles.Find(root, "/missing.js"));
    }

    [Theory]
    [InlineData("/../secret.txt")]
    [InlineData("/%2e%2e/secret.txt")]
    [InlineData("/%2e%2e%2fsecret.txt")]
    [InlineData("/../Game-old/secret.txt")]
    [InlineData("/a%00b")]
    public void Find_OutsideTheGame_FindsNothing(string url)
    {
        Create("Game/index.html");
        Create("secret.txt");
        Create("Game-old/secret.txt");

        Assert.Null(HtmlFiles.Find(Path.Combine(_directory, "Game"), url));
    }
}
