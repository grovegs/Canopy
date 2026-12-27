using System.Net.WebSockets;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.Host.Tests.Remote;

public sealed class RemoteStreamTests
{
    // The other side can leave between the greeting of the WebSocket and that of TLS.
    [Fact]
    public async Task ConnectAndAccept_SocketIsAlreadyClosed_IsAnIOException()
    {
        var directory = Directory.CreateTempSubdirectory("canopy-test-").FullName;
        using var identity = RemoteIdentity.Load(directory);

        await Assert.ThrowsAsync<IOException>(() => RemoteStream.ConnectAsync(CreateClosed(), identity, "a", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<IOException>(() => RemoteStream.AcceptAsync(CreateClosed(), identity, TestContext.Current.CancellationToken));

        Directory.Delete(directory, recursive: true);
    }

    private static WebSocket CreateClosed()
    {
        var socket = WebSocket.CreateFromStream(new MemoryStream(), new WebSocketCreationOptions());
        socket.Abort();
        return socket;
    }
}
