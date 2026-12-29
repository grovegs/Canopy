using System.Collections.Immutable;
using System.Threading.Channels;

namespace GroveGames.Canopy.Host.Agents;

public interface IAgentSession : IAsyncDisposable
{
    ChannelReader<AgentEvent> Events { get; }

    Task SendAsync(string text, ImmutableArray<string> files, CancellationToken cancellationToken);
    Task<bool> GiveAsync(string id, string text, ImmutableArray<string> files, CancellationToken cancellationToken);
    Task<bool> TakeBackAsync(string id, CancellationToken cancellationToken);
    Task InterruptAsync(CancellationToken cancellationToken);
    Task AnswerAsync(string permissionId, AgentPermissionAnswer answer, CancellationToken cancellationToken);
}
