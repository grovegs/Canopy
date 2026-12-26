namespace GroveGames.Canopy.Desktop.Games;

// Shows a running game and passes on what the user does with it.
internal interface IGameView
{
    bool IsRunning { get; }

    event Action? RunningChanged;

    void SetPaused(bool isPaused);
}
