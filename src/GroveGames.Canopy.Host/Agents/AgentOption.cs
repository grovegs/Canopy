using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Agents;

// Something the user can choose about an agent, such as its model. Only the agent knows what it means.
// It has the shape of a config option in the Agent Client Protocol, so other agents fit in.
public readonly struct AgentOption
{
    private readonly string _id;
    private readonly string _name;
    private readonly string _value;
    private readonly ImmutableArray<AgentChoice> _choices;

    public string Id => _id ?? string.Empty;
    public string Name => _name ?? string.Empty;

    // The value of the choice that counts now.
    public string Value => _value ?? string.Empty;
    public ImmutableArray<AgentChoice> Choices => _choices.IsDefault ? [] : _choices;

    [JsonConstructor]
    public AgentOption(string id, string name, string value, ImmutableArray<AgentChoice> choices)
    {
        _id = id;
        _name = name;
        _value = value;
        _choices = choices;
    }
}
