using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class GitRepositoryTests : IDisposable
{
    private readonly string _root;
    private readonly string _game;

    public GitRepositoryTests()
    {
        _root = Project.Resolve(Directory.CreateTempSubdirectory("canopy-test-").FullName);
        _game = Path.Combine(_root, "Game");
        Directory.CreateDirectory(Path.Combine(_game, "Library"));
        File.WriteAllText(Path.Combine(_game, "a.txt"), "a");
        File.WriteAllText(Path.Combine(_game, ".env"), "secret");
        File.WriteAllText(Path.Combine(_game, "Library", "cache"), "cache");
    }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private static async Task<string> GitAsync(string directory, params string[] arguments)
    {
        var result = await CommandRunner.RunAsync(new ProcessStartInfo("git", ["-C", directory, .. arguments]), TestContext.Current.CancellationToken);
        Assert.Equal(0, result.ExitCode);
        return result.Output.Trim();
    }

    private Task<string> CreateAsync(string? ignored = "/Library/\n")
    {
        return GitRepository.CreateAsync(_game, _ => Task.FromResult(ignored), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CreateAsync_ProjectWithoutGit_CommitsWhatBelongsToIt()
    {
        Assert.True(await GitRepository.CanCreateAsync(_game, TestContext.Current.CancellationToken));

        Assert.Empty(await CreateAsync());

        Assert.Equal([".gitignore", "a.txt"], (await GitAsync(_game, "ls-tree", "-r", "--name-only", "HEAD")).Split('\n'));
        Assert.Empty(await GitAsync(_game, "status", "--porcelain"));
        Assert.True(await new GitWorktrees(Path.Combine(_root, "data"), TimeProvider.System).CanBranchAsync(_game, TestContext.Current.CancellationToken));
        Assert.False(await GitRepository.CanCreateAsync(_game, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateAsync_RepositoryWithoutACommit_KeepsItsIgnoreFile()
    {
        await GitAsync(_game, "init", "-q");
        await File.WriteAllTextAsync(Path.Combine(_game, ".gitignore"), "Library/\n.env\n", TestContext.Current.CancellationToken);
        Assert.True(await GitRepository.CanCreateAsync(_game, TestContext.Current.CancellationToken));

        Assert.Empty(await CreateAsync());

        Assert.Equal("Library/\n.env\n", await File.ReadAllTextAsync(Path.Combine(_game, ".gitignore"), TestContext.Current.CancellationToken));
        Assert.Equal("1", await GitAsync(_game, "rev-list", "--count", "HEAD"));
    }

    [Fact]
    public async Task CreateAsync_AnotherRepositoryInside_LeavesTheProjectAsItWas()
    {
        var inner = Directory.CreateDirectory(Path.Combine(_game, "Inner")).FullName;
        await GitAsync(inner, "init", "-q");

        Assert.Contains("in Inner", await CreateAsync(), StringComparison.Ordinal);

        Assert.False(Path.Exists(Path.Combine(_game, ".git")));
        Assert.False(Path.Exists(Path.Combine(_game, ".gitignore")));
        Assert.True(Path.Exists(Path.Combine(inner, ".git")));
    }

    [Fact]
    public async Task CreateAsync_WithoutTheInternet_ChangesNothing()
    {
        Assert.Contains("internet connection", await CreateAsync(ignored: null), StringComparison.Ordinal);

        Assert.False(Path.Exists(Path.Combine(_game, ".git")));
        Assert.False(Path.Exists(Path.Combine(_game, ".gitignore")));
    }

    [Fact]
    public async Task CreateAsync_FolderAroundTheHomeFolder_IsRefused()
    {
        var home = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))!;

        Assert.Contains("more than one project", await GitRepository.CreateAsync(home, _ => Task.FromResult<string?>(string.Empty), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }
}
