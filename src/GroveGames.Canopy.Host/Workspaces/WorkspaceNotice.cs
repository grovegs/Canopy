using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

// A few words in the place of the game or of the chat, with what the user can do about it.
public sealed class WorkspaceNotice
{
    private readonly string _text;
    private readonly string _details;
    private readonly ImmutableArray<WorkspaceAction> _actions;

    public string Text => _text;
    public string Details => _details;
    public ImmutableArray<WorkspaceAction> Actions => _actions;

    [JsonConstructor]
    public WorkspaceNotice(string text, string details, ImmutableArray<WorkspaceAction> actions)
    {
        _text = text ?? string.Empty;
        _details = details ?? string.Empty;
        _actions = actions.IsDefault ? [] : actions;
    }
}
