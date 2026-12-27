using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

// A button. Its id is never used again, so a late click from another device cannot mean something new.
public readonly struct WorkspaceAction
{
    private readonly int _id;
    private readonly string _label;
    private readonly bool _isPrimary;
    private readonly string _icon;

    public int Id => _id;
    public string Label => _label ?? string.Empty;
    public bool IsPrimary => _isPrimary;

    // The path of a drawing of 16 by 16, or empty.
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
