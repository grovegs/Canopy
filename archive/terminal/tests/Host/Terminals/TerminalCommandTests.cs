using GroveGames.Canopy.Host.Terminals;

namespace GroveGames.Canopy.Host.Tests.Terminals;

public sealed class TerminalCommandTests
{
    [Fact]
    public void Constructor_EmptyFileName_Throws()
    {
        Assert.Throws<ArgumentException>(() => new TerminalCommand("", [], "/"));
    }

    [Fact]
    public void Constructor_DefaultArguments_BecomeEmpty()
    {
        var command = new TerminalCommand("claude", default, "/");

        Assert.Empty(command.Arguments);
    }

    [Fact]
    public void CreateLoginShell_AnyDirectory_StartsALoginShellThere()
    {
        var command = TerminalCommand.CreateLoginShell("/tmp");

        Assert.NotEmpty(command.FileName);
        Assert.Equal(["-l"], command.Arguments);
        Assert.Equal("/tmp", command.WorkingDirectory);
    }
}
