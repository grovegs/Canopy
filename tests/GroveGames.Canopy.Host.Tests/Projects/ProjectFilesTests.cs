using System.Diagnostics;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class ProjectFilesTests : IDisposable
{
    private readonly string _directory;

    public ProjectFilesTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-files").FullName;
        Write("Assets/Scripts/Player.cs");
        Write("Assets/Scripts/Player.cs.meta");
        Write("Assets/PlayerArt/hat.png");
        Write("Assets/Scripts/OldPlayer.cs");
        Write("Library/Player.bin");
        Write(".hidden/Player.txt");
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    private void Write(string path)
    {
        path = Path.Combine(_directory, path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
    }

    [Fact]
    public async Task FindAsync_Repository_LeavesOutWhatGitIgnores()
    {
        File.WriteAllText(Path.Combine(_directory, ".gitignore"), "Library/\n.hidden/\n");
        using var git = Process.Start("git", ["-C", _directory, "init", "-q"]);
        await git.WaitForExitAsync(TestContext.Current.CancellationToken);
        var files = new ProjectFiles(_directory, TimeProvider.System);

        var found = await files.FindAsync("player", TestContext.Current.CancellationToken);

        Assert.Equal(["Assets/Scripts/Player.cs", "Assets/Scripts/Player.cs.meta", "Assets/Scripts/OldPlayer.cs", "Assets/PlayerArt/hat.png"], found);
    }

    [Fact]
    public async Task FindAsync_PlainFolder_LeavesOutHiddenFolders()
    {
        var files = new ProjectFiles(_directory, TimeProvider.System);

        var found = await files.FindAsync("player.", TestContext.Current.CancellationToken);

        Assert.Contains("Library/Player.bin", found);
        Assert.DoesNotContain(".hidden/Player.txt", found);
        Assert.Empty(await files.FindAsync("nothing like it", TestContext.Current.CancellationToken));
    }
}
