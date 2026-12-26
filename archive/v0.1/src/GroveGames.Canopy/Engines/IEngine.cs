using System.Collections.Immutable;

namespace GroveGames.Canopy.Engines;

/// <summary>
/// A game engine and editor being driven. State changes are published as
/// <c>EngineStateChanged</c> events through <see cref="EngineContext.Events"/>.
/// </summary>
public interface IEngine : IAsyncDisposable
{
    /// <summary>Buttons shown on the phone. Stable for the lifetime of the engine.</summary>
    ImmutableArray<EngineAction> Actions { get; }

    /// <summary>Where the live game view is served from, or null if the engine has none.</summary>
    GameViewEndpoint? GameView { get; }

    /// <summary>Text appended to the agent's system instructions (how to drive this engine).</summary>
    string? AgentInstructions { get; }

    /// <summary>Starts sidecars (for example a signaling server) and status monitoring.</summary>
    ValueTask StartAsync(CancellationToken cancellationToken);

    /// <summary>Reads the current engine status.</summary>
    ValueTask<EngineStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Runs one of <see cref="Actions"/>. Serialized per engine.</summary>
    ValueTask<EngineActionResult> RunActionAsync(string actionId, CancellationToken cancellationToken);
}
