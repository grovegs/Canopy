using System.Diagnostics;
using System.Globalization;
using GroveGames.Canopy.Host.Engines.Godot;
using GroveGames.Canopy.Host.Engines.Html;
using GroveGames.Canopy.Host.Processes;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Tests.Workspaces;

public sealed class LocalWorkspacesTests
{
    [Theory]
    [InlineData("index.html", true)]
    [InlineData("project.godot", false)]
    [InlineData("other.txt", true)]
    public async Task OpenAsync_EngineThatCanShareItsPicture_GetsALink(string file, bool isLinked)
    {
        var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        var game = Directory.CreateDirectory(Path.Combine(root, "Game")).FullName;
        await File.WriteAllTextAsync(Path.Combine(game, file), string.Empty, TestContext.Current.CancellationToken);
        var links = 0;

        await using (var workspaces = new LocalWorkspaces([], [new HtmlEngine(root, TimeProvider.System), new GodotEngine(root, null, TimeProvider.System)], _ => { links++; return null; }, root, TimeProvider.System))
        {
            await workspaces.OpenAsync(game);
        }

        Assert.Equal(isLinked ? 1 : 0, links);
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public async Task OpenAsync_ProjectWithGit_GetsAFreshTabEachTime()
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();
        await File.WriteAllTextAsync(Path.Combine(game, "a.txt"), "changed", TestContext.Current.CancellationToken);

        await using var workspaces = folder.Open();
        await workspaces.OpenAsync(game);
        await workspaces.OpenAsync(game);

        Assert.Equal(2, workspaces.All.Count);
        Assert.All(workspaces.All, workspace => Assert.Equal("Game", workspace.Info.Name));
        Assert.NotEqual(workspaces.All[0].Info.Directory, workspaces.All[1].Info.Directory);
        Assert.NotEqual(workspaces.All[0].Info.Id, workspaces.All[1].Info.Id);
        Assert.Equal("a", await File.ReadAllTextAsync(Path.Combine(workspaces.All[0].Info.Directory, "a.txt"), TestContext.Current.CancellationToken));
        Assert.Equal("1 changed file in the project folder is not committed, so this tab starts without it.", Assert.Single(workspaces.All[0].Messages).Text);
        Assert.Equal(game, Assert.Single(workspaces.Recent).Directory);
    }

