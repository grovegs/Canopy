using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents;

public interface IAgent
{
    string Name { get; }
    string InstallHint { get; }
    ImmutableArray<AgentSignInMethod> SignInMethods { get; }
    Task<AgentStatus> GetStatusAsync(CancellationToken cancellationToken);
    Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken);
    Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken);
}
