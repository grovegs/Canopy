using GroveGames.Canopy.Host.Processes;

namespace GroveGames.Canopy.Host.Tests.Processes;

public sealed class LoginShellTests
{
    [Fact]
    public void ReadPath_ProfilePrintsText_IgnoresIt()
    {
        Assert.Equal("/a:/b", LoginShell.ReadPath("Welcome!\n__canopy__/a:/b__canopy__\n"));
    }

    [Fact]
    public void ReadPath_NoMarker_ReturnsNull()
    {
        Assert.Null(LoginShell.ReadPath("command not found"));
    }

    [Fact]
    public void Find_SeveralDirectories_ReturnsTheFirstMatch()
    {
        var root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        var file = OperatingSystem.IsWindows() ? "tool.exe" : "tool";
        string[] folders = [Path.Combine(root, "none"), Path.Combine(root, "a"), Path.Combine(root, "b")];
        Directory.CreateDirectory(folders[1]);
        Directory.CreateDirectory(folders[2]);
        File.WriteAllText(Path.Combine(folders[1], file), string.Empty);
        File.WriteAllText(Path.Combine(folders[2], file), string.Empty);
        var path = string.Join(Path.PathSeparator, folders);

        Assert.Equal(Path.Combine(folders[1], file), LoginShell.Find("tool", path));
        Assert.Null(LoginShell.Find("no-such-program", path));
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void AddUserFolder_AnyPath_LooksThereFirst()
    {
        var folders = LoginShell.AddUserFolder("/a").Split(Path.PathSeparator);

        Assert.Equal([Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin"), "/a"], folders);
    }

    [Fact]
    public async Task GetPathAsync_ThisMachine_ContainsTheSystemTools()
    {
        var path = await LoginShell.GetPathAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(LoginShell.Find(OperatingSystem.IsWindows() ? "cmd" : "sh", path));
    }
}
