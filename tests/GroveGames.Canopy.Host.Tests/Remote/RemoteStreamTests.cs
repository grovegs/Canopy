using System.Net.WebSockets;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class RemoteStreamTests : IDisposable
{
    private readonly string _directory;
    private readonly RemoteIdentity _identity;

    public RemoteStreamTests()
    {
        _directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        _identity = RemoteIdentity.Load(_directory);
    }

    public void Dispose()
    {
        _identity.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task ConnectAndAccept_SocketIsAlreadyClosed_IsAnIOException()
    {
        await Assert.ThrowsAsync<IOException>(() => RemoteStream.ConnectAsync(new TestSocket(WebSocketState.Aborted), _identity, "a", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<IOException>(() => RemoteStream.AcceptAsync(new TestSocket(WebSocketState.Aborted), _identity, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Connect_OtherSideLeavesDuringTheGreeting_IsAnIOException()
    {
        await Assert.ThrowsAsync<IOException>(() => RemoteStream.ConnectAsync(new TestSocket(WebSocketState.Open), _identity, "a", TestContext.Current.CancellationToken));
    }

    // Is closed after the first message.
    private sealed class TestSocket : WebSocket
    {
        private WebSocketState _state;

        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _state;
        public override string? SubProtocol => null;

        public TestSocket(WebSocketState state)
        {
            _state = state;
        }

        public override void Abort()
        {
            _state = WebSocketState.Aborted;
        }

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public override void Dispose()
        {
        }

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("The socket is closed.");
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
        {
            Abort();
            return Task.CompletedTask;
        }
    }
}
