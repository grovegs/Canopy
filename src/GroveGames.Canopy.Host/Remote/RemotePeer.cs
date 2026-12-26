using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Remote;

// A device that may connect here, or a computer this one may connect to. Only the latter has addresses.
public sealed class RemotePeer
{
    private readonly string _fingerprint;
    private readonly string _name;
    private readonly DateTimeOffset _seenAt;
    private readonly ImmutableArray<string> _addresses;

    public string Fingerprint => _fingerprint;
    public string Name => _name;
    public DateTimeOffset SeenAt => _seenAt;
    public ImmutableArray<string> Addresses => _addresses;

    [JsonConstructor]
    public RemotePeer(string fingerprint, string name, DateTimeOffset seenAt, ImmutableArray<string> addresses)
    {
        _fingerprint = fingerprint ?? string.Empty;
        _name = name ?? string.Empty;
        _seenAt = seenAt;
        _addresses = addresses.IsDefault ? [] : addresses;
    }
}
