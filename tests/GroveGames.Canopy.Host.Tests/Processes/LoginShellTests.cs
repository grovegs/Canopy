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
        Assert.Equal("/bin/sh", LoginShell.Find("sh", "/nonexistent:/bin:/usr/bin"));
        Assert.Null(LoginShell.Find("no-such-program", "/bin"));
    }

    [Fact]
    public async Task GetPathAsync_ThisMachine_ContainsTheSystemTools()
    {
        var path = await LoginShell.GetPathAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(LoginShell.Find("sh", path));
    }
}
