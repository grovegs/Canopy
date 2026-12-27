using GroveGames.Canopy.Host.Engines;

namespace GroveGames.Canopy.Host.Tests.Engines;

public sealed class GameLogTests : IDisposable
{
    private readonly string _directory;
    private readonly string _path;
    private readonly GameLog _log;

    public GameLogTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _path = Path.Combine(_directory, "engine.log");
        _log = new GameLog(_path);
        _log.Restart();
    }

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    private string[] Read()
    {
        _log.Dispose();
        return File.ReadAllLines(_path);
    }

    [Fact]
    public void Write_SameErrorEveryFrame_IsWrittenTenTimesWithItsDetails()
    {
        for (var i = 0; i < 1000; i++)
        {
            _log.Write("error: No enemy");
            _log.Write("   at enemy.js:3");
        }

        _log.Write("log: The end");

        string[] once = ["error: No enemy", "   at enemy.js:3"];
        Assert.Equal([.. Enumerable.Repeat(once, 10).SelectMany(static lines => lines), "Repeats, so it is left out from here on: error: No enemy", "log: The end"], Read());
    }

    [Fact]
    public void Write_AfterTheLimit_KeepsOnlyErrors()
    {
        for (var i = 0; i < 600; i++)
        {
            _log.Write("log", $"Frame {i}");
        }

        _log.Write("error", "No enemy");

        var lines = Read();
        Assert.Equal(502, lines.Length);
        Assert.Equal(["log: Frame 499", "From here on only errors.", "error: No enemy"], lines[^3..]);
    }

    [Fact]
    public void ReadErrors_MixedLog_IsEveryErrorOnceWithItsDetails()
    {
        _log.Write("log: Ready");
        _log.Write("   indented");

        for (var i = 0; i < 3; i++)
        {
            _log.Write("error: No enemy");
            _log.Write("   at enemy.js:3");
        }

        Assert.Equal("error: No enemy\n   at enemy.js:3", GameLog.ReadErrors(_path));
        Assert.Empty(GameLog.ReadErrors(_path + ".missing"));
    }

    [Fact]
    public void Restart_AfterRepeats_StartsOver()
    {
        for (var i = 0; i < 20; i++)
        {
            _log.Write("log: Ready");
        }

        _log.Restart();
        _log.Write("log: Ready");

        Assert.Equal(["log: Ready"], Read());
    }
}
