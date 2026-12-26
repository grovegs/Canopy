using GroveGames.Canopy.Events;

namespace GroveGames.Canopy.Agents;

/// <summary>Everything an agent needs from the session.</summary>
/// <param name="WorkingDirectory">The game project folder.</param>
/// <param name="Instructions">Extra system instructions, contributed by the engine.</param>
/// <param name="Events">Where the agent reports everything it does.</param>
public sealed record AgentContext(string WorkingDirectory, string? Instructions, IEventSink Events);
