using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Engines.Html;

namespace GroveGames.Canopy.Host.Tests.Engines.Html;

public sealed class BrowserCopiesTests : IDisposable
{
    private readonly string _root;
    private readonly string _copies;
    private readonly string _app;
    private readonly string _program;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public BrowserCopiesTests()
    {
        _root = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _copies = Path.Combine(_root, "browsers");
        _app = Path.Combine(_root, "Test Browser.app");
        _program = Path.Combine(_app, "Contents", "MacOS", "Test Browser");
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private void Install(string version, int exitCode)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_program)!);
        File.WriteAllText(_program, $"#!/bin/sh\necho {version}\nexit {exitCode}\n");
        File.WriteAllText(Path.Combine(_app, "Contents", "Info.plist"), version);
        File.SetLastWriteTimeUtc(Path.Combine(_app, "Contents", "Info.plist"), DateTime.UnixEpoch.AddDays(int.Parse(version)));

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task PrepareAsync_SameBrowserTwice_KeepsOneCopy()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS takes a hidden browser for the one of the user.");
        Install("1", 0);
        var copies = new BrowserCopies(_copies, TimeProvider.System);

        var first = await copies.PrepareAsync(_program, Token);
        var second = await copies.PrepareAsync(_program, Token);

        Assert.StartsWith(_copies, first);
        Assert.EndsWith(Path.Combine("Test Browser.app", "Contents", "MacOS", "Test Browser"), first);
        Assert.Equal(first, second);
        Assert.Single(Directory.GetDirectories(_copies));
    }

    [Fact]
    public async Task PrepareAsync_UpdatedBrowser_ReplacesTheCopyAtTheNextStart()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS takes a hidden browser for the one of the user.");
        Install("1", 0);
        var old = await new BrowserCopies(_copies, TimeProvider.System).PrepareAsync(_program, Token);
        Install("2", 0);

        var updated = await new BrowserCopies(_copies, TimeProvider.System).PrepareAsync(_program, Token);

        Assert.NotEqual(old, updated);
        Assert.Contains("echo 2", await File.ReadAllTextAsync(updated, Token));
        Assert.Single(Directory.GetDirectories(_copies));
    }

    [Fact]
    public async Task PrepareAsync_CopyThatDoesNotStart_UsesTheBrowserItself()
    {
        Install("1", 1);

        var program = await new BrowserCopies(_copies, TimeProvider.System).PrepareAsync(_program, Token);

        Assert.Equal(_program, program);
    }

    [Fact]
    public async Task PrepareAsync_ProgramOutsideAnApp_UsesItAsItIs()
    {
        var program = await new BrowserCopies(_copies, TimeProvider.System).PrepareAsync("/usr/bin/chromium", Token);

        Assert.Equal("/usr/bin/chromium", program);
        Assert.False(Directory.Exists(_copies));
    }

    [Fact]
    public async Task OpenAsync_RealBrowser_RunsFromTheCopy()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && Browser.Find() is not null, "There is no browser on macOS.");
        var game = Path.Combine(_root, "Game");
        var data = Path.Combine(_root, "data");
        Directory.CreateDirectory(game);
        await File.WriteAllTextAsync(Path.Combine(game, "index.html"), "<body>", Token);
        var engine = new HtmlEngine(data, TimeProvider.System);

        var result = await engine.OpenAsync(game, string.Empty, Token);

        try
        {
            Assert.True(result.Status == EngineStatus.Open, result.Details);
            var name = Path.GetFileName(Browser.Find()!);
            var copies = Path.Combine(data, "browsers");
            Assert.Contains(System.Diagnostics.Process.GetProcessesByName(name), process => process.MainModule?.FileName.Contains(copies, StringComparison.Ordinal) == true);
        }
        finally
        {
            await engine.CloseAsync(game, string.Empty, CancellationToken.None);
        }
    }
}
