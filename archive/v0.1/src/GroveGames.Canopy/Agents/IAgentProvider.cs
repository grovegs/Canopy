namespace GroveGames.Canopy.Agents;

/// <summary>Creates agents of one kind. Registered in DI, one per agent kind.</summary>
public interface IAgentProvider
{
    /// <summary>Kebab-case id used in configuration, for example <c>claude-code</c>.</summary>
    string Id { get; }

    /// <summary>Human-readable name shown on the phone.</summary>
    string DisplayName { get; }

    /// <summary>What agents from this provider can do.</summary>
    AgentCapabilities Capabilities { get; }

    /// <summary>Creates an agent for one session.</summary>
    IAgent Create(AgentContext context);
}
