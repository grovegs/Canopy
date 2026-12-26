using GroveGames.Canopy.Events;

namespace GroveGames.Canopy.Engines;

/// <summary>Everything an engine needs from the session.</summary>
/// <param name="ProjectPath">The game project folder.</param>
/// <param name="Events">Where the engine reports state changes and logs.</param>
public sealed record EngineContext(string ProjectPath, IEventSink Events);
