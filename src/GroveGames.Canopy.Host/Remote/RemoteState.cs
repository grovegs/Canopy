using System.Text.Json.Serialization;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

internal sealed class RemoteState
{
    private readonly ulong _tab;
    private readonly WorkspaceState? _state;

    public ulong Tab => _tab;
    public WorkspaceState? State => _state;

    [JsonConstructor]
    public RemoteState(ulong tab, WorkspaceState? state)
    {
        _tab = tab;
        _state = state;
    }
}
