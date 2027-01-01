using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using GroveGames.Canopy.Host.Engines.Html;

namespace GroveGames.Canopy.Host.Tests.Engines.Html;

public sealed class BrowserProgramTests : IDisposable
{
    private sealed class TestHandler : HttpMessageHandler
    {
        private readonly byte[] _content;
        private int _requests;

        public int Requests => _requests;

        public TestHandler(byte[] content)
        {
            _content = content;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(_content) });
        }
    }

    private readonly string _directory;
    private readonly TestHandler _handler;
    private readonly BrowserProgram _program;
    private readonly string _hash;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public BrowserProgramTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        var archive = CreateArchive();
        _hash = Convert.ToHexString(SHA256.HashData(archive));
        _handler = new TestHandler(archive);
        _program = new BrowserProgram(_directory, new HttpClient(_handler), TimeProvider.System);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private static byte[] CreateArchive()
    {
        using var content = new MemoryStream();

        using (var archive = new ZipArchive(content, ZipArchiveMode.Create))
        {
            Write(archive, "electron.exe", string.Empty);
            Write(archive, "electron", string.Empty);
            Write(archive, "Electron.app/Contents/MacOS/Electron", "#!/bin/sh\nexit 0\n");
            Write(archive, "Electron.app/Contents/Info.plist", "<plist version=\"1.0\"><dict/></plist>");
        }

        return content.ToArray();
    }

    private static void Write(ZipArchive archive, string name, string text)
    {
        var entry = archive.CreateEntry(name);
        entry.ExternalAttributes = Convert.ToInt32("100755", 8) << 16;
        using var writer = new StreamWriter(entry.Open());
        writer.Write(text);
    }

    [Fact]
    public async Task Add_Twice_DownloadsOnceAndRemovesTheOldOne()
    {
        Assert.Null(_program.Find());
        Directory.CreateDirectory(Path.Combine(_directory, "1.0.0"));
        var release = new BrowserRelease("test", _hash, 1);

        var programs = await Task.WhenAll(_program.AddAsync(release, Token), _program.AddAsync(release, Token));

        Assert.Equal(programs[0], programs[1]);
        Assert.Equal(programs[0], _program.Find());
        Assert.Equal(1, _handler.Requests);
        Assert.Equal([Path.Combine(_directory, ".lock"), Path.Combine(_directory, BrowserRelease.Version)], Directory.EnumerateFileSystemEntries(_directory).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Add_FromSeveralAppsAtOnce_DownloadsOnce()
    {
        var release = new BrowserRelease("test", _hash, 1);
        var apps = Enumerable.Range(0, 4).Select(_ => new BrowserProgram(_directory, new HttpClient(_handler), TimeProvider.System));

        var programs = await Task.WhenAll(apps.Select(app => Task.Run(() => app.AddAsync(release, Token), Token)));

        Assert.Equal(_program.Find(), Assert.Single(programs.Distinct()));
        Assert.Equal(1, _handler.Requests);
    }

    [Fact]
    public async Task Add_FileThatIsNotTheExpectedOne_KeepsNothing()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _program.AddAsync(new BrowserRelease("test", new string('0', 64), 1), Token));

        Assert.Null(_program.Find());
        Assert.Equal([Path.Combine(_directory, ".lock")], Directory.EnumerateFileSystemEntries(_directory));
    }
}
