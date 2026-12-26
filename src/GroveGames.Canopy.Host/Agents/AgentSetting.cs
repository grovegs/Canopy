using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Agents;

// What the user chose for one option of an agent.
public readonly record struct AgentSetting
{
    private readonly string _id;
    private readonly string _value;

    public string Id => _id ?? string.Empty;
    public string Value => _value ?? string.Empty;

    [JsonConstructor]
    public AgentSetting(string id, string value)
    {
        _id = id;
        _value = value;
    }
}
