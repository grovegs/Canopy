using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct RecentProject
{
    private readonly string _name;
    private readonly string _directory;
    private readonly string _engineName;
    private readonly string _engineIcon;
    private readonly ImmutableArray<RecentTab> _tabs;
    private readonly bool _canRemove;

    public string Name => _name ?? string.Empty;
    public string Directory => _directory ?? string.Empty;

    public string EngineName => _engineName ?? string.Empty;
    public string EngineIcon => _engineIcon ?? string.Empty;

    public ImmutableArray<RecentTab> Tabs => _tabs.IsDefault ? [] : _tabs;

    public bool CanRemove => _canRemove;

    [JsonConstructor]
    public RecentProject(string name, string directory, string engineName, string engineIcon, ImmutableArray<RecentTab> tabs = default, bool canRemove = false)
    {
        _name = name;
        _directory = directory;
        _engineName = engineName;
        _engineIcon = engineIcon;
        _tabs = tabs;
        _canRemove = canRemove;
    }
}
