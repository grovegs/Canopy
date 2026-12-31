using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Server.Tunnels;

namespace GroveGames.Canopy.Server.Tests.Tunnels;

public sealed class TunnelTests : IAsyncLifetime
{
    private sealed class TestTimeProvider : TimeProvider
    {
        private long _elapsed;

        public override long GetTimestamp()
        {
            return System.GetTimestamp() + Interlocked.Read(ref _elapsed);
        }

        public void Advance(TimeSpan time)
        {
            Interlocked.Add(ref _elapsed, (long)(time.TotalSeconds * TimestampFrequency));
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            return System.CreateTimer(callback, state, TimeSpan.FromMilliseconds(5), period);
        }
    }

    private sealed class TestHandler : HttpMessageHandler
    {
        private volatile string _host;
        private volatile bool _isConnected;
        private volatile bool _isOnline;

        public TestHandler()
        {
            _host = "some-words-here.trycloudflare.com";
            _isConnected = true;
            _isOnline = true;
        }

        public void Set(string host, bool isConnected, bool isOnline)
        {
            _host = host;
            _isOnline = isOnline;
            _isConnected = isConnected;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var address = request.RequestUri!;

            if (address.Host != "127.0.0.1")
            {
                return _isOnline ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)) : throw new HttpRequestException("Offline.");
            }

