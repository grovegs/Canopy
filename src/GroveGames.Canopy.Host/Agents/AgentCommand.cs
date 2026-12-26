using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Agents;

// Something the agent does when a message starts with a slash and this name.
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
