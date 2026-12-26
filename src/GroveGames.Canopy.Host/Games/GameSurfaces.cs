using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Games;

// The handles are valid during the event that brings them, and longer for whoever retains them.
public readonly struct GameSurfaces
{
    private readonly int _width;
    private readonly int _height;
    private readonly ImmutableArray<nint> _handles;

    public int Width => _width;
    public int Height => _height;
    public ImmutableArray<nint> Handles => _handles;

    public GameSurfaces(int width, int height, ImmutableArray<nint> handles)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        _width = width;
        _height = height;
        _handles = handles;
    }
}
