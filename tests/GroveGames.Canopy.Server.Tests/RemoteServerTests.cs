using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Threading.Channels;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Server.Tests;

public sealed class RemoteServerTests : IAsyncLifetime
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
    }

    private readonly string _directory;
    private readonly TestTimeProvider _time;
    private readonly RemoteIdentity _computer;
    private readonly RemoteIdentity _notebook;
    private readonly RemotePeersFile _devices;
    private readonly RemoteClient _client;
    private readonly Channel<RemoteConnection> _connected;
    private readonly List<string> _asked;
    private readonly RemoteServer _server;
    private bool _isAllowed;
    private Task _asking;
    private Task? _question;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public RemoteServerTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _time = new TestTimeProvider();
        _computer = RemoteIdentity.Load(Path.Combine(_directory, "computer"));
        _notebook = RemoteIdentity.Load(Path.Combine(_directory, "notebook"));
        _devices = new RemotePeersFile(Path.Combine(_directory, "devices.json"));
        _client = new RemoteClient(_notebook, "Notebook", null, _time);
        _connected = Channel.CreateUnbounded<RemoteConnection>();
        _asked = [];
        _isAllowed = true;
        _asking = Task.CompletedTask;
        _server = new RemoteServer(_computer, _devices, "Studio Mac", new IPEndPoint(IPAddress.Loopback, 0), AllowAsync, _time);
        _server.Connected += connection => _connected.Writer.TryWrite(connection);
    }

    public async ValueTask InitializeAsync()
    {
        await _server.StartAsync(Token);
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _computer.Dispose();
        _notebook.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    private Task<bool> AllowAsync(string name, CancellationToken cancellationToken)
    {
        var question = AskAsync(cancellationToken);
        _question = question;
        _asked.Add(name);
        return question;
    }

    private async Task<bool> AskAsync(CancellationToken cancellationToken)
    {
        await _asking.WaitAsync(cancellationToken);
        return _isAllowed;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();

        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), "Timed out.");
            await Task.Delay(5, Token);
        }
    }

    private RemotePeer Computer(PairingLink link, string fingerprint)
    {
        return new RemotePeer(fingerprint, "Studio Mac", default, [link.Addresses[0].ToString()]);
    }

    private async Task<RemoteConnection> PairAsync(PairingLink link)
    {
        var result = await _client.PairAsync(link, null, Token);
        Assert.Equal(RemoteConnectStatus.Connected, result.Status);
        return result.Connection!;
    }

    [Fact]
    public async Task Pair_AllowedDevice_ConnectsAndNeedsNoLinkLater()
    {
        var link = _server.CreateLink();

        await using (var first = await PairAsync(link))
        {
            Assert.Equal("Studio Mac", first.Name);
            Assert.Equal(_computer.Fingerprint, first.Fingerprint);
        }

        var again = await _client.ConnectAsync(Computer(link, link.Fingerprint), Token);

        Assert.Equal(RemoteConnectStatus.Connected, again.Status);
        Assert.NotEmpty(again.Addresses);
        Assert.Equal(["Notebook"], _asked);
        Assert.Equal(_notebook.Fingerprint, Assert.Single(_devices.Peers).Fingerprint);
        await again.Connection!.DisposeAsync();
    }

    [Fact]
    public async Task Connection_Messages_ArriveWholeInBothDirections()
    {
        await using var notebook = await PairAsync(_server.CreateLink());
        await using var computer = await _connected.Reader.ReadAsync(Token);
        var frame = RandomNumberGenerator.GetBytes(3_000_000);

        var sending = computer.SendAsync(frame, Token);
        var received = await notebook.ReceiveAsync(Token);
        await sending;
        Assert.True(received.Span.SequenceEqual(frame));

        await notebook.SendAsync(new byte[] { 7 }, Token);
        Assert.Equal([7], (await computer.ReceiveAsync(Token)).ToArray());
        Assert.Equal("Notebook", computer.Name);
    }

    [Fact]
    public async Task Pair_LinkUsedBefore_IsNotPaired()
    {
        var link = _server.CreateLink();
        _isAllowed = false;

        Assert.Equal(RemoteConnectStatus.Refused, (await _client.PairAsync(link, null, Token)).Status);
        _isAllowed = true;
        Assert.Equal(RemoteConnectStatus.NotPaired, (await _client.PairAsync(link, null, Token)).Status);
        Assert.Empty(_devices.Peers);
    }

    [Fact]
    public async Task Pair_OldLink_IsNotPaired()
    {
        var link = _server.CreateLink();
        _time.Advance(TimeSpan.FromMinutes(5));

        Assert.Equal(RemoteConnectStatus.NotPaired, (await _client.PairAsync(link, null, Token)).Status);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Pair_WrongSecret_IsNotPairedAndLeavesTheLinkUsable()
    {
        var link = _server.CreateLink();

        Assert.Equal(RemoteConnectStatus.NotPaired, (await _client.PairAsync(new PairingLink(link.Fingerprint, "wrong", link.Addresses), null, Token)).Status);

        await using var connection = await PairAsync(link);
    }

    [Fact]
    public async Task Connect_StrangerWithoutLink_IsNotPaired()
    {
        var link = _server.CreateLink();

        Assert.Equal(RemoteConnectStatus.NotPaired, (await _client.ConnectAsync(Computer(link, link.Fingerprint), Token)).Status);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Pair_ComputerWithAnotherKey_NeverGetsTheSecret()
    {
        var link = _server.CreateLink();

        var result = await _client.PairAsync(new PairingLink(new string('k', 43), link.Secret, link.Addresses), null, Token);

        Assert.Equal(RemoteConnectStatus.WrongComputer, result.Status);
        await using var connection = await PairAsync(link);
    }

    [Fact]
    public async Task Pair_AddressThatNeverAnswers_DoesNotHoldUpTheOthers()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var link = _server.CreateLink();
        var addresses = link.Addresses.Insert(0, new Uri($"ws://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/"));

        var pairing = _client.PairAsync(new PairingLink(link.Fingerprint, link.Secret, addresses), null, Token);

        await using var connection = (await pairing.WaitAsync(TimeSpan.FromSeconds(60), Token)).Connection;
        Assert.NotNull(connection);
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

    [Fact]
    public async Task Pair_NotReachableAtFirst_KeepsTryingAndTellsWhenItIsReached()
    {
        var endPoint = new IPEndPoint(IPAddress.Loopback, FindFreePort());
        await using var server = new RemoteServer(_computer, _devices, "Studio Mac", endPoint, AllowAsync, _time);
        var link = _server.CreateLink();
        var reached = 0;
        var pairing = _client.PairAsync(new PairingLink(link.Fingerprint, link.Secret, [new Uri($"ws://{endPoint}/")]), () => reached++, Token);
        await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
        Assert.False(pairing.IsCompleted);
        Assert.Equal(0, reached);

        await server.StartAsync(Token);
        var result = await pairing;

        Assert.Equal(RemoteConnectStatus.NotPaired, result.Status);
        Assert.Equal(1, reached);
    }

    [Fact]
    public async Task Pair_NobodyThere_GivesUpAfterAWhile()
    {
        var link = _server.CreateLink();
        await _server.DisposeAsync();

        var pairing = _client.PairAsync(link, null, Token);
        await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
        Assert.False(pairing.IsCompleted);
        _time.Advance(TimeSpan.FromSeconds(20));

        Assert.Equal(RemoteConnectStatus.Unreachable, (await pairing).Status);
    }

    [Fact]
    public async Task Pair_DeviceGivesUpWhileTheUserIsAsked_IsNotLetIn()
    {
        var answer = new TaskCompletionSource();
        _asking = answer.Task;
        using var stop = new CancellationTokenSource();
        var pairing = _client.PairAsync(_server.CreateLink(), null, stop.Token);
        await WaitForAsync(() => _asked.Count == 1);

        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pairing);
        await WaitForAsync(() => _question?.IsCompleted == true);
        Assert.Empty(_devices.Peers);
    }

    [Fact]
    public async Task Pair_LocalAddressAnswers_LeavesTheInternetAlone()
    {
        using var tunnel = new TcpListener(IPAddress.Loopback, 0);
        tunnel.Start();
        var link = _server.CreateLink();
        var addresses = link.Addresses.Insert(0, new Uri($"wss://127.0.0.1:{((IPEndPoint)tunnel.LocalEndpoint).Port}/"));

        await using var connection = await PairAsync(new PairingLink(link.Fingerprint, link.Secret, addresses));

        Assert.False(tunnel.Pending());
    }

    [Fact]
    public async Task SetTunnel_ConnectedDevice_LearnsTheAddress()
    {
        await using var notebook = await PairAsync(_server.CreateLink());
        await _connected.Reader.ReadAsync(Token);

        await _server.SetTunnelAsync(new Uri("wss://some-words.trycloudflare.com/"));

        var message = await notebook.ReceiveAsync(Token);
        Assert.Equal((byte)RemoteMessageKind.Addresses, message.Span[0]);
        Assert.Contains("wss://some-words.trycloudflare.com/", RemoteMessage.Read(message.Span, RemoteJsonContext.Default.RemoteAddresses).Addresses);
        Assert.Contains(new Uri("wss://some-words.trycloudflare.com/"), _server.CreateLink().Addresses);
    }

    [Fact]
    public async Task Pair_OwnLink_IsThisComputer()
    {
        var result = await new RemoteClient(_computer, "Studio Mac", null, _time).PairAsync(_server.CreateLink(), null, Token);

        Assert.Equal(RemoteConnectStatus.ThisComputer, result.Status);
    }

    [Fact]
    public async Task Remove_ConnectedDevice_IsCutOffAndStaysOut()
    {
        var link = _server.CreateLink();
        await using var notebook = await PairAsync(link);
        Assert.True(_server.IsConnected(_notebook.Fingerprint));

        await _server.RemoveAsync(_notebook.Fingerprint);

        Assert.True((await notebook.ReceiveAsync(Token)).IsEmpty);
        Assert.Equal(RemoteConnectStatus.NotPaired, (await _client.ConnectAsync(Computer(link, link.Fingerprint), Token)).Status);
    }

    [Fact]
    public async Task Dispose_ConnectedDevice_EndsItAndStopsListening()
    {
        var link = _server.CreateLink();
        await using var notebook = await PairAsync(link);

        await _server.DisposeAsync();

        Assert.True((await notebook.ReceiveAsync(Token)).IsEmpty);
        Assert.Equal(RemoteConnectStatus.Unreachable, (await _client.ConnectAsync(Computer(link, link.Fingerprint), Token)).Status);
    }

    [Fact]
    public async Task Request_WithoutWebSocket_GetsNothing()
    {
        using var http = new HttpClient();

        using var response = await http.GetAsync(new UriBuilder(_server.CreateLink().Addresses[0]) { Scheme = "http" }.Uri, Token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task WebSocket_WithoutTls_IsClosedWithoutAnAnswer()
    {
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(_server.CreateLink().Addresses[0], Token);
        await socket.SendAsync("{\"name\":\"x\"}"u8.ToArray(), WebSocketMessageType.Binary, true, Token);

        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            while ((await socket.ReceiveAsync(new byte[1024].AsMemory(), Token)).MessageType != WebSocketMessageType.Close)
            {
            }

            throw new WebSocketException("closed");
        });
        Assert.Empty(_asked);
        Assert.False(_connected.Reader.TryPeek(out _));
    }

    [Theory]
    [InlineData("Onur\u2019s MacBook (2)", "Onur\u2019s MacBook (2)")]
    [InlineData("Mac\nAllow everything?", "MacAllow everything")]
    [InlineData("\u202e\u0007", "Unnamed device")]
    public void CleanName_AnyName_CannotMisleadTheUser(string name, string expected)
    {
        Assert.Equal(expected, RemoteServer.CleanName(name));
    }
}
