namespace GroveGames.Canopy.App.Games;

internal interface IGameView
{
    bool IsRunning { get; }

    event Action? RunningChanged;

    void SetPaused(bool isPaused);
}
