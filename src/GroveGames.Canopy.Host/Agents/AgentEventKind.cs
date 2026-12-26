namespace GroveGames.Canopy.Host.Agents;

public enum AgentEventKind
{
    SessionStarted,
    SessionLost,
    TextReceived,
    MessageCompleted,
    ToolStarted,
    PermissionRequested,
    TurnCompleted,
    SignInRequired,
    Stopped,
    SettingChanged,
    Notice,
}
