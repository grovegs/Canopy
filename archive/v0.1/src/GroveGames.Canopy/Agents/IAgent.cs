namespace GroveGames.Canopy.Agents;

/// <summary>
/// A coding agent working on the project. It reports everything through
/// <see cref="AgentContext.Events"/> and never talks to the network or the UI.
/// </summary>
public interface IAgent : IAsyncDisposable
{
    /// <summary>Current lifecycle state.</summary>
    AgentState State { get; }

    /// <summary>The agent's own session id, once known.</summary>
    string? SessionId { get; }

    /// <summary>Starts the agent, resuming a previous session when an id is given and supported.</summary>
    ValueTask StartAsync(string? resumeSessionId, CancellationToken cancellationToken);

    /// <summary>
    /// Sends a prompt. Returns once the prompt is accepted, not when the turn finishes;
    /// completion arrives as an <c>AgentTurnCompleted</c> event.
    /// </summary>
    ValueTask SendAsync(AgentPrompt prompt, CancellationToken cancellationToken);

    /// <summary>Stops the current turn.</summary>
    ValueTask InterruptAsync(CancellationToken cancellationToken);
}
