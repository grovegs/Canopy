using System.Net.Security;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;

namespace GroveGames.Canopy.Host.Remote;

// TLS inside a WebSocket. Whatever carries the WebSocket sees only encrypted bytes, and both sides know whom they talk to.
internal static class RemoteStream
{
    public static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(1);

    // Any key gets this far. The server decides about it once it knows the fingerprint.
    public static async Task<RemoteConnection> AcceptAsync(WebSocket socket, RemoteIdentity identity, CancellationToken cancellationToken)
    {
        var stream = Create(socket);

        try
        {
            var options = new SslServerAuthenticationOptions
            {
                ServerCertificateContext = SslStreamCertificateContext.Create(identity.Certificate, null, offline: true),
                ClientCertificateRequired = true,
                RemoteCertificateValidationCallback = static (_, certificate, _, _) => certificate is X509Certificate2,
            };
            await stream.AuthenticateAsServerAsync(options, cancellationToken).ConfigureAwait(false);
            return CreateConnection(stream);
        }
        catch (NotSupportedException exception)
        {
            // How the stream says that the other side left in the meantime.
            await stream.DisposeAsync().ConfigureAwait(false);
            throw new IOException("The connection is closed.", exception);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public static async Task<RemoteConnection> ConnectAsync(WebSocket socket, RemoteIdentity identity, string fingerprint, CancellationToken cancellationToken)
    {
        var stream = Create(socket);

        try
        {
            var options = new SslClientAuthenticationOptions
            {
                TargetHost = "canopy",
                ClientCertificateContext = SslStreamCertificateContext.Create(identity.Certificate, null, offline: true),
                RemoteCertificateValidationCallback = (_, certificate, _, _) => certificate is X509Certificate2 known && RemoteIdentity.GetFingerprint(known) == fingerprint,
            };
            await stream.AuthenticateAsClientAsync(options, cancellationToken).ConfigureAwait(false);
            return CreateConnection(stream);
        }
        catch (NotSupportedException exception)
        {
            // How the stream says that the other side left in the meantime.
            await stream.DisposeAsync().ConfigureAwait(false);
            throw new IOException("The connection is closed.", exception);
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static SslStream Create(WebSocket socket)
    {
        var stream = WebSocketStream.Create(socket, WebSocketMessageType.Binary, s_closeTimeout);
        return stream.CanRead && stream.CanWrite ? new SslStream(stream) : throw new IOException("The connection is closed.");
    }

    private static RemoteConnection CreateConnection(SslStream stream)
    {
        return new RemoteConnection(stream, RemoteIdentity.GetFingerprint((X509Certificate2)stream.RemoteCertificate!));
    }
}
