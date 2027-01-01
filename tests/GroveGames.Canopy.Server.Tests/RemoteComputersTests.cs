using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Server.Tests;

public sealed class RemoteComputersTests : IAsyncLifetime
{
    private sealed class TestTimeProvider : TimeProvider
    {
        private long _skipped;
        private volatile bool _isHeld;
        private volatile bool _isHolding;

        public bool IsHolding => _isHolding;

        public void Skip(TimeSpan time)
        {
            Interlocked.Add(ref _skipped, (long)(time.TotalSeconds * TimestampFrequency));
        }

        public override long GetTimestamp()
        {
            return System.GetTimestamp() + Interlocked.Read(ref _skipped);
        }

        public void Hold()
        {
            _isHeld = true;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var isWait = dueTime == TimeSpan.FromSeconds(2) || dueTime == TimeSpan.FromSeconds(4) || dueTime == TimeSpan.FromSeconds(8) || dueTime == TimeSpan.FromSeconds(16) || dueTime == TimeSpan.FromSeconds(30);

            if (isWait)
            {
                Skip(dueTime);
                _isHolding = _isHeld;
            }

            return System.CreateTimer(callback, state, isWait ? _isHeld ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(20) : dueTime, period);
        }
    }

    private readonly string _directory;
    private readonly TestTimeProvider _time;
    private readonly RemoteAccess _access;
    private readonly int _port;
    private RemoteComputers _computers;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public RemoteComputersTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _time = new TestTimeProvider();
        _port = FindFreePort();
        _access = CreateAccess(_port);
        _computers = CreateComputers();
    }

    public ValueTask InitializeAsync()
    {
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _computers.DisposeAsync();
        await _access.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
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

    private RemoteAccess CreateAccess(int port)
    {
        return new RemoteAccess(Path.Combine(_directory, "mac"), "Studio Mac", new IPEndPoint(IPAddress.Loopback, port), static (_, _) => Task.FromResult(true), ServeAsync, null, _time);
    }

    private RemoteComputers CreateComputers()
    {
        return new RemoteComputers(Path.Combine(_directory, "notebook"), "Notebook", null, _time);
    }

    private async Task<RemoteComputer> PairAsync()
    {
        await _access.TurnOnAsync(Token);
        Assert.Equal(RemoteConnectStatus.Connected, await _computers.PairAsync(_access.CreateLink(), null, Token));
        return Assert.Single(_computers.All);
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

    [Fact]
    public async Task Pair_ThenRestart_ConnectsAgainByItself()
    {
        var computer = await PairAsync();
        Assert.Equal("Studio Mac", computer.Name);
        await WaitForAsync(() => computer.Status == RemoteComputerStatus.Connected);
        await _computers.DisposeAsync();

        _computers = CreateComputers();
        _computers.Start();

        await WaitForAsync(() => Assert.Single(_computers.All).Status == RemoteComputerStatus.Connected);
    }

    [Fact]
    public async Task Access_OffAndOnAgain_ComputerIsOfflineAndComesBack()
    {
        var computer = await PairAsync();

        await _access.TurnOffAsync();
        await WaitForAsync(() => computer.Status == RemoteComputerStatus.Offline);

        await _access.TurnOnAsync(Token);
        await WaitForAsync(() => computer.Status == RemoteComputerStatus.Connected);
    }

    [Fact]
    public async Task Access_OffForAMoment_KeepsConnecting()
    {
        var computer = await PairAsync();
        await WaitForAsync(() => computer.Status == RemoteComputerStatus.Connected);
        _time.Hold();

        await _access.TurnOffAsync();

        await WaitForAsync(() => _time.IsHolding);
        Assert.Equal(RemoteComputerStatus.Connecting, computer.Status);
    }

    [Fact]
    public async Task Reconnect_Offline_IsConnectingAtOnce()
    {
        var computer = await PairAsync();
        await _access.TurnOffAsync();
        await WaitForAsync(() => computer.Status == RemoteComputerStatus.Offline);
        _time.Hold();
        await WaitForAsync(() => _time.IsHolding);

        computer.Reconnect();

        Assert.Equal(RemoteComputerStatus.Connecting, computer.Status);
    }

    [Fact]
    public async Task TryAgain_Offline_DoesNotWaitForTheNextTry()
    {
        var computer = await PairAsync();
        await _access.TurnOffAsync();
        await WaitForAsync(() => computer.Status == RemoteComputerStatus.Offline);
        _time.Hold();
        await WaitForAsync(() => _time.IsHolding);
        await _access.TurnOnAsync(Token);
        Assert.Equal(RemoteComputerStatus.Offline, computer.Status);

        await WaitForAsync(() =>
        {
            computer.TryAgain();
            return computer.Status == RemoteComputerStatus.Connected;
        });
    }

    [Fact]
    public async Task RemoveDevice_OnTheOtherSide_StopsTrying()
    {
        var computer = await PairAsync();

        await _access.RemoveDeviceAsync(Assert.Single(_access.Devices).Fingerprint);

        await WaitForAsync(() => computer.Status == RemoteComputerStatus.Removed);
        Assert.Empty(_access.Devices);
    }

    [Fact]
    public async Task Pair_KnownComputer_KeepsOneEntry()
    {
        await PairAsync();

        await PairAsync();

        await WaitForAsync(() => _computers.All[0].Status == RemoteComputerStatus.Connected);
        Assert.Single(_access.Devices);
    }

    [Fact]
    public async Task Remove_Computer_IsGoneAfterARestart()
    {
        var computer = await PairAsync();

        await _computers.RemoveAsync(computer);
        await _computers.DisposeAsync();
        _computers = CreateComputers();
        _computers.Start();

        Assert.Empty(_computers.All);
    }

    [Fact]
    public async Task Restore_IsOnOnlyIfItWasLeftOn()
    {
        await _access.RestoreAsync(Token);
        Assert.False(_access.IsOn);

        await _access.TurnOnAsync(Token);
        await _access.DisposeAsync();
        await using var second = CreateAccess(_port);
        await second.RestoreAsync(Token);
        Assert.True(second.IsOn);

        await second.TurnOffAsync();
        await using var third = CreateAccess(_port);
        await third.RestoreAsync(Token);
        Assert.False(third.IsOn);
    }

    [Fact]
    public async Task TurnOn_PortIsTaken_ThrowsAndStaysOff()
    {
        await _access.TurnOnAsync(Token);
        await using var second = new RemoteAccess(Path.Combine(_directory, "other"), "Other", new IPEndPoint(IPAddress.Loopback, _port), static (_, _) => Task.FromResult(true), ServeAsync, null, _time);

        await Assert.ThrowsAnyAsync<IOException>(() => second.TurnOnAsync(Token));

        Assert.False(second.IsOn);
    }

    [Fact]
    public async Task Reconnect_WhileConnected_ConnectsAgain()
    {
        var computer = await PairAsync();
        var statuses = new List<RemoteComputerStatus>();
        computer.Changed += () =>
        {
            lock (statuses)
            {
                statuses.Add(computer.Status);
            }
        };

        computer.Reconnect();

        await WaitForAsync(() =>
        {
            lock (statuses)
            {
                return statuses is [RemoteComputerStatus.Connecting, .., RemoteComputerStatus.Connected];
            }
        });
    }
}
