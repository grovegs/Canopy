namespace GroveGames.Canopy.Host.Games;

// A game whose frames also come as pixel buffers of the system, which become video without being a JPEG in between.
internal interface IPictureStream : IGameStream
{
    // The buffer is valid during the event, and longer for whoever retains it. Comes from any thread.
    event Action<nint>? PictureReady;

    void SetWanted(bool jpegs, bool pictures);
}
