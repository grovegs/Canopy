namespace GroveGames.Canopy.Host.Agents;

public enum AgentEventKind
{
    SessionStarted,
    SessionLost,
    SessionInUse,
    TextReceived,
    MessageCompleted,
    MessageTaken,
    ToolStarted,
    PermissionRequested,
    TurnCompleted,
    SignInRequired,
    Stopped,
    SettingChanged,
    Notice,
}
