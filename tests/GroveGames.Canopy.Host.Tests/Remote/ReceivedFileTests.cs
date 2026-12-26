using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class ReceivedFileTests : IDisposable
{
    private readonly string _directory;

    public ReceivedFileTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task CompleteAsync_TwoFilesWithOneName_KeepsBoth()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var first = new ReceivedFile(_directory, "hero.png");
        await using var second = new ReceivedFile(_directory, "hero.png");
        await first.WriteAsync(new byte[] { 1 }, cancellationToken);
        await first.WriteAsync(new byte[] { 2 }, cancellationToken);
        await second.WriteAsync(new byte[] { 3 }, cancellationToken);

        var firstPath = await first.CompleteAsync(2);
        var secondPath = await second.CompleteAsync(1);

        Assert.Equal([1, 2], await File.ReadAllBytesAsync(firstPath!, cancellationToken));
        Assert.Equal([3], await File.ReadAllBytesAsync(secondPath!, cancellationToken));
        Assert.Equal("hero.png", Path.GetFileName(secondPath));
    }

    [Fact]
    public async Task CompleteAsync_PartIsMissing_LeavesNothing()
    {
        await using var file = new ReceivedFile(_directory, "hero.png");
        await file.WriteAsync(new byte[] { 1 }, TestContext.Current.CancellationToken);

        var path = await file.CompleteAsync(2);

        Assert.Null(path);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }

    [Fact]
    public async Task WriteAsync_MoreThanAllowed_LeavesNothing()
    {
        var part = new byte[10 * 1024 * 1024];
        await using var file = new ReceivedFile(_directory, "hero.png");

        for (var i = 0; i < 11; i++)
        {
            await file.WriteAsync(part, TestContext.Current.CancellationToken);
        }

        Assert.Null(await file.CompleteAsync(11 * part.Length));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }

    [Theory]
    [InlineData("hero.png", "hero.png")]
    [InlineData("çekiç sesi.wav", "çekiç sesi.wav")]
    [InlineData("../../.ssh/authorized_keys", "authorized_keys")]
    [InlineData("C:\\Windows\\a.dll", "a.dll")]
    [InlineData("..", "file")]
    [InlineData("", "file")]
    [InlineData("a/", "file")]
    [InlineData("a\"b\n?.txt", "a_b__.txt")]
    public void CleanName_AnyName_StaysInItsFolder(string name, string expected)
    {
        Assert.Equal(expected, ReceivedFile.CleanName(name));
    }

    [Fact]
    public void CleanName_LongName_KeepsItsEnd()
    {
        var clean = ReceivedFile.CleanName(new string('a', 500) + ".png");

        Assert.Equal(100, clean.Length);
        Assert.EndsWith("a.png", clean);
    }
}
