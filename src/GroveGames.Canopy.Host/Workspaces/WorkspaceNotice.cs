using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace GroveGames.Canopy.Host.Workspaces;

public sealed class WorkspaceNotice
{
    private readonly string _text;
    private readonly string _details;
    private readonly ImmutableArray<WorkspaceAction> _actions;
    private readonly bool _isWorking;

    public string Text => _text;
    public string Details => _details;
    public ImmutableArray<WorkspaceAction> Actions => _actions;
    public bool IsWorking => _isWorking;

    [JsonConstructor]
    public WorkspaceNotice(string text, string details, ImmutableArray<WorkspaceAction> actions, bool isWorking = false)
    {
        _text = text ?? string.Empty;
        _details = details ?? string.Empty;
        _actions = actions.IsDefault ? [] : actions;
        _isWorking = isWorking;
    }
}