    [Fact]
    public async Task OpenAsync_ProjectWithoutGit_StaysInItsFolderInOneTab()
    {
        using var folder = new TestFolder();
        var game = Directory.CreateDirectory(Path.Combine(folder.Root, "Game")).FullName;

        await using var workspaces = folder.Open();
        var first = await workspaces.OpenAsync(game);
        var second = await workspaces.OpenAsync(game);

        Assert.Equal(game, Assert.Single(workspaces.All).Info.Directory);
        Assert.Empty(workspaces.All[0].Info.TabId);
        Assert.Equal(WorkspaceOpenStatus.AlreadyOpen, second.Status);
        Assert.Equal(first.Id, second.Id);
        Assert.Contains("this project has none", second.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CloseAndReopen_TabWithWork_BringsBackWorkAndChat()
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();
        string id;

        await using (var workspaces = folder.Open())
        {
            await workspaces.OpenAsync(game);
            var tab = workspaces.All[0];
            id = tab.Info.TabId;
            tab.Rename("Fix the jump");
            await File.WriteAllTextAsync(Path.Combine(tab.Info.Directory, "new.txt"), "work", TestContext.Current.CancellationToken);

            Assert.True(await workspaces.CloseAsync(tab));
        }

        Assert.Empty(Directory.GetDirectories(folder.Worktrees, "Game-*"));

        await using (var workspaces = folder.Open())
        {
            var recent = Assert.Single(Assert.Single(workspaces.Recent).Tabs);
            Assert.Equal("Fix the jump", recent.Title);
            Assert.True(recent.CanDelete);
            Assert.False(recent.IsKept);
            Assert.StartsWith("1 changed file and this chat will be deleted.", await workspaces.DescribeWorkAsync(id));

            Assert.Equal(WorkspaceOpenStatus.Opened, (await workspaces.ReopenAsync(id)).Status);

            var tab = Assert.Single(workspaces.All);
            Assert.Equal("Fix the jump", tab.State.Title);
            Assert.Equal("work", await File.ReadAllTextAsync(Path.Combine(tab.Info.Directory, "new.txt"), TestContext.Current.CancellationToken));
            Assert.Empty(Assert.Single(workspaces.Recent).Tabs);
            Assert.Equal(WorkspaceOpenStatus.AlreadyOpen, (await workspaces.ReopenAsync(id)).Status);
        }
    }

    [Fact]
    public async Task ReopenAsync_WhileAnotherTabIsPutAway_NeverLosesTheOpenFolder()
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();
        string directory;

        await using (var workspaces = folder.Open())
        {
            await workspaces.OpenAsync(game);
            await workspaces.OpenAsync(game);
            var (first, second) = (workspaces.All[0], workspaces.All[1]);
            second.Rename("Fix the jump");
            await File.WriteAllTextAsync(Path.Combine(second.Info.Directory, "new.txt"), "work", TestContext.Current.CancellationToken);

            await workspaces.CloseAsync(first);
            await workspaces.CloseAsync(second);
            await workspaces.ReopenAsync(second.Info.TabId);
            directory = Assert.Single(workspaces.All).Info.Directory;
        }

        Assert.Equal("work", await File.ReadAllTextAsync(Path.Combine(directory, "new.txt"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RemoveFromListAsync_FinishedProject_FreesItsSideFilesAndKeepsTheWork()
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();
        await File.WriteAllTextAsync(Path.Combine(game, ".git", "info", "exclude"), "Library/\n", TestContext.Current.CancellationToken);
        var kept = Path.Combine(folder.Root, "data", "worktrees", ".kept");
        await using var workspaces = folder.Open();
        await workspaces.OpenAsync(game);
        var tab = workspaces.All[0];
        tab.Rename("Fix the jump");
        await File.WriteAllTextAsync(Path.Combine(tab.Info.Directory, "new.txt"), "work", TestContext.Current.CancellationToken);
        Directory.CreateDirectory(Path.Combine(tab.Info.Directory, "Library"));
        await File.WriteAllTextAsync(Path.Combine(tab.Info.Directory, "Library", "cache"), "cache", TestContext.Current.CancellationToken);

        Assert.True(Assert.Single(workspaces.Recent).IsOpen);
        Assert.False(await workspaces.RemoveFromListAsync(game));

        await workspaces.CloseAsync(tab);
        Assert.False(Assert.Single(workspaces.Recent).IsOpen);
        Assert.True(await workspaces.RemoveFromListAsync(game));
        Assert.Empty(workspaces.Recent);
        Assert.Empty(Directory.GetDirectories(kept));
        Assert.True(File.Exists(Path.Combine(game, "a.txt")));

        await workspaces.OpenAsync(game);
        await workspaces.ReopenAsync(Assert.Single(Assert.Single(workspaces.Recent).Tabs).Id);
        Assert.Equal("work", await File.ReadAllTextAsync(Path.Combine(workspaces.All[1].Info.Directory, "new.txt"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Restore_ProjectWhoseFolderIsGone_FreesItsSideFiles()
    {
        using var folder = new TestFolder();
        var kept = Path.Combine(folder.Root, "data", "worktrees", ".kept");
        Directory.CreateDirectory(Path.Combine(kept, "0123456789abcdef", "Game-1", "Library"));

        await using (var workspaces = folder.Open())
        {
            await workspaces.RemoveFromListAsync("/nothing");
        }

        Assert.Empty(Directory.GetDirectories(kept));
    }

    [Fact]
    public async Task DisposeAsync_WhileRemovedFilesAreDeleted_LeavesTheRestForTheNextStart()
    {
        using var folder = new TestFolder();
        var removed = Path.Combine(folder.Root, "data", "worktrees", ".removed", "one.done");

        for (var i = 0; i < 2000; i++)
        {
            var file = Path.Combine(removed, (i / 100).ToString(CultureInfo.InvariantCulture), i.ToString(CultureInfo.InvariantCulture));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, string.Empty, TestContext.Current.CancellationToken);
        }

        await using (var workspaces = folder.Open())
        {
            await workspaces.RemoveFromListAsync("/nothing");
        }

        var left = Count();
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(left, Count());

        int Count()
        {
            return Directory.Exists(removed) ? Directory.GetFileSystemEntries(removed, "*", SearchOption.AllDirectories).Length : 0;
        }
    }

    [Fact]
    public async Task CloseAsync_TabWithNothingInIt_LeavesNothing()
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();

        await using (var workspaces = folder.Open())
        {
            await workspaces.OpenAsync(game);
            await workspaces.CloseAsync(workspaces.All[0]);
        }

        await using (var workspaces = folder.Open())
        {
            Assert.Empty(Assert.Single(workspaces.Recent).Tabs);
        }

        Assert.Empty(await folder.GitAsync(game, "for-each-ref", "refs/canopy/", "refs/heads/canopy/"));
        Assert.Single((await folder.GitAsync(game, "worktree", "list")).Split('\n'));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsync_TabWithWork_RemovesAllOfItButNotTheProject(bool isOpen)
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();

        await using (var workspaces = folder.Open())
        {
            await workspaces.OpenAsync(game);
            var tab = workspaces.All[0];
            tab.Rename("Idea");
            await File.WriteAllTextAsync(Path.Combine(tab.Info.Directory, "new.txt"), "work", TestContext.Current.CancellationToken);

            if (!isOpen)
            {
                await workspaces.CloseAsync(tab);
            }

            Assert.True(await workspaces.DeleteAsync(tab.Info.TabId));
            Assert.Empty(workspaces.All);
            Assert.Empty(Assert.Single(workspaces.Recent).Tabs);
        }

        Assert.Empty(await folder.GitAsync(game, "for-each-ref", "refs/canopy/", "refs/heads/canopy/"));
        Assert.Empty(Directory.GetDirectories(folder.Worktrees, "Game-*"));
        Assert.Empty(Directory.GetDirectories(Path.Combine(folder.Data, "tabs")));
        Assert.Equal("a", await File.ReadAllTextAsync(Path.Combine(game, "a.txt"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Restore_TabThatWasOpen_IsBackInTheSameFolder()
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();
        string directory;

        await using (var workspaces = folder.Open())
        {
            await workspaces.OpenAsync(game);
            directory = workspaces.All[0].Info.Directory;
            await File.WriteAllTextAsync(Path.Combine(directory, "new.txt"), "work", TestContext.Current.CancellationToken);
        }

        await using (var workspaces = folder.Open())
        {
            Assert.Equal(directory, Assert.Single(workspaces.All).Info.Directory);
            Assert.Equal("Game", workspaces.All[0].Info.Name);
            Assert.True(File.Exists(Path.Combine(directory, "new.txt")));
        }
    }

    [Fact]
    public async Task Restore_FolderOfNoTab_IsSavedAndRemoved()
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();
        string id;

        await using (var workspaces = folder.Open())
        {
            await workspaces.OpenAsync(game);
            id = workspaces.All[0].Info.TabId;
            await File.WriteAllTextAsync(Path.Combine(workspaces.All[0].Info.Directory, "new.txt"), "work", TestContext.Current.CancellationToken);
        }

        File.Delete(Path.Combine(folder.Data, "tabs.json"));
        await using (folder.Open())
        {
        }

        Assert.Empty(Directory.GetDirectories(folder.Worktrees, "Game-*"));

        await using (var workspaces = folder.Open())
        {
            await workspaces.ReopenAsync(id);
            Assert.True(File.Exists(Path.Combine(Assert.Single(workspaces.All).Info.Directory, "new.txt")));
        }
    }

    [Fact]
    public async Task Restore_ProjectThatWasUsedBefore_ListsItsOldChat()
    {
        using var folder = new TestFolder();
        var game = await folder.CreateGameAsync();
        var project = new Project(game, folder.Data);
        new ChatLog(project.ChatPath).Append(new ChatEntry(ChatEntryKind.User, "Old question"));
        new OpenTabsFile(folder.Data).Save(new OpenTabs([], [game], 0));

        await using var workspaces = folder.Open();
        var old = Assert.Single(Assert.Single(workspaces.Recent).Tabs);
        Assert.Equal("Old question", old.Title);
        Assert.False(old.CanDelete);
        Assert.False(await workspaces.DeleteAsync(old.Id));

        await workspaces.ReopenAsync(old.Id);

        Assert.Equal(game, Assert.Single(workspaces.All).Info.Directory);
        await workspaces.CloseAsync(workspaces.All[0]);
        Assert.True(File.Exists(Path.Combine(game, "a.txt")));
        Assert.Single(Assert.Single(workspaces.Recent).Tabs);
    }

    private sealed class TestFolder : IDisposable
    {
        private readonly string _root;

        public string Root => _root;
        public string Data => Path.Combine(_root, "data");
        public string Worktrees => Path.Combine(Data, "worktrees");

        public TestFolder()
        {
            _root = Project.Resolve(Directory.CreateTempSubdirectory("canopy-test-").FullName);
        }

        public LocalWorkspaces Open()
        {
            var workspaces = new LocalWorkspaces([], [], static _ => null, Data, TimeProvider.System);
            workspaces.Restore(null);
            return workspaces;
        }

        public async Task<string> CreateGameAsync()
        {
            var game = Directory.CreateDirectory(Path.Combine(_root, "Game")).FullName;
            await File.WriteAllTextAsync(Path.Combine(game, "a.txt"), "a", TestContext.Current.CancellationToken);
            await GitAsync(game, "init", "-q");
            await GitAsync(game, "add", ".");
            await GitAsync(game, "commit", "-qm", "first");
            return game;
        }

        public async Task<string> GitAsync(string directory, params string[] arguments)
        {
            var result = await CommandRunner.RunAsync(new ProcessStartInfo("git", ["-C", directory, "-c", "user.name=t", "-c", "user.email=t@example.com", .. arguments]), TestContext.Current.CancellationToken);
            Assert.Equal(0, result.ExitCode);
            return result.Output.Trim();
        }

        public void Dispose()
        {
            foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_root, recursive: true);
        }
    }
}