            var isReady = address.AbsolutePath == "/ready";
            var text = isReady ? $"{{\"status\":200,\"readyConnections\":{(_isConnected ? 1 : 0)}}}" : $"{{\"hostname\":\"{_host}\"}}";
            return Task.FromResult(new HttpResponseMessage(isReady && !_isConnected ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK) { Content = new StringContent(text) });
        }
    }

    private readonly string _directory;
    private readonly string _program;
    private readonly TestTimeProvider _time;
    private readonly TestHandler _handler;
    private int _downloads;

    private string StatePath => Path.Combine(_directory, "remote", "tunnel", "running");

    public TunnelTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _program = Path.Combine(_directory, "program");
        _time = new TestTimeProvider();
        _handler = new TestHandler();
    }

    public async ValueTask InitializeAsync()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The program is a shell script.");
        await File.WriteAllTextAsync(_program, "#!/bin/sh\necho \"$@\" > \"$0.arguments\"\nexec sleep 300\n");

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await using (var tunnel = Create())
        {
            await tunnel.StopAsync();
        }

        Directory.Delete(_directory, recursive: true);
    }

    private Tunnel Create()
    {
        return new Tunnel(_directory, new HttpClient(_handler, disposeHandler: false), GetProgramAsync, _time);
    }

    private Task<string> GetProgramAsync(CancellationToken cancellationToken)
    {
        _downloads++;
        return Task.FromResult(_program);
    }

    private int ReadProcess()
    {
        return int.Parse(File.ReadAllText(StatePath).Split(' ')[0]);
    }

    private static int FindFreePort()
    {
        while (true)
        {
            var port = Random.Shared.Next(20000, 30000);

            try
            {
                using var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                return port;
            }
            catch (SocketException)
            {
            }
        }
    }

    private static async Task ServeAsync(RemoteConnection connection)
    {
        while (!(await connection.ReceiveAsync(CancellationToken.None)).IsEmpty)
        {
        }
    }

    private static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), "Timed out.");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    private Task WaitForAsync(Func<bool> condition, TimeSpan step)
    {
        return WaitForAsync(() =>
        {
            _time.Advance(step);
            return condition();
        });
    }

    [Fact]
    public async Task Start_Connected_HasAnAddressAndLeadsToThePort()
    {
        await using var tunnel = Create();

        tunnel.Start(47810);
        Assert.Equal(TunnelStatus.Starting, tunnel.Status);
        await WaitForAsync(() => tunnel.Status == TunnelStatus.Ready);

        Assert.Equal(new Uri("wss://some-words-here.trycloudflare.com/"), tunnel.Address);
        await WaitForAsync(() => File.Exists(_program + ".arguments") && File.ReadAllText(_program + ".arguments").Contains("--url http://localhost:47810\n"));
    }

    [Fact]
    public async Task Dispose_EndsTheProgram()
    {
        var tunnel = Create();
        tunnel.Start(47810);
        await WaitForAsync(() => tunnel.Status == TunnelStatus.Ready);
        var process = ReadProcess();

        await tunnel.DisposeAsync();

        await WaitForAsync(() => !IsRunning(process));
        Assert.False(File.Exists(StatePath));
    }

    [Fact]
    public async Task Dispose_NeverStarted_LeavesTheTunnelOfAnotherCanopyAlone()
    {
        await using var tunnel = Create();
        tunnel.Start(47810);
        await WaitForAsync(() => tunnel.Status == TunnelStatus.Ready);

        await Create().DisposeAsync();

        Assert.True(IsRunning(ReadProcess()));
    }

    [Fact]
    public async Task LeaveOpen_ThenAnotherCanopy_GoesOnWithTheSameTunnel()
    {
        var first = Create();
        first.Start(47810);
        await WaitForAsync(() => first.Status == TunnelStatus.Ready);
        var process = ReadProcess();
        first.LeaveOpen();
        await first.DisposeAsync();
        Assert.True(IsRunning(process));

        await using var second = Create();
        second.Start(47810);
        await WaitForAsync(() => second.Status == TunnelStatus.Ready);

        Assert.Equal(process, ReadProcess());
        Assert.Equal(1, _downloads);
    }

    [Fact]
    public async Task Stop_EndsTheProgram()
    {
        await using var tunnel = Create();
        tunnel.Start(47810);
        await WaitForAsync(() => tunnel.Status == TunnelStatus.Ready);
        var process = ReadProcess();

        await tunnel.StopAsync();

        await WaitForAsync(() => !IsRunning(process));
        Assert.Null(tunnel.Address);
        Assert.Equal(TunnelStatus.Off, tunnel.Status);
    }

    [Fact]
    public async Task ProgramEnds_OpensANewOne()
    {
        await using var tunnel = Create();
        tunnel.Start(47810);
        await WaitForAsync(() => tunnel.Status == TunnelStatus.Ready);
        _handler.Set("other-words.trycloudflare.com", isConnected: false, isOnline: true);

        using (var process = Process.GetProcessById(ReadProcess()))
        {
            process.Kill();
        }

        await WaitForAsync(() => _downloads == 2);
        _handler.Set("other-words.trycloudflare.com", isConnected: true, isOnline: true);

        await WaitForAsync(() => tunnel.Address?.Host == "other-words.trycloudflare.com");
    }

    [Fact]
    public async Task NewAddress_WhileADeviceIsAway_IsUnknownToIt()
    {
        await using var access = new RemoteAccess(Path.Combine(_directory, "mac"), "Studio Mac", new IPEndPoint(IPAddress.Loopback, FindFreePort()), static (_, _) => Task.FromResult(true), ServeAsync, Create(), TimeProvider.System);
        await access.TurnOnAsync(TestContext.Current.CancellationToken);
        await WaitForAsync(() => access.CreateLink().Addresses.Length == 2);

        await using (var computers = new RemoteComputers(Path.Combine(_directory, "phone"), "Phone", null, TimeProvider.System))
        {
            Assert.Equal(RemoteConnectStatus.Connected, await computers.PairAsync(access.CreateLink(), null, TestContext.Current.CancellationToken));
            await WaitForAsync(() => access.KnowsTunnel(Assert.Single(access.Devices)));
        }

        await WaitForAsync(() => !access.IsConnected(access.Devices[0].Fingerprint));
        _handler.Set("other-words-here.trycloudflare.com", isConnected: false, isOnline: true);

        using (var program = Process.GetProcessById(ReadProcess()))
        {
            program.Kill();
        }

        await WaitForAsync(() => _downloads == 2);
        _handler.Set("other-words-here.trycloudflare.com", isConnected: true, isOnline: true);
        await WaitForAsync(() => !access.KnowsTunnel(access.Devices[0]));
        Assert.Equal(TunnelStatus.Ready, access.Tunnel);
    }

    [Fact]
    public async Task Disconnected_KeepsTheAddressUntilTheInternetIsBackWithoutIt()
    {
        await using var tunnel = Create();
        tunnel.Start(47810);
        await WaitForAsync(() => tunnel.Status == TunnelStatus.Ready);
        var process = ReadProcess();

        _handler.Set("some-words-here.trycloudflare.com", isConnected: false, isOnline: false);
        var watch = Stopwatch.StartNew();
        await WaitForAsync(() => watch.ElapsedMilliseconds > 100, TimeSpan.FromHours(1));
        Assert.Equal(process, ReadProcess());
        Assert.NotNull(tunnel.Address);

        _handler.Set("some-words-here.trycloudflare.com", isConnected: false, isOnline: true);
        await WaitForAsync(() => _downloads == 2, TimeSpan.FromHours(1));
        await WaitForAsync(() => !IsRunning(process));
    }

    [Fact]
    public async Task Start_NoAddress_FailsAndKeepsTrying()
    {
        _handler.Set("example.com", isConnected: true, isOnline: true);
        await using var tunnel = Create();
        var hasFailed = false;
        tunnel.Changed += () => hasFailed |= tunnel.Status == TunnelStatus.Failed;
        tunnel.Start(47810);

        await WaitForAsync(() => hasFailed, TimeSpan.FromMinutes(1));
        _handler.Set("some-words-here.trycloudflare.com", isConnected: true, isOnline: true);

        await WaitForAsync(() => tunnel.Status == TunnelStatus.Ready);
    }
}
