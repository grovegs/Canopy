using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Agents;

public readonly struct AgentOption
{
    public const string ModeId = "mode";

    private readonly string _id;
    private readonly string _name;
    private readonly string _value;
    private readonly ImmutableArray<AgentChoice> _choices;

    public string Id => _id ?? string.Empty;
    public string Name => _name ?? string.Empty;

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

    public string GetChosenName()
    {
        foreach (var choice in Choices)
        {
            if (choice.Value == Value)
            {
                return choice.Name;
            }
        }

        return Value;
    }
}
