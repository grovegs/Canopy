namespace GroveGames.Canopy.Host.Games;

internal interface IPictureStream : IGameStream
{
    event Action<nint>? PictureReady;

    void SetWanted(bool jpegs, bool pictures);
}
