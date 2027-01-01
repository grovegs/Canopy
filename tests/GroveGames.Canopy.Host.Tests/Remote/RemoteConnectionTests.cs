using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class RemoteConnectionTests
{
    private sealed class TestStream : MemoryStream
    {
        private readonly Exception _exception;

        public TestStream(Exception exception)
        {
            _exception = exception;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromException<int>(_exception);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return ValueTask.FromException(_exception);
        }
    }

    public static TheoryData<Exception> Closed => [new InvalidOperationException(), new ObjectDisposedException("stream"), new NotSupportedException(), new IOException()];

    [Theory]
    [MemberData(nameof(Closed), DisableDiscoveryEnumeration = true)]
    public async Task ReceiveAsync_StreamClosesMeanwhile_IsTheEnd(Exception exception)
    {
        await using var connection = new RemoteConnection(new TestStream(exception), "fingerprint");

        Assert.True((await connection.ReceiveAsync(TestContext.Current.CancellationToken)).IsEmpty);
    }

    [Theory]
    [MemberData(nameof(Closed), DisableDiscoveryEnumeration = true)]
    public async Task SendAsync_StreamClosesMeanwhile_SaysTheConnectionIsClosed(Exception exception)
    {
        await using var connection = new RemoteConnection(new TestStream(exception), "fingerprint");

        await Assert.ThrowsAsync<IOException>(() => connection.SendAsync(new byte[] { 1 }, TestContext.Current.CancellationToken).AsTask());
    }
}
