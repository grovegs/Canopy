using System.Net;
using System.Net.Sockets;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class RemoteClientTests
{
    // Calls back when a timer is disposed, which here is right after the attempt failed and before the client looks at it.
    private sealed class TestTimeProvider : TimeProvider
    {
        private readonly Action _timerDisposed;

        public TestTimeProvider(Action timerDisposed)
        {
            _timerDisposed = timerDisposed;
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            return new TestTimer(_timerDisposed);
        }
    }

    private sealed class TestTimer : ITimer
    {
        private readonly Action _disposed;

        public TestTimer(Action disposed)
        {
            _disposed = disposed;
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            return true;
        }

        public void Dispose()
        {
            _disposed();
        }

        public ValueTask DisposeAsync()
        {
            _disposed();
            return ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task ConnectAsync_RefusedWhileItIsCanceled_IsCanceled()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        using var cancel = new CancellationTokenSource();
        using var identity = RemoteIdentity.Load(directory);
        var client = new RemoteClient(identity, "Test", new TestTimeProvider(cancel.Cancel));
        var peer = new RemotePeer("ab", "Other", DateTimeOffset.UnixEpoch, [$"ws://127.0.0.1:{port}"]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ConnectAsync(peer, cancel.Token));

        Directory.Delete(directory, recursive: true);
    }
}
