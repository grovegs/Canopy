using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public sealed class WorkspaceInfo
{
    private readonly ulong _id;
    private readonly string _name;
    private readonly string _directory;
    private readonly string _engineName;
    private readonly string _engineIcon;
    private readonly bool _isWorktree;
    private readonly string _tabId;

    public ulong Id => _id;
    public string Name => _name;
    public string Directory => _directory;

    public string EngineName => _engineName;
    public string EngineIcon => _engineIcon;

    public bool IsWorktree => _isWorktree;

    public string TabId => _tabId;

    [JsonConstructor]
    public WorkspaceInfo(ulong id, string name, string directory, string engineName, string engineIcon, bool isWorktree = false, string tabId = "")
    {
        _id = id;
        _name = name ?? string.Empty;
        _directory = directory ?? string.Empty;
        _engineName = engineName ?? string.Empty;
        _engineIcon = engineIcon ?? string.Empty;
        _isWorktree = isWorktree;
        _tabId = tabId ?? string.Empty;
    }
}
