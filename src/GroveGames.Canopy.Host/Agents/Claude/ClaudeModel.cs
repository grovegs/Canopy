using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents.Claude;

internal readonly struct ClaudeModel
{
    private readonly string _value;
    private readonly string _name;
    private readonly string _description;
    private readonly ImmutableArray<string> _efforts;

    public string Value => _value;
    public string Name => _name;
    public string Description => _description;

    // Empty when the model has no such choice.
    public ImmutableArray<string> Efforts => _efforts;

    public ClaudeModel(string value, string name, string description, ImmutableArray<string> efforts)
    {
        _value = value;
        _name = name;
        _description = description;
        _efforts = efforts;
    }
}
