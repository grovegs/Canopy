using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct RecentProject
{
    private readonly string _name;
    private readonly string _directory;
    private readonly string _engineName;
    private readonly string _engineIcon;

    public string Name => _name ?? string.Empty;
    public string Directory => _directory ?? string.Empty;

    // Both are empty for a project without a known engine.
    public string EngineName => _engineName ?? string.Empty;
    public string EngineIcon => _engineIcon ?? string.Empty;

    [JsonConstructor]
    public RecentProject(string name, string directory, string engineName, string engineIcon)
    {
        _name = name;
        _directory = directory;
        _engineName = engineName;
        _engineIcon = engineIcon;
    }
}
