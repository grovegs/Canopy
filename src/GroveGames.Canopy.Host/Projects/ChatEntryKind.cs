namespace GroveGames.Canopy.Host.Projects;

public enum ChatEntryKind
{
    Session,
    User,
    Agent,

    // The name the user gave the conversation. Empty goes back to its first message.
    Title,

    // The agent the conversation belongs to, because only that one remembers it.
    Owner,
}
