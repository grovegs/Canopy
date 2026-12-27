namespace GroveGames.Canopy.Host.Workspaces;

public enum ChatMessageKind
{
    User,
    Agent,

    // Said by Canopy, for example that the agent stopped.
    Notice,

    // How a command of the engine went.
    Result,
}
