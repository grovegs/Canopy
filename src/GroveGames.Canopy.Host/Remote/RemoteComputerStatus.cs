namespace GroveGames.Canopy.Host.Remote;

public enum RemoteComputerStatus
{
    Connecting,
    Connected,

    // Tried again until it answers.
    Offline,

    // This device was removed there, so only a new link helps.
    Removed,
}
