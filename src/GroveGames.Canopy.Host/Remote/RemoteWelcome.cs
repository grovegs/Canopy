using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Remote;

// The answer to a hello. The addresses replace the ones the device knew.
internal sealed class RemoteWelcome
{
    private readonly RemoteConnectStatus _status;
    private readonly string _name;
    private readonly ImmutableArray<string> _addresses;

    public RemoteConnectStatus Status => _status;
    public string Name => _name;
    public ImmutableArray<string> Addresses => _addresses;

    [JsonConstructor]
    public RemoteWelcome(RemoteConnectStatus status, string name, ImmutableArray<string> addresses)
    {
        _status = status;
        _name = name ?? string.Empty;
        _addresses = addresses.IsDefault ? [] : addresses;
    }
}
