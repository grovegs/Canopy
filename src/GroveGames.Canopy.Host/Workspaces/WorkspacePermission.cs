using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

// What the agent waits for the user to allow.
public sealed class WorkspacePermission
{
    private readonly string _id;
    private readonly string _title;
    private readonly string _text;
    private readonly bool _canAlwaysAllow;

    public string Id => _id;
    public string Title => _title;
    public string Text => _text;
    public bool CanAlwaysAllow => _canAlwaysAllow;

    [JsonConstructor]
    public WorkspacePermission(string id, string title, string text, bool canAlwaysAllow)
    {
        _id = id ?? string.Empty;
        _title = title ?? string.Empty;
        _text = text ?? string.Empty;
        _canAlwaysAllow = canAlwaysAllow;
    }
}
