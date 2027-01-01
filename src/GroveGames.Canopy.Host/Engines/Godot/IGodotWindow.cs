using GroveGames.Canopy.Host.Games;

namespace GroveGames.Canopy.Host.Engines.Godot;

internal interface IGodotWindow : IDisposable
{
    nint Owner { get; }

    void Hide(nint window);
    void Resize(GameSize size);
    void RememberPointer();
    void ReleasePointer();
}
