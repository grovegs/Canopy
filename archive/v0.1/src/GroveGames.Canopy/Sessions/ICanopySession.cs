using GroveGames.Canopy.Agents;
using GroveGames.Canopy.Commands;
using GroveGames.Canopy.Engines;

namespace GroveGames.Canopy.Sessions;

/// <summary>One agent and one engine for one project, shared by every connected device.</summary>
public interface ICanopySession : IAsyncDisposable
{
    /// <summary>The selected agent provider.</summary>
    IAgentProvider AgentProvider { get; }

    /// <summary>The selected engine provider.</summary>
    IEngineProvider EngineProvider { get; }

    /// <summary>The running engine.</summary>
    /// <exception cref="InvalidOperationException">The session has not been started.</exception>
    IEngine Engine { get; }

    /// <summary>Starts the engine, then the agent with the engine's instructions, resuming the last session.</summary>
    ValueTask StartAsync(CancellationToken cancellationToken);

    /// <summary>Dispatches a phone command. Failures are reported as events, not thrown.</summary>
    ValueTask HandleAsync(ClientCommand command, CancellationToken cancellationToken);
}
