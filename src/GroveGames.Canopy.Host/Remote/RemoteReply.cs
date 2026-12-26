using System.Collections.Immutable;
using System.Text.Json.Serialization;
using GroveGames.Canopy.Host.Projects;
using GroveGames.Canopy.Host.Workspaces;

namespace GroveGames.Canopy.Host.Remote;

internal sealed class RemoteReply
{
    private readonly int _request;
    private readonly bool _isDone;
    private readonly WorkspaceOpenStatus _status;
    private readonly ulong _tab;
    private readonly ImmutableArray<SavedChat> _saved;
    private readonly byte[]? _icon;
    private readonly string? _path;

    public int Request => _request;
    public bool IsDone => _isDone;
    public WorkspaceOpenStatus Status => _status;
    public ulong Tab => _tab;
    public ImmutableArray<SavedChat> Saved => _saved;
    public byte[]? Icon => _icon;
    public string? Path => _path;

    [JsonConstructor]
    public RemoteReply(int request, bool isDone, WorkspaceOpenStatus status, ulong tab, ImmutableArray<SavedChat> saved, byte[]? icon, string? path)
    {
        _request = request;
        _isDone = isDone;
        _status = status;
        _tab = tab;
        _saved = saved.IsDefault ? [] : saved;
        _icon = icon;
        _path = path;
    }
}
