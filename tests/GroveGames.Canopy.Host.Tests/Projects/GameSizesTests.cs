using GroveGames.Canopy.Host.Games;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class GameSizesTests : IDisposable
{
    private static readonly GameSize s_phone = new(390, 844);

    private readonly string _directory;

    public GameSizesTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Add_Size_IsThereForEveryProjectAfterARestart()
    {
        var sizes = new GameSizes(_directory);

        Assert.True(sizes.Add(s_phone));
        Assert.False(sizes.Add(s_phone));
        sizes.Choose("one", s_phone);

        var next = new GameSizes(_directory);
        Assert.Equal(["1080x1920", "1920x1080", "390x844"], next.All.Select(static size => size.ToString()));
        Assert.Equal(s_phone, next.GetChosen("one"));
        Assert.True(next.GetChosen("two").IsEmpty);
    }

    [Fact]
    public void Remove_SizeOfAProject_LeavesItWithoutOne()
    {
        var sizes = new GameSizes(_directory);
        sizes.Add(s_phone);
        sizes.Choose("one", s_phone);
        sizes.Choose("two", new GameSize(1080, 1920));

        Assert.True(sizes.Remove(s_phone));

        var next = new GameSizes(_directory);
        Assert.DoesNotContain(s_phone, next.All);
        Assert.True(next.GetChosen("one").IsEmpty);
        Assert.False(next.GetChosen("two").IsEmpty);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"sizes":[{"width":-1,"height":5},{"width":1000000,"height":600}],"chosen":{"one":{"width":1,"height":1}}}""")]
    public void Load_BrokenFile_HasNoBrokenSizes(string content)
    {
        File.WriteAllText(Path.Combine(_directory, "sizes.json"), content);

        var sizes = new GameSizes(_directory);

        Assert.All(sizes.All, static size => Assert.True(size.IsValid));
        Assert.True(sizes.GetChosen("one").IsEmpty);
    }
}
