using System.Diagnostics;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class GitWorktreesTests : IDisposable
{
    private const string Id = "0123456789abcdef0123456789abcdef";

    private readonly string _root;
    private readonly string _repository;
    private readonly GitWorktrees _worktrees;

    private string Loose => Path.Combine(_root, "loose");

    public GitWorktreesTests()
    {
        _root = Project.Resolve(Directory.CreateTempSubdirectory("canopy-test-").FullName);
        _repository = Path.Combine(_root, "My Game");
        _worktrees = new GitWorktrees(Path.Combine(_root, "data"), TimeProvider.System);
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
        await File.WriteAllTextAsync(Path.Combine(_repository, ".gitignore"), "Library/\n.env\nlocal.txt\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_repository, "Client", "a.txt"), "a", TestContext.Current.CancellationToken);
        await GitAsync(_repository, "add", ".");
        await GitAsync(_repository, "commit", "-qm", "first");
        return (await _worktrees.CreateAsync(Path.Combine(_repository, "Client"), TestContext.Current.CancellationToken))!.Value.Directory;
    }

    [Fact]
    public async Task DescribeProblem_ProjectThatCannotHaveSeveralTabs_NamesTheReason()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Contains("git is not installed", await _worktrees.DescribeProblemAsync(_repository, "canopy-no-such-program", token), StringComparison.Ordinal);
        Assert.Contains("this project has none", await _worktrees.DescribeProblemAsync(_repository, token), StringComparison.Ordinal);

        await GitAsync(_repository, "init", "-q");
        Assert.Contains("not committed yet", await _worktrees.DescribeProblemAsync(_repository, token), StringComparison.Ordinal);

        await CreateAsync();
        Assert.Empty(await _worktrees.DescribeProblemAsync(_repository, token));

        await File.WriteAllTextAsync(Path.Combine(_repository, ".git", "HEAD"), "broken", token);
        Assert.Contains("cannot read the repository", await _worktrees.DescribeProblemAsync(_repository, token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_ProjectInASubfolder_ReturnsThatFolderInTheCopy()
    {
        var copy = await CreateAsync();
        var second = await _worktrees.CreateAsync(Path.Combine(_repository, "Client"), TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(_root, "data", "worktrees", "Client-1", "Client"), copy);
        Assert.True(File.Exists(Path.Combine(copy, "a.txt")));
        Assert.Equal("canopy/Client-1", await GitAsync(copy, "symbolic-ref", "--short", "HEAD"));
        Assert.Equal("canopy/Client-1", GitWorktrees.ReadBranch(copy));
        Assert.Equal(await GitAsync(_repository, "symbolic-ref", "--short", "HEAD"), GitWorktrees.ReadBranch(_repository));
        Assert.Equal(Path.GetFileName(_repository), GitWorktrees.ReadRepository(Path.Combine(_repository, "Client")));
        Assert.Equal(Path.GetFileName(_repository), GitWorktrees.ReadRepository(copy));
        Assert.True(GitWorktrees.IsWorktree(copy));
        Assert.False(GitWorktrees.IsWorktree(_repository));
        Assert.Equal(Path.Combine(_root, "data", "worktrees", "Client-2", "Client"), second!.Value.Directory);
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
    public async Task Create_ProjectHasLocalSettings_TakesThemAlongButNoOtherIgnoredFiles()
    {
        await CreateAsync();
        var client = Path.Combine(_repository, "Client");
        await WriteAsync(Path.Combine(client, ".env"), "key");
        await WriteAsync(Path.Combine(client, "local.txt"), "x");
        await WriteAsync(Path.Combine(client, "Library", "cache"), "x");

        var copy = (await _worktrees.CreateAsync(client, TestContext.Current.CancellationToken))!.Value.Directory;

        Assert.Equal("key", await ReadAsync(Path.Combine(copy, ".env")));
        Assert.False(File.Exists(Path.Combine(copy, "local.txt")));
        Assert.False(Directory.Exists(Path.Combine(copy, "Library")));
    }

    [Fact]
    public async Task Create_ProjectIsBehindItsOrigin_StartsFromTheOrigin()
    {
        await CreateAsync();
        var client = Path.Combine(_root, "Other");
        await GitAsync(_root, "clone", "-q", _repository, client);
        await WriteAsync(Path.Combine(_repository, "new.txt"), "x");
        await GitAsync(_repository, "add", ".");
        await GitAsync(_repository, "commit", "-qm", "second");

        var copy = (await _worktrees.CreateAsync(client, TestContext.Current.CancellationToken))!.Value;

        Assert.True(File.Exists(Path.Combine(copy.Folder, "new.txt")));
        Assert.False(File.Exists(Path.Combine(client, "new.txt")));
    }

    [Fact]
    public async Task Create_ProjectHasCommitsOfItsOwn_StartsFromThem()
    {
        await CreateAsync();
        var client = Path.Combine(_root, "Other");
        await GitAsync(_root, "clone", "-q", _repository, client);
        await WriteAsync(Path.Combine(client, "own.txt"), "x");
        await GitAsync(client, "add", ".");
        await GitAsync(client, "commit", "-qm", "own");

        var copy = (await _worktrees.CreateAsync(client, TestContext.Current.CancellationToken))!.Value;

        Assert.True(File.Exists(Path.Combine(copy.Folder, "own.txt")));
    }

    [Fact]
    public async Task CanBranch_FolderThatIsNotInTheLastCommit_IsFalse()
    {
        await CreateAsync();
        var added = Directory.CreateDirectory(Path.Combine(_repository, "Added")).FullName;

        Assert.True(await _worktrees.CanBranchAsync(_repository, TestContext.Current.CancellationToken));
        Assert.True(await _worktrees.CanBranchAsync(Path.Combine(_repository, "Client"), TestContext.Current.CancellationToken));
        Assert.False(await _worktrees.CanBranchAsync(added, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Restore_ChangesThatWereNotCommitted_AreBackWithTheSideFiles()
    {
        var copy = await CreateAsync();
        var top = Path.GetDirectoryName(copy)!;
        await WriteAsync(Path.Combine(copy, "kept.txt"), "1");
        await WriteAsync(Path.Combine(copy, "gone.txt"), "1");
        await GitAsync(copy, "add", ".");
        await GitAsync(copy, "commit", "-qm", "work");
        await WriteAsync(Path.Combine(copy, "kept.txt"), "2");
        File.Delete(Path.Combine(copy, "gone.txt"));
        await WriteAsync(Path.Combine(copy, "Ağaç klasörü", "yeni dosya.txt"), "3");
        await WriteAsync(Path.Combine(copy, "Library", "cache"), "4");
        await WriteAsync(Path.Combine(copy, ".env"), "5");
        var before = await GitAsync(copy, "status", "--porcelain");

        var work = (await _worktrees.SaveAsync(top, Id, TestContext.Current.CancellationToken))!.Value;
        Assert.True(await _worktrees.RemoveAsync(Path.Combine(_repository, "Client"), top, Loose, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(top));
        Assert.True(File.Exists(Path.Combine(Loose, "Client", ".env")));
        Assert.True(work.HasChanges);
        Assert.True(work.HasCommits);
        var back = (await _worktrees.RestoreAsync(Path.Combine(_repository, "Client"), Id, work.Branch, work.HasChanges, TestContext.Current.CancellationToken))!.Value;

        Assert.Equal(copy, back.Directory);
        Assert.Equal("canopy/Client-1", back.Branch);
        Assert.Equal(before, await GitAsync(copy, "status", "--porcelain"));
        Assert.Equal("2", await ReadAsync(Path.Combine(copy, "kept.txt")));
        Assert.Equal("3", await ReadAsync(Path.Combine(copy, "Ağaç klasörü", "yeni dosya.txt")));
        Assert.Equal("4", await ReadAsync(Path.Combine(copy, "Library", "cache")));
        Assert.False(File.Exists(Path.Combine(copy, "gone.txt")));
    }

    [Fact]
    public void Delete_FolderWithALinkToAnother_LeavesTheOtherAlone()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Links need special rights on Windows.");
        var other = Directory.CreateDirectory(Path.Combine(_root, "other")).FullName;
        File.WriteAllText(Path.Combine(other, "work.txt"), "work");
        var removed = Directory.CreateDirectory(Path.Combine(_root, "removed", "inside")).Parent!.FullName;
        Directory.CreateSymbolicLink(Path.Combine(removed, "inside", "link"), other);

        GitWorktrees.Delete(removed, TestContext.Current.CancellationToken);

        Assert.False(Directory.Exists(removed));
        Assert.Equal("work", File.ReadAllText(Path.Combine(other, "work.txt")));
    }

    [Fact]
    public async Task Remove_SecondTab_KeepsOnlyOneSetOfSideFiles()
    {
        var client = Path.Combine(_repository, "Client");
        var first = await CreateAsync();
        var second = (await _worktrees.CreateAsync(client, TestContext.Current.CancellationToken))!.Value;
        await WriteAsync(Path.Combine(first, "Library", "cache"), "first");
        await WriteAsync(Path.Combine(second.Directory, "Library", "cache"), "second");

        await _worktrees.RemoveAsync(client, second.Folder, Loose, TestContext.Current.CancellationToken);
        await _worktrees.RemoveAsync(client, Path.GetDirectoryName(first)!, Loose, TestContext.Current.CancellationToken);
        var next = (await _worktrees.CreateAsync(client, TestContext.Current.CancellationToken))!.Value;
        var other = (await _worktrees.CreateAsync(client, TestContext.Current.CancellationToken))!.Value;
        _worktrees.EmptyRemoved(TestContext.Current.CancellationToken);

        Assert.Equal(second.Folder, next.Folder);
        Assert.Equal("second", await ReadAsync(Path.Combine(next.Directory, "Library", "cache")));
        Assert.False(Directory.Exists(Path.Combine(other.Directory, "Library")));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_root, "data", "worktrees", ".removed")));
    }

    [Fact]
    public async Task Restore_BranchIsGoneOrHasMoved_StillBringsTheWorkBack()
    {
        var client = Path.Combine(_repository, "Client");
        var copy = await CreateAsync();
        await WriteAsync(Path.Combine(copy, "new.txt"), "x");
        var work = (await _worktrees.SaveAsync(Path.GetDirectoryName(copy)!, Id, TestContext.Current.CancellationToken))!.Value;
        await _worktrees.RemoveAsync(client, Path.GetDirectoryName(copy)!, Loose, TestContext.Current.CancellationToken);
        await GitAsync(_repository, "branch", "-D", work.Branch);

        var back = (await _worktrees.RestoreAsync(client, Id, work.Branch, true, TestContext.Current.CancellationToken))!.Value;
        Assert.Equal("x", await ReadAsync(Path.Combine(back.Directory, "new.txt")));

        await _worktrees.SaveAsync(back.Folder, Id, TestContext.Current.CancellationToken);
        await _worktrees.RemoveAsync(client, back.Folder, Loose, TestContext.Current.CancellationToken);
        await WriteAsync(Path.Combine(_repository, "main.txt"), "m");
        await GitAsync(_repository, "add", ".");
        await GitAsync(_repository, "commit", "-qm", "main");
        await GitAsync(_repository, "branch", "-f", work.Branch, "HEAD");
        back = (await _worktrees.RestoreAsync(client, Id, work.Branch, true, TestContext.Current.CancellationToken))!.Value;

        Assert.Equal("x", await ReadAsync(Path.Combine(back.Directory, "new.txt")));
        Assert.True(File.Exists(Path.Combine(back.Folder, "main.txt")));
        Assert.Equal("?? new.txt", (await GitAsync(back.Directory, "status", "--porcelain", ".")).Replace("Client/", string.Empty));
    }

    [Fact]
    public async Task Save_CommitsOnNoBranch_GetsABranchForThem()
    {
        var copy = await CreateAsync();
        await GitAsync(copy, "checkout", "-q", "--detach");
        await WriteAsync(Path.Combine(copy, "new.txt"), "x");
        await GitAsync(copy, "add", ".");
        await GitAsync(copy, "commit", "-qm", "work");

        var work = (await _worktrees.SaveAsync(Path.GetDirectoryName(copy)!, Id, TestContext.Current.CancellationToken))!.Value;

        Assert.Equal("canopy/Client-1-1", work.Branch);
        Assert.True(work.HasCommits);
        Assert.Equal(await GitAsync(copy, "rev-parse", "HEAD"), await GitAsync(_repository, "rev-parse", work.Branch));
    }

    [Theory]
    [InlineData("merge")]
    [InlineData("repository")]
    public async Task Save_WorkThatGitCannotRecord_IsRefused(string kind)
    {
        var copy = await CreateAsync();

        if (kind == "merge")
        {
            await WriteAsync(Path.Combine(_repository, "main.txt"), "m");
            await GitAsync(_repository, "add", ".");
            await GitAsync(_repository, "commit", "-qm", "main");
            await WriteAsync(Path.Combine(copy, "own.txt"), "o");
            await GitAsync(copy, "add", ".");
            await GitAsync(copy, "commit", "-qm", "own");
            await GitAsync(copy, "merge", "-q", "--no-commit", await GitAsync(_repository, "rev-parse", "HEAD"));
        }
        else
        {
            var inner = Directory.CreateDirectory(Path.Combine(copy, "Inner")).FullName;
            await GitAsync(inner, "init", "-q");
            await WriteAsync(Path.Combine(inner, "a.txt"), "x");
            await GitAsync(inner, "add", ".");
            await GitAsync(inner, "commit", "-qm", "inner");
        }

        Assert.Null(await _worktrees.SaveAsync(Path.GetDirectoryName(copy)!, Id, TestContext.Current.CancellationToken));
        Assert.True(Directory.Exists(copy));
    }

    [Fact]
    public async Task SaveAndRemove_TheUsersOwnFolders_AreRefused()
    {
        await CreateAsync();
        var own = Path.Combine(_root, "own");
        await GitAsync(_repository, "worktree", "add", "-q", own);

        foreach (var folder in (string[])[_repository, own])
        {
            Assert.Null(await _worktrees.SaveAsync(folder, Id, TestContext.Current.CancellationToken));
            Assert.False(await _worktrees.RemoveAsync(_repository, folder, Loose, TestContext.Current.CancellationToken));
            Assert.True(Directory.Exists(folder));
        }
    }

    [Fact]
    public async Task DeleteBranch_BranchTheUserNamed_Stays()
    {
        var copy = await CreateAsync();
        var top = Path.GetDirectoryName(copy)!;
        await GitAsync(_repository, "branch", "feature");
        await _worktrees.SaveAsync(top, Id, TestContext.Current.CancellationToken);
        await _worktrees.RemoveAsync(_repository, top, Loose, TestContext.Current.CancellationToken);

        await _worktrees.DeleteBranchAsync(_repository, Id, "feature", TestContext.Current.CancellationToken);
        await _worktrees.DeleteBranchAsync(_repository, Id, "canopy/Client-1", TestContext.Current.CancellationToken);

        Assert.NotEmpty(await GitAsync(_repository, "branch", "--list", "feature"));
        Assert.Empty(await GitAsync(_repository, "branch", "--list", "canopy/*"));
        Assert.Empty(await GitAsync(_repository, "for-each-ref", "refs/canopy/"));
    }

    private static async Task WriteAsync(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
    }

    private static Task<string> ReadAsync(string path)
    {
        return File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
    }
}
