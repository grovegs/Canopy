using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Remote;

internal sealed class RemoteHello
{
    private readonly string _name;
    private readonly string _secret;
    private readonly bool _takesVideo;

    public string Name => _name;
    public string Secret => _secret;
    public bool TakesVideo => _takesVideo;

    [JsonConstructor]
    public RemoteHello(string name, string secret, bool takesVideo = false)
    {
        _name = name ?? string.Empty;
        _secret = secret ?? string.Empty;
        _takesVideo = takesVideo;
    }
}
