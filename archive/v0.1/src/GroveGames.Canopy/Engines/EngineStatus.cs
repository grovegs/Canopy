namespace GroveGames.Canopy.Engines;

/// <summary>Engine state plus optional detail, such as compile errors.</summary>
public sealed record EngineStatus(EngineState State, string? Detail);

/// <summary>State of the engine and its editor.</summary>
public enum EngineState
{
    /// <summary>No editor is reachable.</summary>
    Unavailable,

    /// <summary>The editor is loading or importing.</summary>
    Loading,

    /// <summary>Scripts are compiling.</summary>
    Compiling,

    /// <summary>The editor is ready.</summary>
    Ready,

    /// <summary>The game is running.</summary>
    Playing,

    /// <summary>The game is paused.</summary>
    Paused,

    /// <summary>The editor reports an error, such as Safe Mode.</summary>
    Error,
}

/// <summary>Where the live game view is served from.</summary>
/// <param name="Upstream">Base address the <c>/gameview</c> proxy forwards to.</param>
/// <param name="PagePath">Path of the receiver page under the proxy.</param>
public sealed record GameViewEndpoint(Uri Upstream, string PagePath);
