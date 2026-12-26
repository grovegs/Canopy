using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Host.Tests.Projects;

public sealed class ProjectTests
{
    // The Unity package has to find the same key, so it may not change by accident.
    [Fact]
    public void CreateKey_KnownPath_IsTheStartOfItsSha256()
    {
        Assert.Equal("da4f92612a13c00c", Project.CreateKey("/Users/tanrıkulu/Game"));
    }

    [Fact]
    public void Constructor_LinkToAFolder_IsTheSameProject()
    {
        var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "Game")).FullName;
        var link = Path.Combine(root, "Link");
        Directory.CreateSymbolicLink(link, folder);

        var project = new Project(folder + "/", root);
        var linked = new Project(link, root);

        Directory.Delete(root, recursive: true);
        Assert.Equal(project.Key, linked.Key);
        Assert.Equal("Game", linked.Name);
        Assert.StartsWith(Path.Combine(root, "projects", project.Key), project.SocketPath);
    }

    [Fact]
    public void Constructor_InsideAWorktree_IsNamedAfterTheCopy()
    {
        var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "worktrees", "Game-2", "Client")).FullName;

        var project = new Project(folder, root);

        Directory.Delete(root, recursive: true);
        Assert.Equal("Game-2", project.Name);
    }
}
