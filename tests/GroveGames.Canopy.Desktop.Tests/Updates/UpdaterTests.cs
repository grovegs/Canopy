using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using GroveGames.Canopy.App;
using GroveGames.Canopy.Desktop.Updates;

namespace GroveGames.Canopy.Desktop.Tests.Updates;

public sealed class UpdaterTests
{
    private static readonly byte[] s_file = [1, 2, 3, 4];

    private sealed class TestHandler : HttpMessageHandler
    {
        private readonly string _releases;

        public TestHandler(string releases)
        {
            _releases = releases;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpContent content = request.RequestUri == ReleaseFeed.Address ? new StringContent(_releases) : new ByteArrayContent(s_file);
            return Task.FromResult(new HttpResponseMessage(_releases.Length > 0 ? HttpStatusCode.OK : HttpStatusCode.NotFound) { Content = content });
        }
    }

    private sealed class TestInstaller : IUpdateInstaller
    {
        private readonly List<string> _calls;

        public string FileEnding => "-test.zip";
        public List<string> Calls => _calls;

        public TestInstaller()
        {
            _calls = [];
        }

        public Task PrepareAsync(string file, CancellationToken cancellationToken)
        {
            _calls.Add($"prepare {Path.GetFileName(file)} {File.ReadAllBytes(file).Length}");
            return Task.CompletedTask;
        }

        public void Install()
        {
            _calls.Add("install");
        }

        public void CleanUp()
        {
            _calls.Add("clean");
        }
    }

    private static string Describe(string version, string hash, string draft = "false")
    {
        return $$"""{"tag_name":"v{{version}}","draft":{{draft}},"prerelease":true,"html_url":"https://github.com/grovegs/Canopy/releases/tag/v{{version}}","assets":[{"name":"SHA256SUMS.txt","digest":null,"browser_download_url":"https://github.com/sums"},{"name":"Canopy-{{version}}-test.zip","digest":"sha256:{{hash}}","browser_download_url":"https://github.com/Canopy-{{version}}-test.zip"}]}""";
    }

    private static async Task RunAsync(string releases, string version, IUpdateInstaller? installer, Func<Updater, Task> test)
    {
        var directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        AppVersion.TryParse(version, out var current);

        await using (var updater = new Updater(directory, current, new HttpClient(new TestHandler(releases)), installer, TimeProvider.System))
        {
            updater.Start();
            await test(updater);
        }

        Directory.Delete(directory, recursive: true);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), "Timed out.");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Start_SeveralReleases_FindsTheNewestOfItsKind()
    {
        var releases = $"[{Describe("0.6.0", "00")},{Describe("0.5.0-dev", "00")},{Describe("0.7.0-dev", "00", "true")},{Describe("0.5.1-dev", "00")},{Describe("0.4.0-dev", "00")}]";

        await RunAsync(releases, "0.4.0-dev", new TestInstaller(), async updater =>
        {
            await WaitForAsync(() => updater.Status == UpdateStatus.Available);

            Assert.Equal("0.5.1-dev", updater.Release!.Version.ToString());
            Assert.Equal("https://github.com/Canopy-0.5.1-dev-test.zip", updater.Release.File!.ToString());
        });
    }

    [Theory]
    [InlineData("0.4.0-dev", "0.4.0-dev")]
    [InlineData("0.5.0", "0.4.0-dev")]
    [InlineData("0.5.0", "0.0.0")]
    public async Task Start_NothingNewer_StaysQuiet(string published, string current)
    {
        await RunAsync($"[{Describe(published, "00")}]", current, new TestInstaller(), async updater =>
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);

            Assert.Equal(UpdateStatus.None, updater.Status);
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[{}]")]
    [InlineData("<html>")]
    public async Task Start_BadAnswer_StaysQuiet(string answer)
    {
        await RunAsync(answer, "0.4.0", new TestInstaller(), async updater =>
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);

            Assert.Equal(UpdateStatus.None, updater.Status);
        });
    }

    [Theory]
    [InlineData("<html>", nameof(UpdateCheck.NoAnswer))]
    [InlineData("[]", nameof(UpdateCheck.NothingNewer))]
    public async Task CheckNowAsync_NothingFound_TellsAnAnswerFromNone(string answer, string expected)
    {
        await RunAsync(answer, "0.4.0", new TestInstaller(), async updater =>
        {
            Assert.Equal(expected, (await updater.CheckNowAsync()).ToString());
        });
    }

    [Fact]
    public async Task CheckNowAsync_NewerRelease_IsFound()
    {
        await RunAsync($"[{Describe("0.5.0", "00")}]", "0.4.0", new TestInstaller(), async updater =>
        {
            Assert.Equal(UpdateCheck.Found, await updater.CheckNowAsync());
            Assert.Equal(UpdateStatus.Available, updater.Status);
        });
    }

    [Fact]
    public async Task DownloadAsync_PublishedFile_IsPreparedAndThenInstalled()
    {
        var installer = new TestInstaller();

        await RunAsync($"[{Describe("0.5.0", Convert.ToHexString(SHA256.HashData(s_file)))}]", "0.4.0", installer, async updater =>
        {
            await WaitForAsync(() => updater.Status == UpdateStatus.Available);

            await updater.DownloadAsync();
            updater.Install();

            Assert.Equal(100, updater.Percent);
            Assert.Equal(["clean", "prepare Canopy-0.5.0-test.zip 4", "install"], installer.Calls);
        });
    }

    [Fact]
    public async Task DownloadAsync_AnotherFile_FailsAndInstallsNothing()
    {
        var installer = new TestInstaller();

        await RunAsync($"[{Describe("0.5.0", new string('0', 64))}]", "0.4.0", installer, async updater =>
        {
            await WaitForAsync(() => updater.Status == UpdateStatus.Available);

            await updater.DownloadAsync();
            updater.Install();

            Assert.Equal(UpdateStatus.Failed, updater.Status);
            Assert.Equal(["clean"], installer.Calls);
        });
    }

    [Fact]
    public async Task Start_NoInstaller_OnlyTellsWhereItIs()
    {
        await RunAsync($"[{Describe("0.5.0", "00")}]", "0.4.0", null, async updater =>
        {
            await WaitForAsync(() => updater.Status == UpdateStatus.Available);
            await updater.DownloadAsync();

            Assert.Null(updater.Release!.File);
            Assert.Equal(UpdateStatus.Available, updater.Status);
        });
    }
}
