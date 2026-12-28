namespace GroveGames.Canopy.Host.Remote;

internal enum RemoteMessageKind : byte
{
    Command = 1,
    Input = 2,
    File = 3,

    Reply = 16,
    Tabs = 17,
    State = 18,
    Chat = 19,
    Frame = 20,
    Addresses = 21,

    Video = 22,
}
