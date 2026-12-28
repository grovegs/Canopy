using System.Collections.Immutable;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Text.Json;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Remote;

// Connects to another computer's Canopy.
public sealed class RemoteClient
{
    // An address on the internet waits this long, so on the same network the direct way wins.
    private static readonly TimeSpan s_detourDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(5);

    // A phone refuses its apps the local network until the user has answered whether they may use it.
    private static readonly TimeSpan s_pairPatience = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan s_pairPause = TimeSpan.FromSeconds(1);

    private readonly RemoteIdentity _identity;
    private readonly string _name;
    private readonly TimeProvider _timeProvider;

    public RemoteClient(RemoteIdentity identity, string name, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _identity = identity;
        _name = name;
        _timeProvider = timeProvider;
    }

    // Waits for the user of the other computer to allow this one. Tells from any thread when that computer was reached.
    public async Task<RemoteConnectResult> PairAsync(PairingLink link, Action? reached, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);

        var start = _timeProvider.GetTimestamp();
        var isReached = false;

        while (true)
        {
            var result = await ConnectAsync(link.Addresses, link.Fingerprint, link.Secret, OnReached, cancellationToken).ConfigureAwait(false);

            // The secret works once, so a computer that was reached is not asked again.
            if (result.Status != RemoteConnectStatus.Unreachable || isReached || _timeProvider.GetElapsedTime(start) >= s_pairPatience)
            {
                return result;
            }

            await Task.Delay(s_pairPause, _timeProvider, cancellationToken).ConfigureAwait(false);
        }

        void OnReached()
        {
            isReached = true;
            reached?.Invoke();
        }
    }

    public Task<RemoteConnectResult> ConnectAsync(RemotePeer computer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(computer);

        var addresses = ImmutableArray.CreateBuilder<Uri>();

        foreach (var text in computer.Addresses)
        {
            if (PairingLink.TryParseAddress(text, out var address))
            {
                addresses.Add(address);
            }
        }

        return ConnectAsync(addresses.ToImmutable(), computer.Fingerprint, string.Empty, null, cancellationToken);
    }

    private async Task<RemoteConnectResult> ConnectAsync(ImmutableArray<Uri> addresses, string fingerprint, string secret, Action? reached, CancellationToken cancellationToken)
    {
        if (fingerprint == _identity.Fingerprint)
        {
            return new RemoteConnectResult(RemoteConnectStatus.ThisComputer, null, []);
        }

        var status = RemoteConnectStatus.Unreachable;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var attempts = new List<Task<RemoteConnection>>();

        foreach (var address in addresses)
        {
            attempts.Add(OpenAsync(address, fingerprint, stop.Token));
        }

        // Some addresses never answer, such as one of a VPN or behind a firewall, so all are tried at once.
        while (attempts.Count > 0)
        {
            var attempt = await Task.WhenAny(attempts).ConfigureAwait(false);
            attempts.Remove(attempt);

            try
            {
                var connection = await attempt.ConfigureAwait(false);
                await stop.CancelAsync().ConfigureAwait(false);
                await DropAsync(attempts).ConfigureAwait(false);
                reached?.Invoke();
                return await IntroduceAsync(connection, secret, cancellationToken).ConfigureAwait(false);
            }
            catch (AuthenticationException)
            {
                // Another computer has this address now.
                status = RemoteConnectStatus.WrongComputer;
            }
            catch (Exception exception) when (IsUnreachable(exception))
            {
                // Another address may work. After a cancellation all of them end at once.
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new RemoteConnectResult(status, null, []);
    }

    private static async Task DropAsync(List<Task<RemoteConnection>> attempts)
    {
        foreach (var attempt in attempts)
        {
            try
            {
                var connection = await attempt.ConfigureAwait(false);
                await connection.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is AuthenticationException || IsUnreachable(exception))
            {
                // Nothing to close.
            }
        }
    }

    private static bool IsUnreachable(Exception exception)
    {
        return exception is WebSocketException or IOException or OperationCanceledException;
    }

    private async Task<RemoteConnection> OpenAsync(Uri address, string fingerprint, CancellationToken cancellationToken)
    {
        if (address.Scheme == Uri.UriSchemeWss)
        {
            await Task.Delay(s_detourDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
        }

        using var timeout = new CancellationTokenSource(s_connectTimeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        var socket = new ClientWebSocket();
        socket.Options.KeepAliveInterval = RemoteStream.KeepAlive;
        socket.Options.KeepAliveTimeout = RemoteStream.KeepAlive;

        try
        {
            await socket.ConnectAsync(address, linked.Token).ConfigureAwait(false);
            return await RemoteStream.ConnectAsync(socket, _identity, fingerprint, linked.Token).ConfigureAwait(false);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private async Task<RemoteConnectResult> IntroduceAsync(RemoteConnection connection, string secret, CancellationToken cancellationToken)
    {
        var isConnected = false;

        try
        {
            await connection.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new RemoteHello(_name, secret, AppleMedia.IsSupported), RemoteJsonContext.Default.RemoteHello), cancellationToken).ConfigureAwait(false);
            var message = await connection.ReceiveAsync(cancellationToken).ConfigureAwait(false);

            if (message.IsEmpty)
            {
                return new RemoteConnectResult(RemoteConnectStatus.Unreachable, null, []);
            }

            var welcome = JsonSerializer.Deserialize(message.Span, RemoteJsonContext.Default.RemoteWelcome);

            if (welcome is not { Status: RemoteConnectStatus.Connected })
            {
                return new RemoteConnectResult(welcome?.Status ?? RemoteConnectStatus.Unreachable, null, []);
            }

            connection.Accept(welcome.Name);
            isConnected = true;
            return new RemoteConnectResult(RemoteConnectStatus.Connected, connection, welcome.Addresses);
        }
        catch (JsonException)
        {
            return new RemoteConnectResult(RemoteConnectStatus.Unreachable, null, []);
        }
        finally
        {
            if (!isConnected)
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
