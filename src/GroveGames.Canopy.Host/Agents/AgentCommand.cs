using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Agents;

public readonly struct AgentCommand
{
    private readonly string _name;
    private readonly string _description;

    public string Name => _name ?? string.Empty;
    public string Description => _description ?? string.Empty;

    [JsonConstructor]
    public AgentCommand(string name, string description)
    {
        _name = name;
        _description = description;
    }
}
