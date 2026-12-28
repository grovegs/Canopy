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

    // The video cannot be decoded any more and has to start again.
    Restart,
}
