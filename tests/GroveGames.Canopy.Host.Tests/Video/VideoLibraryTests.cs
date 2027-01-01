using System.Net;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Tests.Video;

public sealed class VideoLibraryTests : IDisposable
{
    private sealed class TestHandler : HttpMessageHandler
    {
        private int _requests;

        public int Requests => _requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });
        }
    }

    private static readonly OpenH264Release s_release = new("library.so", "00");

    private readonly string _directory;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public VideoLibraryTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Get_NotTheExpectedFile_ThrowsAndKeepsNothing()
    {
        using var http = new HttpClient(new TestHandler());

        await Assert.ThrowsAsync<InvalidDataException>(() => OpenH264Program.GetAsync(_directory, s_release, http, TimeProvider.System, Token));

        Assert.Empty(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task Get_AlreadyThere_DoesNotAskForIt()
    {
        var path = Path.Combine(_directory, s_release.File);
        await File.WriteAllBytesAsync(path, [1], Token);
        using var handler = new TestHandler();
        using var http = new HttpClient(handler);

        Assert.Equal(path, await OpenH264Program.GetAsync(_directory, s_release, http, TimeProvider.System, Token));
        Assert.Equal(0, handler.Requests);
    }

    [Fact]
    public void FindForThisComputer_KnownSystem_IsAFileOfCisco()
    {
        if (OpenH264Release.FindForThisComputer() is { } release)
        {
            Assert.Equal("ciscobinary.openh264.org", release.Address.Host);
            Assert.Equal(64, release.Hash.Length);
        }
    }
}
