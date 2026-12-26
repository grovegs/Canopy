using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

// What stays the same for as long as a tab is open.
public sealed class WorkspaceInfo
{
    private readonly ulong _id;
    private readonly string _name;
    private readonly string _directory;
    private readonly string _agentName;
    private readonly string _agentIcon;
    private readonly string _engineName;
    private readonly string _engineIcon;

    // Belongs to the folder, so a tab has the same one after a restart.
    public ulong Id => _id;
    public string Name => _name;
    public string Directory => _directory;
    public string AgentName => _agentName;
    public string AgentIcon => _agentIcon;

    // Both are empty for a project without a known engine.
    public string EngineName => _engineName;
    public string EngineIcon => _engineIcon;

    [JsonConstructor]
    public WorkspaceInfo(ulong id, string name, string directory, string agentName, string agentIcon, string engineName, string engineIcon)
    {
        _id = id;
        _name = name ?? string.Empty;
        _directory = directory ?? string.Empty;
        _agentName = agentName ?? string.Empty;
        _agentIcon = agentIcon ?? string.Empty;
        _engineName = engineName ?? string.Empty;
        _engineIcon = engineIcon ?? string.Empty;
    }
}
