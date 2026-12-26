using System.Collections.Immutable;
using System.Threading.Channels;

namespace GroveGames.Canopy.Host.Agents;

public interface IAgentSession : IAsyncDisposable
{
    ChannelReader<AgentEvent> Events { get; }

    // The files are paths on this computer. The agent may read them without asking, because the user chose them.
    Task SendAsync(string text, ImmutableArray<string> files, CancellationToken cancellationToken);
    Task InterruptAsync(CancellationToken cancellationToken);
    Task AnswerAsync(string permissionId, AgentPermissionAnswer answer, CancellationToken cancellationToken);
}
