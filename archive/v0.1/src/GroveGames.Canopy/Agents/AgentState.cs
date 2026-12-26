namespace GroveGames.Canopy.Agents;

/// <summary>Lifecycle state of an agent.</summary>
public enum AgentState
{
    /// <summary>Not running. The next prompt starts it again.</summary>
    Stopped,

    /// <summary>Starting up.</summary>
    Starting,

    /// <summary>Running and waiting for a prompt.</summary>
    Idle,

    /// <summary>Working on a turn.</summary>
    Working,
}
