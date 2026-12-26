namespace GroveGames.Canopy.Sessions;

/// <summary>Remembers the agent session per project, so restarting <c>canopy</c> continues the conversation.</summary>
public interface ISessionStateStore
{
    /// <summary>The last agent session id for the project, or null.</summary>
    ValueTask<string?> GetAgentSessionIdAsync(string projectPath, CancellationToken cancellationToken);

    /// <summary>Stores the agent session id for the project.</summary>
    ValueTask SetAgentSessionIdAsync(string projectPath, string sessionId, CancellationToken cancellationToken);
}
