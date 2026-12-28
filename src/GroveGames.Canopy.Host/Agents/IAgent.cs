using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Agents;

public interface IAgent
{
    // Written into the conversations it belongs to, so it never changes.
    string Id { get; }
    string Name { get; }

    // The path of a drawing of 16 by 16.
    string Icon { get; }

    // The command of the maker that installs it.
    string InstallCommand { get; }
    ImmutableArray<AgentSignInMethod> SignInMethods { get; }

    // Only looks for the CLI, without starting it.
    Task<bool> IsInstalledAsync(CancellationToken cancellationToken);
    Task<AgentInstallResult> InstallAsync(CancellationToken cancellationToken);
    Task<AgentStatus> GetStatusAsync(string directory, CancellationToken cancellationToken);
    Task<bool> SignInAsync(string methodId, CancellationToken cancellationToken);

    // What the user can choose, with what was chosen before, and the commands. One choice can change what the others offer.
    Task<AgentFeatures> GetFeaturesAsync(string directory, ImmutableArray<AgentSetting> chosen, CancellationToken cancellationToken);
    Task<IAgentSession> StartAsync(AgentSessionOptions options, CancellationToken cancellationToken);
}
