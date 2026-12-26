using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents;

// What an agent offers in one project. An agent that offers nothing is still one to chat with.
public readonly struct AgentFeatures
{
    private readonly ImmutableArray<AgentOption> _options;
    private readonly ImmutableArray<AgentCommand> _commands;

    public ImmutableArray<AgentOption> Options => _options.IsDefault ? [] : _options;
    public ImmutableArray<AgentCommand> Commands => _commands.IsDefault ? [] : _commands;

    public AgentFeatures(ImmutableArray<AgentOption> options, ImmutableArray<AgentCommand> commands)
    {
        _options = options;
        _commands = commands;
    }
}
