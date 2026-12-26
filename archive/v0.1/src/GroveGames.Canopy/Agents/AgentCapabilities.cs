namespace GroveGames.Canopy.Agents;

/// <summary>Optional features an agent provider supports.</summary>
[Flags]
public enum AgentCapabilities
{
    /// <summary>No optional features.</summary>
    None = 0,

    /// <summary>Can stop the current turn.</summary>
    Interrupt = 1 << 0,

    /// <summary>Can continue a previous session by id.</summary>
    Resume = 1 << 1,

    /// <summary>Accepts images in prompts, for example a game view frame.</summary>
    ImageInput = 1 << 2,

    /// <summary>Can ask the user to approve a tool call.</summary>
    PermissionPrompts = 1 << 3,
}
