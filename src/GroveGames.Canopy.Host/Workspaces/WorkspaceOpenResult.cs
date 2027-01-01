namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct WorkspaceOpenResult
{
    private readonly WorkspaceOpenStatus _status;
    private readonly ulong _id;
    private readonly string? _reason;
    private readonly bool _canCreateRepository;

    public WorkspaceOpenStatus Status => _status;

    public ulong Id => _id;

    public string Reason => _reason ?? string.Empty;

    public bool CanCreateRepository => _canCreateRepository;

    public WorkspaceOpenResult(WorkspaceOpenStatus status, ulong id, string reason = "", bool canCreateRepository = false)
    {
        _status = status;
        _id = id;
        _reason = reason;
        _canCreateRepository = canCreateRepository;
    }
}
