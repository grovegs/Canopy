using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using GroveGames.Canopy.Server.Tunnels;

namespace GroveGames.Canopy.Server.Tests.Tunnels;

public sealed class TunnelProgramTests : IDisposable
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
            _requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(_content) });
        }
    }

    private readonly string _directory;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public TunnelProgramTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private static string Hash(byte[] content)
    {
        return Convert.ToHexStringLower(SHA256.HashData(content));
    }

    private static byte[] Pack(string name, byte[] content)
    {
        using var packed = new MemoryStream();

        using (var zip = new GZipStream(packed, CompressionLevel.Fastest))
        using (var tar = new TarWriter(zip))
        {
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(content) });
        }

        return packed.ToArray();
    }

    [Fact]
    public async Task Get_ExpectedFile_IsDownloadedOnceAndCanRun()
    {
        var handler = new TestHandler([1, 2, 3]);
        using var http = new HttpClient(handler);
        var program = new TunnelProgram(_directory, new TunnelRelease("cloudflared-linux-amd64", Hash([1, 2, 3])), http, TimeProvider.System);

        var path = await program.GetAsync(Token);
        var again = await program.GetAsync(Token);

        Assert.Equal(path, again);
        Assert.Equal(1, handler.Requests);
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path, Token));
        Assert.True(OperatingSystem.IsWindows() || File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserExecute));
    }

    [Fact]
    public async Task Get_Archive_IsUnpacked()
    {
        var archive = Pack("cloudflared", [4, 5]);
        using var http = new HttpClient(new TestHandler(archive));

        var path = await new TunnelProgram(_directory, new TunnelRelease("cloudflared-darwin-arm64.tgz", Hash(archive)), http, TimeProvider.System).GetAsync(Token);

        Assert.Equal([4, 5], await File.ReadAllBytesAsync(path, Token));
        Assert.Equal([path], Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task Get_AnotherFile_IsThrownAway()
    {
        using var http = new HttpClient(new TestHandler([9]));
        var program = new TunnelProgram(_directory, new TunnelRelease("cloudflared-linux-amd64", Hash([1])), http, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidDataException>(() => program.GetAsync(Token));

        Assert.Empty(Directory.GetFiles(_directory));
    }
}
