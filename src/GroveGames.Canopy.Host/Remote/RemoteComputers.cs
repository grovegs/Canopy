using System.Collections.Immutable;
using GroveGames.Canopy.Host.Video;

namespace GroveGames.Canopy.Host.Remote;

public sealed class RemoteComputers : IAsyncDisposable
{
    private readonly string _directory;
    private readonly string _name;
    private readonly TimeProvider _timeProvider;
    private readonly VideoLibrary? _video;
    private readonly RemotePeersFile _file;
    private readonly SynchronizationContext _context;
    private ImmutableArray<RemoteComputer> _all;
    private RemoteIdentity? _identity;
    private RemoteClient? _client;
    private bool _disposed;

    public ImmutableArray<RemoteComputer> All => _all;

    public event Action? Changed;

    public RemoteComputers(string dataDirectory, string name, VideoLibrary? video, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrEmpty(dataDirectory);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _directory = Path.Combine(dataDirectory, "remote");
        _name = name;
        _video = video;
        _timeProvider = timeProvider;
        _file = new RemotePeersFile(Path.Combine(_directory, "computers.json"));
        _context = SynchronizationContext.Current ?? new SynchronizationContext();
        _all = [];
    }

    public void Start()
    {
        foreach (var peer in _file.Peers)
        {
            Add(peer, null);
        }
    }

    public async Task<RemoteConnectStatus> PairAsync(PairingLink link, Action? reached, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);

        var result = await GetClient().PairAsync(link, reached, cancellationToken);

        if (result.Connection is not { } connection)
        {
            return result.Status;
        }

        if (_disposed)
        {
            await connection.DisposeAsync();
            return result.Status;
        }

        if (Find(connection.Fingerprint) is { } known)
        {
            await RemoveAsync(known);
        }

        var peer = new RemotePeer(connection.Fingerprint, connection.Name, _timeProvider.GetUtcNow(), result.Addresses);
        _file.Set(peer);
        Add(peer, connection);
        Changed?.Invoke();
        return result.Status;
    }

    public async Task RemoveAsync(RemoteComputer computer)
    {
        ArgumentNullException.ThrowIfNull(computer);

        _all = _all.Remove(computer);
        computer.Changed -= OnComputerChanged;
        await computer.DisposeAsync();
        _file.Remove(computer.Fingerprint);
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        foreach (var computer in _all)
        {
            await computer.DisposeAsync();
        }

        _identity?.Dispose();
    }

    public RemoteComputer? Find(string fingerprint)
    {
        foreach (var computer in _all)
        {
            if (computer.Fingerprint == fingerprint)
            {
                return computer;
            }
        }

        return null;
    }

    private void Add(RemotePeer peer, RemoteConnection? connection)
    {
        var computer = new RemoteComputer(peer, GetClient(), _file, _context, _timeProvider);
        computer.Changed += OnComputerChanged;
        _all = _all.Add(computer);
        computer.Start(connection);
    }

    private RemoteClient GetClient()
    {
        _identity ??= RemoteIdentity.Load(_directory);
        return _client ??= new RemoteClient(_identity, _name, _video, _timeProvider);
    }

    private void OnComputerChanged()
    {
        Changed?.Invoke();
    }
}
