using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents.Claude;

// What the CLI says about itself in one project.
internal sealed class ClaudeOffer
{
    private readonly ImmutableArray<ClaudeModel> _models;
    private readonly ImmutableArray<AgentCommand> _commands;
    private readonly string _mode;

    public ImmutableArray<ClaudeModel> Models => _models;
    public ImmutableArray<AgentCommand> Commands => _commands;

    // How it works when nothing is chosen, which the user's own settings decide.
    public string Mode => _mode;

    public ClaudeOffer(ImmutableArray<ClaudeModel> models, ImmutableArray<AgentCommand> commands, string mode)
    {
        _models = models;
        _commands = commands;
        _mode = mode;
    }
}
