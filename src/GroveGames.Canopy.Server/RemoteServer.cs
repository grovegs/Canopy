using System.Collections.Immutable;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Text.Json;
using GroveGames.Canopy.Host.Remote;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GroveGames.Canopy.Server;

// Lets paired devices in. It exists only while remote access is on, so nothing listens before or after.
public sealed class RemoteServer : IAsyncDisposable
{
    private const int MaxStrangers = 8;
    private const int MaxAddresses = 8;
    private const int MaxNameLength = 40;
    public static readonly IPEndPoint DefaultEndPoint = new(IPAddress.IPv6Any, 47810);
    private static readonly TimeSpan s_helloTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_allowTimeout = TimeSpan.FromMinutes(2);

    private readonly RemoteIdentity _identity;
    private readonly RemotePeersFile _devices;
    private readonly string _name;
    private readonly IPEndPoint _endPoint;
    private readonly Func<string, CancellationToken, Task<bool>> _allow;
    private readonly TimeProvider _timeProvider;
    private readonly PairingSecret _secret;
    private readonly SemaphoreSlim _strangers;
    private readonly CancellationTokenSource _disposeSource;
    private readonly Lock _lock;
    private readonly List<RemoteConnection> _connections;
    private readonly List<RemoteConnection> _welcomed;
    private readonly WebApplication _application;
    private int _port;
    private volatile Uri? _tunnel;
    private volatile int _disposed;

    public int Port => _port;

    // Whoever handles it reads the connection and disposes it when it ends.
    public event Action<RemoteConnection>? Connected;

    // The allow function asks the user about a new device, by the name the device gave itself.
    public RemoteServer(RemoteIdentity identity, RemotePeersFile devices, string name, IPEndPoint endPoint, Func<string, CancellationToken, Task<bool>> allow, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(endPoint);
        ArgumentNullException.ThrowIfNull(allow);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _identity = identity;
        _devices = devices;
        _name = name;
        _allow = allow;
        _timeProvider = timeProvider;
        _secret = new PairingSecret(timeProvider);
        _strangers = new SemaphoreSlim(MaxStrangers);
        _disposeSource = new CancellationTokenSource();
        _lock = new Lock();
        _connections = [];
        _welcomed = [];
        _endPoint = endPoint;
        _port = endPoint.Port;
        _application = CreateApplication(endPoint);
    }

