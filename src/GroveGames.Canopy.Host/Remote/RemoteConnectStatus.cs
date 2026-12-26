namespace GroveGames.Canopy.Host.Remote;

public enum RemoteConnectStatus
{
    // No address answered.
    Unreachable,

    // Something answered, but not with the key of the computer that was paired.
    WrongComputer,

    // The link was made on this very computer.
    ThisComputer,

    // The device was never paired or was removed, or the link was used before or is too old.
    NotPaired,

    // The user said no.
    Refused,
    Connected,
}
