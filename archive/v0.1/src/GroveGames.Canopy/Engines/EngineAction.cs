namespace GroveGames.Canopy.Engines;

/// <summary>A button shown on the phone.</summary>
public sealed record EngineAction(string Id, string Label, EngineActionKind Kind);

/// <summary>Lets the client pick an icon; anything else is <see cref="Custom"/>.</summary>
public enum EngineActionKind
{
    /// <summary>An action with no well-known icon.</summary>
    Custom,

    /// <summary>Enter Play Mode.</summary>
    Play,

    /// <summary>Exit Play Mode.</summary>
    Stop,

    /// <summary>Pause Play Mode.</summary>
    Pause,

    /// <summary>Recompile scripts.</summary>
    Recompile,

    /// <summary>Refresh assets.</summary>
    Refresh,
}

/// <summary>The outcome of running an engine action.</summary>
public sealed record EngineActionResult(bool Success, string Output);
