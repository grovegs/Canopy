using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public readonly struct WorkspaceAction
{
    private readonly int _id;
    private readonly string _label;
    private readonly bool _isPrimary;
    private readonly string _icon;

    public int Id => _id;
    public string Label => _label ?? string.Empty;
    public bool IsPrimary => _isPrimary;

    public string Icon => _icon ?? string.Empty;

    [JsonConstructor]
    public WorkspaceAction(int id, string label, bool isPrimary, string icon)
    {
        _id = id;
        _label = label;
        _isPrimary = isPrimary;
        _icon = icon;
    }
}
