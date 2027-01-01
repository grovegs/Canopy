namespace GroveGames.Canopy.Host.Remote;

internal enum RemoteInputKind : byte
{
    Watch,
    Leave,
    Received,
    Resize,
    Pointer,
    Scroll,
    Key,
    Reset,

    Restart,
}
