using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct RecentProject
{
    private readonly string _name;
    private readonly string _directory;

    public string Name => _name ?? string.Empty;
    public string Directory => _directory ?? string.Empty;

    [JsonConstructor]
    public RecentProject(string name, string directory)
    {
        _name = name;
        _directory = directory;
    }
}
