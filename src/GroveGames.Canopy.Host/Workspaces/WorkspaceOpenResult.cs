namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct WorkspaceOpenResult
{
    private readonly WorkspaceOpenStatus _status;
    private readonly ulong _id;

    public WorkspaceOpenStatus Status => _status;

    public ulong Id => _id;

    public WorkspaceOpenResult(WorkspaceOpenStatus status, ulong id)
    {
        _status = status;
        _id = id;
    }
}
