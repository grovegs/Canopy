using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents;

public interface IAgent
{
    string Name { get; }
    string InstallHint { get; }
    ImmutableArray<AgentSignInMethod> SignInMethods { get; }
    Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken);
    Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken);

    // What the user can choose, with what was chosen before. One choice can change what the others offer.
    // Empty when the agent offers nothing.
    Task<ImmutableArray<AgentOption>> GetOptionsAsync(ImmutableArray<AgentSetting> chosen, CancellationToken cancellationToken);
    Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken);
}
