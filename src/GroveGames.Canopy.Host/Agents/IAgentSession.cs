using System.Threading.Channels;

namespace GroveGames.Canopy.Host.Agents;

public interface IAgentSession : IAsyncDisposable
{
    ChannelReader<AgentEvent> Events { get; }
    Task SendAsync(string text, CancellationToken cancellationToken);
    Task InterruptAsync(CancellationToken cancellationToken);
    Task AnswerAsync(string permissionId, AgentPermissionAnswer answer, CancellationToken cancellationToken);
}
