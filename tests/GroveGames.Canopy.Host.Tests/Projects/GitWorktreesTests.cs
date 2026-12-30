using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class GitWorktreesTests : IDisposable
{
    private readonly string _root;
    private readonly string _repository;
    private readonly GitWorktrees _worktrees;

    public GitWorktreesTests()
    {
        _root = Project.Resolve(Directory.CreateTempSubdirectory("canopy-test-").FullName);
        _repository = Path.Combine(_root, "My Game");
        _worktrees = new GitWorktrees(Path.Combine(_root, "data"));
        Directory.CreateDirectory(Path.Combine(_repository, "Client"));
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
        var result = await CommandRunner.RunAsync(new ProcessStartInfo("git", ["-C", directory, "-c", "user.name=t", "-c", "user.email=t@example.com", .. arguments]), TestContext.Current.CancellationToken);
        Assert.Equal(0, result.ExitCode);
        return result.Output.Trim();
    }

    private async Task<string> CreateAsync()
    {
        await GitAsync(_repository, "init", "-q");
        await File.WriteAllTextAsync(Path.Combine(_repository, ".gitignore"), "Library/\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_repository, "Client", "a.txt"), "a", TestContext.Current.CancellationToken);
        await GitAsync(_repository, "add", ".");
        await GitAsync(_repository, "commit", "-qm", "first");
        return (await _worktrees.CreateAsync(Path.Combine(_repository, "Client"), TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task Create_ProjectInASubfolder_ReturnsThatFolderInTheCopy()
    {
        var copy = await CreateAsync();
        var second = await _worktrees.CreateAsync(Path.Combine(_repository, "Client"), TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(_root, "data", "worktrees", "Client-2", "Client"), copy);
        Assert.True(File.Exists(Path.Combine(copy, "a.txt")));
        Assert.Equal("canopy/Client-2", await GitAsync(copy, "symbolic-ref", "--short", "HEAD"));
        Assert.Equal("canopy/Client-2", GitWorktrees.ReadBranch(copy));
        Assert.Equal(await GitAsync(_repository, "symbolic-ref", "--short", "HEAD"), GitWorktrees.ReadBranch(_repository));
        Assert.Equal(Path.GetFileName(_repository), GitWorktrees.ReadRepository(Path.Combine(_repository, "Client")));
        Assert.Equal(Path.GetFileName(_repository), GitWorktrees.ReadRepository(copy));
        Assert.True(GitWorktrees.IsWorktree(copy));
        Assert.False(GitWorktrees.IsWorktree(_repository));
        Assert.Equal(Path.Combine(_root, "data", "worktrees", "Client-3", "Client"), second);
    }

    [Fact]
    public void IsWorktree_OrdinaryRepositoryInAFolderOfThatName_IsFalse()
    {
        var repository = Path.Combine(_root, "worktrees");
        Directory.CreateDirectory(Path.Combine(repository, ".git"));
        File.WriteAllText(Path.Combine(repository, ".git", "HEAD"), "ref: refs/heads/main");

        Assert.Equal("main", GitWorktrees.ReadBranch(repository));
        Assert.False(GitWorktrees.IsWorktree(repository));
    }

    [Theory]
    [InlineData("https://github.com/grovegs/Fireflies.git")]
    [InlineData("https://github.com/grovegs/Fireflies/")]
    [InlineData("git@github.com:grovegs/Fireflies.git")]
    [InlineData("server:Fireflies")]
    public async Task ReadRepository_HasAnOrigin_IsItsNameInTheCopyToo(string url)
    {
        var copy = await CreateAsync();
        await GitAsync(_repository, "remote", "add", "other", "https://github.com/grovegs/Other.git");
        await GitAsync(_repository, "remote", "add", "origin", url);

        Assert.Equal("Fireflies", GitWorktrees.ReadRepository(_repository));
        Assert.Equal("Fireflies", GitWorktrees.ReadRepository(copy));
    }

    [Fact]
    public void ReadRepository_NoRepository_IsNull()
    {
        Assert.Null(GitWorktrees.ReadRepository(_repository));
    }

    [Fact]
    public async Task Create_NoRepository_ReturnsNull()
    {
        Assert.Null(await _worktrees.CreateAsync(_repository, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Remove_NothingNew_RemovesTheCopyAndItsBranch()
    {
        var copy = await CreateAsync();
        Directory.CreateDirectory(Path.Combine(copy, "Library"));
        await File.WriteAllTextAsync(Path.Combine(copy, "Library", "cache"), "x", TestContext.Current.CancellationToken);

        Assert.True(await _worktrees.RemoveIfUnchangedAsync(copy, TestContext.Current.CancellationToken));

        Assert.False(Directory.Exists(copy));
        Assert.Empty(await GitAsync(_repository, "branch", "--list", "canopy/*"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Remove_WithNewWork_KeepsIt(bool isCommitted)
    {
        var copy = await CreateAsync();
        await File.WriteAllTextAsync(Path.Combine(copy, "new.txt"), "x", TestContext.Current.CancellationToken);

        if (isCommitted)
        {
            await GitAsync(copy, "add", ".");
            await GitAsync(copy, "commit", "-qm", "work");
        }

        Assert.False(await _worktrees.RemoveIfUnchangedAsync(copy, TestContext.Current.CancellationToken));

        Assert.True(File.Exists(Path.Combine(copy, "new.txt")));
        Assert.NotEmpty(await GitAsync(_repository, "branch", "--list", "canopy/*"));
    }

    [Fact]
    public async Task Remove_TheUsersOwnRepository_DoesNothing()
    {
        await CreateAsync();

        Assert.False(await _worktrees.RemoveIfUnchangedAsync(_repository, TestContext.Current.CancellationToken));

        Assert.True(Directory.Exists(_repository));
    }
}
