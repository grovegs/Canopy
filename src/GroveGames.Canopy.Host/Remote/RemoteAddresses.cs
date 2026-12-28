using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Remote;

internal sealed class RemoteAddresses
{
    private readonly ImmutableArray<string> _addresses;

    public ImmutableArray<string> Addresses => _addresses;

    [JsonConstructor]
    public RemoteAddresses(ImmutableArray<string> addresses)
    {
        _addresses = addresses.IsDefault ? [] : addresses;
    }
}
