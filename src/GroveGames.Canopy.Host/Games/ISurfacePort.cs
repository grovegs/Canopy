using System.Collections.Immutable;

namespace GroveGames.Canopy.Host.Games;

public interface ISurfacePort : IDisposable
{
    bool TryReceive(TimeSpan timeout, out ImmutableArray<nint> handles);
    void Retain(nint handle);
    void Release(nint handle);
}
