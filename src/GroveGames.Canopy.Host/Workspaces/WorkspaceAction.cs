using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

// A button. Its id is never used again, so a late click from another device cannot mean something new.
public readonly struct WorkspaceAction
{
    private readonly int _id;
    private readonly string _label;
    private readonly bool _isPrimary;

    public int Id => _id;
    public string Label => _label ?? string.Empty;
    public bool IsPrimary => _isPrimary;

    [JsonConstructor]
    public WorkspaceAction(int id, string label, bool isPrimary)
    {
        _id = id;
        _label = label;
        _isPrimary = isPrimary;
    }
}
