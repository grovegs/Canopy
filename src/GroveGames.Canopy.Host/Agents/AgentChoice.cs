using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Agents;

public readonly struct AgentChoice
{
    private readonly string _value;
    private readonly string _name;
    private readonly string _description;

    public string Value => _value ?? string.Empty;
    public string Name => _name ?? string.Empty;
    public string Description => _description ?? string.Empty;

    [JsonConstructor]
    public AgentChoice(string value, string name, string description)
    {
        _value = value;
        _name = name;
        _description = description;
    }
}
