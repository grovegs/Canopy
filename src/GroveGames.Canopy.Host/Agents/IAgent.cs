using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents;

public interface IAgent
{
    string Id { get; }
    string Name { get; }

    string Icon { get; }

    string InstallCommand { get; }
    ImmutableArray<AgentSignInMethod> SignInMethods { get; }
    bool LocksChats { get; }
    AgentUsage Usage { get; }

    Task<bool> IsInstalledAsync(CancellationToken cancellationToken);
    Task<AgentInstallResult> InstallAsync(CancellationToken cancellationToken);
    Task<AgentStatus> GetStatusAsync(string directory, CancellationToken cancellationToken);
    Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken);

    Task<AgentFeatures> GetFeaturesAsync(string directory, ImmutableArray<AgentSetting> chosen, CancellationToken cancellationToken);
    string GetChatVersion(string sessionId);
    Task<string?> FindHolderAsync(string sessionId, CancellationToken cancellationToken);
    Task<bool> CloseHolderAsync(string sessionId, string holder, CancellationToken cancellationToken);
    Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken);
}
