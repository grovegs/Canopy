using System.Collections.Immutable;
using System.Net;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Server.Tunnels;

namespace GroveGames.Canopy.Server;

// Whether other devices may use this computer, and which ones. Off until the user turns it on, and then on until they turn it off.
public sealed class RemoteAccess : IAsyncDisposable
{
    private readonly string _directory;
    private readonly string _onPath;
    private readonly string _name;
    private readonly IPEndPoint _endPoint;
    private readonly Func<string, CancellationToken, Task<bool>> _allow;
    private readonly Func<RemoteConnection, Task> _serve;
    private readonly TimeProvider _timeProvider;
    private readonly Tunnel? _tunnel;
    private readonly RemotePeersFile _devices;
    private readonly SemaphoreSlim _gate;
    private RemoteIdentity? _identity;
    private volatile RemoteServer? _server;
    private bool _disposed;

    public bool IsOn => _server is not null;
    public TunnelStatus Tunnel => _tunnel?.Status ?? TunnelStatus.Off;
    public ImmutableArray<RemotePeer> Devices => _devices.Peers;

    // Comes from any thread.
    public event Action? Changed;

    // The serve function talks to one device until it leaves. Without a tunnel only devices on the same network get here.
    public RemoteAccess(string dataDirectory, string name, IPEndPoint endPoint, Func<string, CancellationToken, Task<bool>> allow, Func<RemoteConnection, Task> serve, Tunnel? tunnel, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(endPoint);
        ArgumentNullException.ThrowIfNull(allow);
        ArgumentNullException.ThrowIfNull(serve);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _directory = Path.Combine(dataDirectory, "remote");
        _onPath = Path.Combine(_directory, "on");
        _name = name;
        _endPoint = endPoint;
        _allow = allow;
        _serve = serve;
        _tunnel = tunnel;
        _timeProvider = timeProvider;
        _devices = new RemotePeersFile(Path.Combine(_directory, "devices.json"));
        _gate = new SemaphoreSlim(1);
        _tunnel?.Changed += OnTunnelChanged;
    }

    // Turns it on if it was on when Canopy closed.
    public async Task RestoreAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(_onPath))
        {
            await TurnOnAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Throws IOException when the port is taken, for example by a second Canopy.
    public async Task TurnOnAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (_server is not null || _disposed)
            {
                return;
            }

            _identity ??= RemoteIdentity.Load(_directory);
            var server = new RemoteServer(_identity, _devices, _name, _endPoint, _allow, _timeProvider);
            server.Connected += OnConnected;

            try
            {
                await server.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await server.DisposeAsync().ConfigureAwait(false);
                throw;
            }

            _server = server;
            _tunnel?.Start(server.Port);
            await PrivateFiles.Open(_onPath, FileMode.Create).DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
    }

    public async Task TurnOffAsync()
    {
        File.Delete(_onPath);
        await StopAsync(isForGood: true).ConfigureAwait(false);
        Changed?.Invoke();
    }

    public PairingLink CreateLink()
    {
        return _server?.CreateLink() ?? throw new InvalidOperationException("Remote access is off.");
    }

    public bool IsConnected(string fingerprint)
    {
        return _server?.IsConnected(fingerprint) == true;
    }

    public async Task RemoveDeviceAsync(string fingerprint)
    {
        if (_server is { } server)
        {
            await server.RemoveAsync(fingerprint).ConfigureAwait(false);
        }
        else
        {
            _devices.Remove(fingerprint);
        }

        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await StopAsync(isForGood: false).ConfigureAwait(false);
        _identity?.Dispose();

        if (_tunnel is not null)
        {
            await _tunnel.DisposeAsync().ConfigureAwait(false);
        }
    }

    // When only Canopy closes, the tunnel stays, so the devices find the same address later.
    private async Task StopAsync(bool isForGood)
    {
        await _gate.WaitAsync().ConfigureAwait(false);

        try
        {
            if (isForGood && _tunnel is not null)
            {
                await _tunnel.StopAsync().ConfigureAwait(false);
            }

            if (_server is { } server)
            {
                _server = null;
                await server.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async void OnTunnelChanged()
    {
        Changed?.Invoke();

        if (_server is { } server)
        {
            await server.SetTunnelAsync(_tunnel!.Address).ConfigureAwait(false);
        }
    }

    private async void OnConnected(RemoteConnection connection)
    {
        Changed?.Invoke();

        await _serve(connection).ConfigureAwait(false);
        await connection.DisposeAsync().ConfigureAwait(false);
        Changed?.Invoke();
    }
}
