using System.Collections.Immutable;
using System.Net;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Remote;
using GroveGames.Canopy.Server.Tunnels;

namespace GroveGames.Canopy.Server;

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

    public event Action? Changed;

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

    public async Task RestoreAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(_onPath))
        {
            await TurnOnAsync(cancellationToken).ConfigureAwait(false);
        }
    }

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

    public bool KnowsTunnel(RemotePeer device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return _tunnel?.Address is not { } address || device.Addresses.Contains(address.ToString());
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

    public void LeaveTunnelOpen()
    {
        _tunnel?.LeaveOpen();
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
            Changed?.Invoke();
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
