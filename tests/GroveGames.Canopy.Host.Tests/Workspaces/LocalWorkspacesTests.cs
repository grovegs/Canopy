using GroveGames.Canopy.Host.Engines.Godot;
using GroveGames.Canopy.Host.Engines.Html;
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
}
