namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct WorkspaceOpenResult
{
    private readonly WorkspaceOpenStatus _status;
    private readonly ulong _id;

    public WorkspaceOpenStatus Status => _status;

    // The tab that was opened, or the one that has the project already.
    public ulong Id => _id;

    public WorkspaceOpenResult(WorkspaceOpenStatus status, ulong id)
    {
        _status = status;
        _id = id;
    }
}
