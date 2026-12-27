namespace GroveGames.Canopy.Host.Workspaces;

// What the buttons shown right now do.
internal sealed class WorkspaceActions
{
    private readonly Dictionary<int, Action> _actions;
    private int _lastId;

    public WorkspaceActions()
    {
        _actions = [];
    }

    public WorkspaceAction Add(string label, bool isPrimary, Action action, string icon = "")
    {
        ArgumentNullException.ThrowIfNull(action);

        _actions.Add(++_lastId, action);
        return new WorkspaceAction(_lastId, label, isPrimary, icon);
    }

    public void Remove(WorkspaceNotice? notice)
    {
        if (notice is null)
        {
            return;
        }

        foreach (var action in notice.Actions)
        {
            _actions.Remove(action.Id);
        }
    }

    public void Run(int id)
    {
        if (_actions.TryGetValue(id, out var action))
        {
            action();
        }
    }
}
