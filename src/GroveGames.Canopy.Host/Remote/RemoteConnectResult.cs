using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Remote;

public readonly struct RemoteConnectResult
{
    private readonly RemoteConnectStatus _status;
    private readonly RemoteConnection? _connection;
    private readonly ImmutableArray<string> _addresses;

    public RemoteConnectStatus Status => _status;

    // Only when connected.
    public RemoteConnection? Connection => _connection;
    public ImmutableArray<string> Addresses => _addresses.IsDefault ? [] : _addresses;

    public RemoteConnectResult(RemoteConnectStatus status, RemoteConnection? connection, ImmutableArray<string> addresses)
    {
        _status = status;
        _connection = connection;
        _addresses = addresses;
    }
}
