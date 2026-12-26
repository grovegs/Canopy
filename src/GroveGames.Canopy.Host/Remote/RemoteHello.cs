using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Remote;

// The first message of a device. The secret is empty unless it pairs.
internal sealed class RemoteHello
{
    private readonly string _name;
    private readonly string _secret;

    public string Name => _name;
    public string Secret => _secret;

    [JsonConstructor]
    public RemoteHello(string name, string secret)
    {
        _name = name ?? string.Empty;
        _secret = secret ?? string.Empty;
    }
}
