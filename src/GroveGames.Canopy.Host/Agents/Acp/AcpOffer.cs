using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents.Acp;

internal sealed class AcpOffer
{
    private readonly ImmutableArray<AgentOption> _options;
    private readonly ImmutableArray<AgentCommand> _commands;

    public ImmutableArray<AgentOption> Options => _options;
    public ImmutableArray<AgentCommand> Commands => _commands;

    public AcpOffer(ImmutableArray<AgentOption> options, ImmutableArray<AgentCommand> commands)
    {
        _options = options;
        _commands = commands;
    }
}
