namespace GroveGames.Canopy.Host.Remote;

// The first byte of every message after the welcome.
internal enum RemoteMessageKind : byte
{
    // From the device to the computer with the tabs.
    Command = 1,
    Input = 2,
    File = 3,

    // The other way.
    Reply = 16,
    Tabs = 17,
    State = 18,
    Chat = 19,
    Frame = 20,
    Addresses = 21,

    // A frame as H.264, for devices that said they can decode it.
    Video = 22,
}
