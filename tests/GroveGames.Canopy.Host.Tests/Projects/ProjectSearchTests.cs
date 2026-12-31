using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class ProjectSearchTests : IDisposable
{
    private readonly string _root;

    public ProjectSearchTests()
    {
        _root = Project.Resolve(Directory.CreateTempSubdirectory("canopy-test-").FullName);
    }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private void Create(params string[] folders)
    {
        foreach (var folder in folders)
        {
            var path = Directory.CreateDirectory(Path.Combine(_root, folder)).FullName;
            File.WriteAllText(Path.Combine(path, "index.html"), string.Empty);
        }
    }

    private async Task<string[]> FindAsync()
    {
        var found = await ProjectSearch.FindAsync(_root, static folder => File.Exists(Path.Combine(folder, "index.html")), TestContext.Current.CancellationToken);
        return [.. found.Select(folder => Path.GetRelativePath(_root, folder).Replace('\\', '/'))];
    }

    [Fact]
    public async Task FindAsync_ProjectWithPagesInside_IsOneProject()
    {
        Create([.. Enumerable.Range(1, 50).Select(static number => $"src/game/levels/{number}"), "src/game"]);

        Assert.Equal(["src/game"], await FindAsync());
    }

    [Fact]
    public async Task FindAsync_SeveralProjects_AreInOrderWithoutPackages()
    {
        Create("b", "a/deep", ".hidden", "node_modules/thing", "c/node_modules/thing", "1/2/3/4", "1/2/x/4/5");

        Assert.Equal(["b", "a/deep", "1/2/3/4"], await FindAsync());
    }

    [Fact]
    public async Task FindAsync_FolderWithVeryManyProjects_Stops()
    {
        Create([.. Enumerable.Range(1, 120).Select(static number => $"game{number}")]);

        Assert.Equal(100, (await FindAsync()).Length);
    }

    [Fact]
    public async Task FindAsync_BuildThatGitIgnores_IsLeftOut()
    {
        Create("game", "dist");
        await File.WriteAllTextAsync(Path.Combine(_root, ".gitignore"), "dist/\n", TestContext.Current.CancellationToken);
        await CommandRunner.RunAsync(new ProcessStartInfo("git", ["-C", _root, "init", "-q"]), TestContext.Current.CancellationToken);

        Assert.Equal(["game"], await FindAsync());
    }

    [Fact]
    public async Task FindAsync_Nothing_IsEmpty()
    {
        Directory.CreateDirectory(Path.Combine(_root, "docs"));

        Assert.Empty(await FindAsync());
    }
}
