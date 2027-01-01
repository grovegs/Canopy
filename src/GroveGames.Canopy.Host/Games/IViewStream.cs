namespace GroveGames.Canopy.Host.Games;

internal interface IViewStream : IGameStream
{
    event Action<GameSize>? ViewChanged;
}
