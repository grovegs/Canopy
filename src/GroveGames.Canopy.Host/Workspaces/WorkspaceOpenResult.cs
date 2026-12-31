namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct WorkspaceOpenResult
{
    private readonly WorkspaceOpenStatus _status;
    private readonly ulong _id;
    private readonly string? _reason;

    public WorkspaceOpenStatus Status => _status;

    public ulong Id => _id;

    public string Reason => _reason ?? string.Empty;

    public WorkspaceOpenResult(WorkspaceOpenStatus status, ulong id, string reason = "")
    {
        _status = status;
        _id = id;
        _reason = reason;
    }
}