    // Throws IOException when another program has the port.
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _application.StartAsync(cancellationToken).ConfigureAwait(false);
        var address = _application.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        _port = new Uri(address.Replace("[::]", "localhost", StringComparison.Ordinal)).Port;
    }

    // Replaces the last link, which then no longer works.
    public PairingLink CreateLink()
    {
        return new PairingLink(_identity.Fingerprint, _secret.Create(), GetAddresses());
    }

    // The devices that are connected learn it at once, because they may leave this network next.
    public async Task SetTunnelAsync(Uri? address)
    {
        RemoteConnection[] welcomed;

        lock (_lock)
        {
            _tunnel = address;
            welcomed = [.. _welcomed];
        }

        if (address is null)
        {
            return;
        }

        var message = RemoteMessage.Create(RemoteMessageKind.Addresses, new RemoteAddresses(GetAddressTexts()), RemoteJsonContext.Default.RemoteAddresses);

        foreach (var connection in welcomed)
        {
            try
            {
                await connection.SendAsync(message, _disposeSource.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
            {
                // It left, and is told when it comes back.
            }
        }
    }

    public bool IsConnected(string fingerprint)
    {
        lock (_lock)
        {
            return _connections.Exists(connection => connection.Fingerprint == fingerprint);
        }
    }

    // Also ends the connections the device has now.
    public async Task RemoveAsync(string fingerprint)
    {
        RemoteConnection[] removed;

        lock (_lock)
        {
            _devices.Remove(fingerprint);
            removed = [.. _connections.Where(connection => connection.Fingerprint == fingerprint)];
        }

        await CloseAsync(removed).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        await _disposeSource.CancelAsync().ConfigureAwait(false);
        RemoteConnection[] open;

        lock (_lock)
        {
            open = [.. _connections];
        }

        await CloseAsync(open).ConfigureAwait(false);
        await _application.DisposeAsync().ConfigureAwait(false);
    }

    // Shown to the user in the question whether to let the device in, so it must not be able to look like something else.
    internal static string CleanName(string name)
    {
        var clean = new string([.. name.Where(static letter => char.IsLetterOrDigit(letter) || letter is ' ' or '-' or '_' or '.' or '\'' or '\u2019' or '(' or ')').Take(MaxNameLength)]).Trim();
        return clean.Length > 0 ? clean : "Unnamed device";
    }

    private WebApplication CreateApplication(IPEndPoint endPoint)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options => options.Listen(endPoint));
        var application = builder.Build();
        application.UseWebSockets(new WebSocketOptions { KeepAliveInterval = RemoteStream.KeepAlive, KeepAliveTimeout = RemoteStream.KeepAlive });
        application.Run(HandleAsync);
        return application;
    }

    private async Task HandleAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!_strangers.Wait(0))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        RemoteConnection? connection = null;

        try
        {
            var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
            connection = await AdmitAsync(socket, context.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException or WebSocketException or OperationCanceledException or JsonException)
        {
            // A stranger that does not speak the protocol, gave up or took too long.
        }
        finally
        {
            _strangers.Release();
        }

        if (connection is null)
        {
            return;
        }

        // The WebSocket lives only as long as this request.
        await using (connection)
        {
            lock (_lock)
            {
                _welcomed.Add(connection);
            }

            Connected?.Invoke(connection);
            await connection.Closed.ConfigureAwait(false);
        }

        lock (_lock)
        {
            _connections.Remove(connection);
            _welcomed.Remove(connection);
        }
    }

    // Returns the connection once the device is known and allowed.
    private async Task<RemoteConnection?> AdmitAsync(WebSocket socket, CancellationToken left)
    {
        using var timeout = new CancellationTokenSource(s_helloTimeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, _disposeSource.Token);
        var connection = await RemoteStream.AcceptAsync(socket, _identity, linked.Token).ConfigureAwait(false);
        var isAdmitted = false;

        try
        {
            var message = await connection.ReceiveAsync(linked.Token).ConfigureAwait(false);
            var hello = message.IsEmpty ? null : JsonSerializer.Deserialize(message.Span, RemoteJsonContext.Default.RemoteHello);

            if (hello is null)
            {
                return null;
            }

            var name = CleanName(hello.Name);
            var status = await DecideAsync(connection.Fingerprint, name, hello.Secret, left).ConfigureAwait(false);

            if (status == RemoteConnectStatus.Connected && !Register(connection, name, hello.TakesVideo))
            {
                status = RemoteConnectStatus.NotPaired;
            }

            isAdmitted = status == RemoteConnectStatus.Connected;
            ImmutableArray<string> addresses = isAdmitted ? GetAddressTexts() : [];
            var welcome = new RemoteWelcome(status, isAdmitted ? _name : string.Empty, addresses);
            await connection.SendAsync(JsonSerializer.SerializeToUtf8Bytes(welcome, RemoteJsonContext.Default.RemoteWelcome), _disposeSource.Token).ConfigureAwait(false);
            return isAdmitted ? connection : null;
        }
        catch
        {
            isAdmitted = false;
            throw;
        }
        finally
        {
            if (!isAdmitted)
            {
                lock (_lock)
                {
                    _connections.Remove(connection);
                }

                await connection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private async Task<RemoteConnectStatus> DecideAsync(string fingerprint, string name, string secret, CancellationToken left)
    {
        if (_devices.Contains(fingerprint))
        {
            return RemoteConnectStatus.Connected;
        }

        if (!_secret.TryUse(secret))
        {
            return RemoteConnectStatus.NotPaired;
        }

        // The question goes away with the device, so nobody allows one that has given up.
        using var timeout = new CancellationTokenSource(s_allowTimeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, _disposeSource.Token, left);

        if (!await _allow(name, linked.Token).ConfigureAwait(false) || linked.IsCancellationRequested)
        {
            return RemoteConnectStatus.Refused;
        }

        _devices.Set(new RemotePeer(fingerprint, name, _timeProvider.GetUtcNow(), []));
        return RemoteConnectStatus.Connected;
    }

    // A device can be removed, or the server stopped, while it is connecting.
    private bool Register(RemoteConnection connection, string name, bool takesVideo)
    {
        lock (_lock)
        {
            if (_disposed == 1 || !_devices.Contains(connection.Fingerprint))
            {
                return false;
            }

            connection.Accept(name, takesVideo);
            _devices.Set(new RemotePeer(connection.Fingerprint, name, _timeProvider.GetUtcNow(), []));
            _connections.Add(connection);
            return true;
        }
    }

    private ImmutableArray<string> GetAddressTexts()
    {
        return [.. GetAddresses().Select(static address => address.ToString())];
    }

    // The .local name keeps working when the router gives the computer another address.
    private ImmutableArray<Uri> GetAddresses()
    {
        if (IPAddress.IsLoopback(_endPoint.Address))
        {
            var here = new Uri($"ws://{_endPoint.Address}:{_port}/");
            return _tunnel is { } detour ? [here, detour] : [here];
        }

        var addresses = ImmutableArray.CreateBuilder<Uri>();

        foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            foreach (var information in network.GetIPProperties().UnicastAddresses)
            {
                if (information.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(information.Address) && addresses.Count < MaxAddresses)
                {
                    addresses.Add(new Uri($"ws://{information.Address}:{_port}/"));
                }
            }
        }

        var name = Dns.GetHostName();

        if (name.EndsWith(".local", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate($"ws://{name}:{_port}/", UriKind.Absolute, out var local))
        {
            addresses.Add(local);
        }

        if (_tunnel is { } tunnel)
        {
            addresses.Add(tunnel);
        }

        return addresses.ToImmutable();
    }

    private static async Task CloseAsync(RemoteConnection[] connections)
    {
        foreach (var connection in connections)
        {
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }
}
