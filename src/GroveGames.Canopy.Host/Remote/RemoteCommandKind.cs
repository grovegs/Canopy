namespace GroveGames.Canopy.Host.Remote;

internal enum RemoteCommandKind
{
    None,
    Start,
    Ask,
    Interrupt,
    Run,
    Answer,
    Rename,
    StartNew,
    OpenSaved,
    GetSaved,
    ReadIcon,
    Open,
    OpenCopy,
    Close,
    Resize,
    AddSize,
    RemoveSize,
    BeginFile,
    EndFile,
    DropFile,
    TakeBack,
    Choose,
    GetCommands,
    FindFiles,
}
